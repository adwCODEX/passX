using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using passX.Core.Hygiene;
using passX.Core.Integration;
using passX.Core.Passwords;
using passX.Core.Vault;
using passX.Services;

namespace passX.ViewModels;

public sealed partial class QuickAssistViewModel : ViewModelBase
{
    private readonly DesktopTargetContext _context;
    private readonly VaultSession _session;
    private readonly IClipboardService _clipboardService;
    private readonly IDesktopAutomationBridge _automationBridge;
    private readonly Action<VaultEntry> _onSaved;
    private readonly Action _closeWindow;

    public QuickAssistViewModel(
        DesktopTargetContext context,
        VaultSession session,
        IClipboardService clipboardService,
        IDesktopAutomationBridge automationBridge,
        Action<VaultEntry> onSaved,
        Action closeWindow)
    {
        _context = context;
        _session = session;
        _clipboardService = clipboardService;
        _automationBridge = automationBridge;
        _onSaved = onSaved;
        _closeWindow = closeWindow;

        AppHeader = string.IsNullOrWhiteSpace(context.AppName)
            ? "Desktop Application"
            : $"{context.AppName} — {context.WindowTitle}";

        UiaStatusText = context.IsPasswordFieldDetected
            ? "Password field detected"
            : (context.AutomationWarning ?? "Manual entry ready");

        ManualTitle = string.IsNullOrWhiteSpace(context.AppName) ? context.WindowTitle : context.AppName;

        foreach (VaultEntry match in DesktopCredentialMatcher.FindMatchesForApp(
                     session.Entries,
                     context.AppName,
                     context.WindowTitle))
        {
            Matches.Add(match);
        }

        ParsedPasswordRuleResult parsed = PasswordRuleParser.Parse(context.Signals);
        ConfidenceText = parsed.Confidence.ToString();
        DetectedRulesText = parsed.DetectedRules.Count > 0
            ? string.Join(" • ", parsed.DetectedRules)
            : "No app password rules detected — using strong default policy.";

        ApplyPolicyToManualFields(parsed.Policy);
        IsManualMode = !context.IsPasswordFieldDetected || parsed.Confidence == RuleConfidence.ManualRequired;
        GenerateFromPolicy(parsed.Policy);
    }

    public string AppHeader { get; }
    public string UiaStatusText { get; }
    public string ConfidenceText { get; }
    public string DetectedRulesText { get; }

    public ObservableCollection<VaultEntry> Matches { get; } = [];
    public bool HasMatches => Matches.Count > 0;

    [ObservableProperty]
    public partial string GeneratedPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EntropyBadgeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IBrush EntropyBadgeBrush { get; set; } = Brushes.Gray;

    [ObservableProperty]
    public partial bool IsManualMode { get; set; }

    [ObservableProperty]
    public partial int MinLength { get; set; } = 16;

    [ObservableProperty]
    public partial int MaxLength { get; set; } = 24;

    [ObservableProperty]
    public partial bool AllowUppercase { get; set; } = true;

    [ObservableProperty]
    public partial bool AllowLowercase { get; set; } = true;

    [ObservableProperty]
    public partial bool AllowDigits { get; set; } = true;

    [ObservableProperty]
    public partial bool AllowSymbols { get; set; } = true;

    [ObservableProperty]
    public partial bool ExcludeAmbiguous { get; set; }

    [ObservableProperty]
    public partial string AllowedSymbols { get; set; } = PasswordPolicy.DefaultSymbols;

    [ObservableProperty]
    public partial string ManualTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ManualUsername { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ManualPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ManualCategory { get; set; } = "Desktop";

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    public bool HasError => !string.IsNullOrEmpty(ErrorText);
    public string ManualToggleText => IsManualMode ? "Hide Manual Rules / Entry" : "Manual Rules / Entry";

    partial void OnIsManualModeChanged(bool value) => OnPropertyChanged(nameof(ManualToggleText));
    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(HasError));

    [RelayCommand]
    private void ToggleManualMode() => IsManualMode = !IsManualMode;

