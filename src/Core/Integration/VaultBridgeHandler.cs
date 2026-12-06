using System.Text.Json;
using passX.Core.Passwords;
using passX.Core.Vault;

namespace passX.Core.Integration;

public sealed class VaultBridgeHandler
{
    private readonly Func<VaultSession?> _getUnlockedSession;
    private readonly Action<VaultEntry>? _onEntrySaved;
    private readonly Action? _onActivateRequested;
    private readonly Action? _onActivity;

    public VaultBridgeHandler(
        Func<VaultSession?> getUnlockedSession,
        Action<VaultEntry>? onEntrySaved = null,
        Action? onActivateRequested = null,
        Action? onActivity = null)
    {
        ArgumentNullException.ThrowIfNull(getUnlockedSession);
        _getUnlockedSession = getUnlockedSession;
        _onEntrySaved = onEntrySaved;
        _onActivateRequested = onActivateRequested;
        _onActivity = onActivity;
    }

    public async Task<byte[]> HandleRawJsonAsync(
        ReadOnlyMemory<byte> requestUtf8,
        CancellationToken cancellationToken = default)
    {
        BridgeRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<BridgeRequest>(requestUtf8.Span, VaultBridgeJson.Options);
        }
        catch (JsonException ex)
        {
            return Serialize(BridgeResponse.Fail("invalid_json", $"Malformed request JSON: {ex.Message}"));
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Action))
        {
            return Serialize(BridgeResponse.Fail("invalid_request", "Missing action."));
        }

        BridgeResponse response = await HandleAsync(request, cancellationToken).ConfigureAwait(false);
        return Serialize(response);
    }

    public async Task<BridgeResponse> HandleAsync(
        BridgeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        VaultSession? session = _getUnlockedSession();
        bool isUnlocked = session is not null && !session.IsLocked;

        if (string.Equals(request.Action, "activate", StringComparison.OrdinalIgnoreCase))
        {
            _onActivateRequested?.Invoke();
            return new BridgeResponse
            {
                Ok = true,
                VaultUnlocked = isUnlocked,
                EntryCount = isUnlocked ? session!.Entries.Count : 0
            };
        }

        if (string.Equals(request.Action, "status", StringComparison.OrdinalIgnoreCase))
        {
            return new BridgeResponse
            {
                Ok = true,
                VaultUnlocked = isUnlocked,
                EntryCount = isUnlocked ? session!.Entries.Count : 0
            };
        }

        if (!isUnlocked || session is null)
        {
            return BridgeResponse.Fail(
                "vault_locked",
                "passX vault is locked. Unlock passX Desktop to generate or save passwords.",
                vaultUnlocked: false);
        }

        _onActivity?.Invoke();

        return request.Action.ToLowerInvariant() switch
        {
            "suggest" => HandleSuggest(request),
            "lookup" => HandleLookup(request, session),
            "save" => await HandleSaveAsync(request, session, cancellationToken).ConfigureAwait(false),
            _ => BridgeResponse.Fail("unknown_action", $"Unsupported action '{request.Action}'.", vaultUnlocked: true)
        };
    }

    private static BridgeResponse HandleSuggest(BridgeRequest request)
    {
        if (request.ManualPolicy is not null)
        {
            IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(request.ManualPolicy);
            if (errors.Count > 0)
            {
                return BridgeResponse.Fail("invalid_policy", string.Join(" ", errors), vaultUnlocked: true);
            }

            IReadOnlyList<PasswordSuggestion> manualSuggestions = PasswordSuggester.Suggest(request.ManualPolicy);
            return new BridgeResponse
            {
                Ok = true,
                VaultUnlocked = true,
                Confidence = RuleConfidence.ManualRequired,
                Policy = request.ManualPolicy,
                DetectedRules = ["Manual policy override"],
                Warnings = [],
                Suggestions = manualSuggestions
            };
        }

        CapturedPasswordSignals signals = request.Signals ?? new CapturedPasswordSignals();
        ParsedPasswordRuleResult parsed = PasswordRuleParser.Parse(signals);
        IReadOnlyList<PasswordSuggestion> suggestions = PasswordSuggester.Suggest(parsed.Policy);

        return new BridgeResponse
        {
            Ok = true,
            VaultUnlocked = true,
            Confidence = parsed.Confidence,
            Policy = parsed.Policy,
            DetectedRules = parsed.DetectedRules,
            Warnings = parsed.Warnings,
            Suggestions = suggestions
        };
    }

    private static BridgeResponse HandleLookup(BridgeRequest request, VaultSession session)
    {
        if (string.IsNullOrWhiteSpace(request.Origin))
        {
            return BridgeResponse.Fail("missing_origin", "Origin is required for credential lookup.", vaultUnlocked: true);
        }

        List<BridgeLookupItem> matches = session.Entries
            .Where(e => IsOriginMatch(e.Url, request.Origin))
            .Select(e => new BridgeLookupItem(e.Id, e.Title, e.Username, e.Password, e.Url))
            .ToList();

        return new BridgeResponse
        {
            Ok = true,
            VaultUnlocked = true,
            EntryCount = session.Entries.Count,
            Matches = matches
        };
    }

    private async Task<BridgeResponse> HandleSaveAsync(
        BridgeRequest request,
        VaultSession session,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Password))
        {
            return BridgeResponse.Fail("missing_password", "Password cannot be empty.", vaultUnlocked: true);
        }

        string title = !string.IsNullOrWhiteSpace(request.Title)
            ? request.Title.Trim()
            : ExtractHostOrFallback(request.Url ?? request.Origin);

        string url = (request.Url ?? request.Origin ?? string.Empty).Trim();
        string username = (request.Username ?? string.Empty).Trim();
        string category = string.IsNullOrWhiteSpace(request.Category) ? "Web" : request.Category.Trim();

        VaultEntry? existing = session.Entries.FirstOrDefault(e =>
            !string.IsNullOrEmpty(url) &&
            IsOriginMatch(e.Url, url) &&
            string.Equals(e.Username, username, StringComparison.OrdinalIgnoreCase));

        VaultEntry saved;
        if (existing is not null)
        {
            saved = existing with
            {
                Title = title,
                Password = request.Password,
                Url = url,
                Category = category
            };
            session.UpdateEntry(saved);
        }
        else
        {
            saved = new VaultEntry
            {
                Id = Guid.NewGuid(),
                Title = title,
                Username = username,
                Password = request.Password,
                Url = url,
                Category = category
            };
            session.AddEntry(saved);
        }

        await session.SaveAsync(cancellationToken).ConfigureAwait(false);
        _onEntrySaved?.Invoke(saved);

        return new BridgeResponse
        {
            Ok = true,
            VaultUnlocked = true,
            EntryCount = session.Entries.Count,
            SavedEntryId = saved.Id
        };
    }

    internal static bool IsOriginMatch(string entryUrl, string requestOrigin)
    {
        if (!TryExtractWebHost(entryUrl, out string entryHost) ||
            !TryExtractWebHost(requestOrigin, out string requestHost))
        {
            return false;
        }

        if (string.Equals(entryHost, requestHost, StringComparison.Ordinal))
        {
            return true;
        }

        return requestHost.EndsWith("." + entryHost, StringComparison.Ordinal) ||
               entryHost.EndsWith("." + requestHost, StringComparison.Ordinal);
    }

    private static bool TryExtractWebHost(string? rawUrl, out string host)
    {
        host = string.Empty;
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return false;
        }

        string candidate = rawUrl.Trim();
        if (!candidate.Contains("://", StringComparison.Ordinal))
        {
            candidate = "https://" + candidate;
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string normalized = uri.Host.TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        host = normalized;
        return true;
    }

    private static string ExtractHostOrFallback(string? urlOrOrigin)
    {
        if (string.IsNullOrWhiteSpace(urlOrOrigin))
        {
            return "Web Account";
        }

        if (Uri.TryCreate(urlOrOrigin, UriKind.Absolute, out Uri? uri) && !string.IsNullOrWhiteSpace(uri.Host))
        {
            return uri.Host;
        }

        return urlOrOrigin.Trim();
    }

    private static byte[] Serialize(BridgeResponse response) =>
        JsonSerializer.SerializeToUtf8Bytes(response, VaultBridgeJson.Options);
}
