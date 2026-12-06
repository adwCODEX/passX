using System.Text.Json;
using System.Text.Json.Serialization;
using passX.Core.Passwords;

namespace passX.Core.Integration;

public static class VaultBridgeJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
}

public sealed record BridgeRequest
{
    public string Action { get; init; } = string.Empty;
    public string? Origin { get; init; }
    public CapturedPasswordSignals? Signals { get; init; }
    public PasswordPolicy? ManualPolicy { get; init; }

    public string? Title { get; init; }
    public string? Url { get; init; }
    public string? Username { get; init; }
    public string? Password { get; init; }
    public string? Category { get; init; }
}

public sealed record BridgeLookupItem(
    Guid Id,
    string Title,
    string Username,
    string Password,
    string Url);

public sealed record BridgeResponse
{
    public bool Ok { get; init; }
    public string? ErrorCode { get; init; }
    public string? Error { get; init; }
    public bool VaultUnlocked { get; init; }
    public int EntryCount { get; init; }

    public RuleConfidence? Confidence { get; init; }
    public PasswordPolicy? Policy { get; init; }
    public IReadOnlyList<string>? DetectedRules { get; init; }
    public IReadOnlyList<string>? Warnings { get; init; }
    public IReadOnlyList<PasswordSuggestion>? Suggestions { get; init; }

    public IReadOnlyList<BridgeLookupItem>? Matches { get; init; }

    public Guid? SavedEntryId { get; init; }

    public static BridgeResponse Fail(string errorCode, string error, bool vaultUnlocked = false) =>
        new() { Ok = false, ErrorCode = errorCode, Error = error, VaultUnlocked = vaultUnlocked };
}