    [RelayCommand]
    private void Regenerate()
    {
        ErrorText = string.Empty;
        var policy = new PasswordPolicy
        {
            MinLength = MinLength,
            MaxLength = MaxLength,
            AllowUppercase = AllowUppercase,
            MinUppercase = AllowUppercase ? 1 : 0,
            AllowLowercase = AllowLowercase,
            MinLowercase = AllowLowercase ? 1 : 0,
            AllowDigits = AllowDigits,
            MinDigits = AllowDigits ? 1 : 0,
            AllowSymbols = AllowSymbols,
            MinSymbols = AllowSymbols ? 1 : 0,
            AllowedSymbols = AllowedSymbols,
            ExcludeAmbiguous = ExcludeAmbiguous
        };

        var errors = PasswordPolicyValidator.Validate(policy);
        if (errors.Count > 0)
        {
            ErrorText = string.Join(" ", errors);
            return;
        }

        GenerateFromPolicy(policy);
    }

    [RelayCommand]
    private async Task CopyGeneratedAsync()
    {
        if (string.IsNullOrEmpty(GeneratedPassword)) return;
        await _clipboardService.SetTextAsync(GeneratedPassword);
        StatusText = "Copied generated password to clipboard.";
    }

    [RelayCommand]
    private async Task TypeGeneratedAsync()
    {
        if (string.IsNullOrEmpty(GeneratedPassword)) return;

        ManualPassword = GeneratedPassword;
        bool typed = await _automationBridge.TryTypeCredentialsAsync(
            _context.WindowHandle,
            string.IsNullOrWhiteSpace(ManualUsername) ? null : ManualUsername,
            GeneratedPassword);

        if (typed)
        {
            StatusText = "Typed into target app. Click Save Entry below to persist to vault.";
            IsManualMode = true;
        }
        else
        {
            await _clipboardService.SetTextAsync(GeneratedPassword);
            IsManualMode = true;
            StatusText = "App blocked simulated typing; copied password to clipboard instead.";
        }
    }

    [RelayCommand]
    private async Task TypeMatchAsync(VaultEntry? entry)
    {
        if (entry is null) return;

        bool typed = await _automationBridge.TryTypeCredentialsAsync(
            _context.WindowHandle,
            string.IsNullOrWhiteSpace(entry.Username) ? null : entry.Username,
            entry.Password);

        if (typed)
        {
            _closeWindow();
        }
        else
        {
            await _clipboardService.SetTextAsync(entry.Password);
            StatusText = $"App blocked typing; copied password for \"{entry.Title}\" to clipboard.";
        }
    }

    [RelayCommand]
    private async Task CopyMatchAsync(VaultEntry? entry)
    {
        if (entry is null) return;
        await _clipboardService.SetTextAsync(entry.Password);
        StatusText = $"Copied password for \"{entry.Title}\".";
    }

    [RelayCommand]
    private async Task SaveManualEntryAsync()
    {
        ErrorText = string.Empty;
        string passwordToSave = string.IsNullOrEmpty(ManualPassword) ? GeneratedPassword : ManualPassword;

        if (string.IsNullOrWhiteSpace(passwordToSave))
        {
            ErrorText = "Password cannot be empty.";
            return;
        }

        VaultEntry saved = await DesktopCredentialMatcher.SaveDesktopCredentialAsync(
            _session,
            ManualTitle,
            ManualUsername,
            passwordToSave,
            ManualCategory);

        _onSaved(saved);
        StatusText = $"Saved \"{saved.Title}\" to encrypted vault.";
    }

    [RelayCommand]
    private void Close() => _closeWindow();

    private void ApplyPolicyToManualFields(PasswordPolicy policy)
    {
        MinLength = policy.MinLength;
        MaxLength = policy.MaxLength;
        AllowUppercase = policy.AllowUppercase;
        AllowLowercase = policy.AllowLowercase;
        AllowDigits = policy.AllowDigits;
        AllowSymbols = policy.AllowSymbols;
        ExcludeAmbiguous = policy.ExcludeAmbiguous;
        AllowedSymbols = policy.AllowedSymbols;
    }

    private void GenerateFromPolicy(PasswordPolicy policy)
    {
        PasswordSuggestion suggestion = PasswordSuggester.Suggest(policy, count: 1)[0];
        GeneratedPassword = suggestion.Password;
        ManualPassword = suggestion.Password;
        EntropyBadgeText = $"{suggestion.EntropyBits:0.#} bits • {SuggestionItemViewModel.FormatStrength(suggestion.Strength)}";
        EntropyBadgeBrush = SuggestionItemViewModel.GetStrengthBrush(suggestion.Strength);
    }
}
