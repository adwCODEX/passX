using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using passX.Core.Passwords;

namespace passX.ViewModels;

public sealed partial class SuggestionItemViewModel : ViewModelBase
{
    private readonly Action<string> _onUsePassword;

    public SuggestionItemViewModel(PasswordSuggestion suggestion, Action<string> onUsePassword)
    {
        _onUsePassword = onUsePassword;
        Password = suggestion.Password;
        EntropyBits = suggestion.EntropyBits;
        Strength = suggestion.Strength;
        StrengthText = FormatStrength(suggestion.Strength);
        EntropyBadgeText = $"{suggestion.EntropyBits:0.#} bits • {StrengthText}";
        BadgeBrush = GetStrengthBrush(suggestion.Strength);
        WarningsText = string.Join(" ", suggestion.Warnings);
        HasWarnings = suggestion.Warnings.Count > 0;
    }

    public string Password { get; }
    public double EntropyBits { get; }
    public PasswordStrength Strength { get; }
    public string StrengthText { get; }
    public string EntropyBadgeText { get; }
    public IBrush BadgeBrush { get; }
    public string WarningsText { get; }
    public bool HasWarnings { get; }

    [RelayCommand]
    private void UsePassword() => _onUsePassword(Password);

    internal static string FormatStrength(PasswordStrength strength) => strength switch
    {
        PasswordStrength.VeryWeak => "Very Weak",
        PasswordStrength.Weak => "Weak",
        PasswordStrength.Fair => "Fair",
        PasswordStrength.Strong => "Strong",
        PasswordStrength.VeryStrong => "Very Strong",
        _ => strength.ToString()
    };

    internal static IBrush GetStrengthBrush(PasswordStrength strength) => strength switch
    {
        PasswordStrength.VeryWeak => new SolidColorBrush(Color.Parse("#EF4444")),
        PasswordStrength.Weak => new SolidColorBrush(Color.Parse("#F97316")),
        PasswordStrength.Fair => new SolidColorBrush(Color.Parse("#EAB308")),
        PasswordStrength.Strong => new SolidColorBrush(Color.Parse("#00C875")),
        PasswordStrength.VeryStrong => new SolidColorBrush(Color.Parse("#10B981")),
        _ => Brushes.Gray
    };
}

public sealed partial class PasswordSuggesterViewModel : ViewModelBase
{
    private readonly Action<string> _onPasswordSelected;

    public PasswordSuggesterViewModel(Action<string> onPasswordSelected)
    {
        _onPasswordSelected = onPasswordSelected;
        Generate();
    }

    [ObservableProperty]
    public partial bool UsePassphrase { get; set; }

    [ObservableProperty]
    public partial int MinLength { get; set; } = 16;

    [ObservableProperty]
    public partial int MaxLength { get; set; } = 24;

    [ObservableProperty]
    public partial bool AllowUppercase { get; set; } = true;

    [ObservableProperty]
    public partial int MinUppercase { get; set; } = 1;

    [ObservableProperty]
    public partial bool AllowLowercase { get; set; } = true;

    [ObservableProperty]
    public partial int MinLowercase { get; set; } = 1;

    [ObservableProperty]
    public partial bool AllowDigits { get; set; } = true;

    [ObservableProperty]
    public partial int MinDigits { get; set; } = 1;

    [ObservableProperty]
    public partial bool AllowSymbols { get; set; } = true;

    [ObservableProperty]
    public partial int MinSymbols { get; set; } = 1;

    [ObservableProperty]
    public partial string AllowedSymbols { get; set; } = PasswordPolicy.DefaultSymbols;

    [ObservableProperty]
    public partial bool ExcludeAmbiguous { get; set; }

    [ObservableProperty]
    public partial string ForbiddenSubstringsText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int PassphraseWordCount { get; set; } = 6;

    [ObservableProperty]
    public partial string PassphraseSeparator { get; set; } = "-";

    [ObservableProperty]
    public partial bool CapitalizePassphraseWords { get; set; } = true;

    [ObservableProperty]
    public partial bool IncludeDigitInPassphrase { get; set; } = true;

    [ObservableProperty]
    public partial string ValidationError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LivePassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double LiveEntropyBits { get; set; }

    [ObservableProperty]
    public partial string LiveBadgeText { get; set; } = "Strong";

    [ObservableProperty]
    public partial string LiveWarningsText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int ActiveSegments { get; set; } = 5;

    public bool HasValidationError => !string.IsNullOrEmpty(ValidationError);
    public bool HasLiveWarnings => !string.IsNullOrEmpty(LiveWarningsText);
    public bool IsCharacterMode => !UsePassphrase;

    public bool IsSeg1Active => ActiveSegments >= 1;
    public bool IsSeg2Active => ActiveSegments >= 2;
    public bool IsSeg3Active => ActiveSegments >= 3;
    public bool IsSeg4Active => ActiveSegments >= 4;
    public bool IsSeg5Active => ActiveSegments >= 5;
    public bool IsSeg6Active => ActiveSegments >= 6;

    public ObservableCollection<SuggestionItemViewModel> Suggestions { get; } = [];

    partial void OnUsePassphraseChanged(bool value)
    {
        OnPropertyChanged(nameof(IsCharacterMode));
        Generate();
    }

    partial void OnAllowUppercaseChanged(bool value) => GenerateIfValidQuickToggle();
    partial void OnAllowLowercaseChanged(bool value) => GenerateIfValidQuickToggle();
    partial void OnAllowDigitsChanged(bool value) => GenerateIfValidQuickToggle();
    partial void OnAllowSymbolsChanged(bool value) => GenerateIfValidQuickToggle();
    partial void OnExcludeAmbiguousChanged(bool value) => GenerateIfValidQuickToggle();

    partial void OnValidationErrorChanged(string value) => OnPropertyChanged(nameof(HasValidationError));
    partial void OnLiveWarningsTextChanged(string value) => OnPropertyChanged(nameof(HasLiveWarnings));

    partial void OnActiveSegmentsChanged(int value)
    {
        OnPropertyChanged(nameof(IsSeg1Active));
        OnPropertyChanged(nameof(IsSeg2Active));
        OnPropertyChanged(nameof(IsSeg3Active));
        OnPropertyChanged(nameof(IsSeg4Active));
        OnPropertyChanged(nameof(IsSeg5Active));
        OnPropertyChanged(nameof(IsSeg6Active));
    }

    private void GenerateIfValidQuickToggle()
    {
        if (!AllowUppercase && !AllowLowercase && !AllowDigits && !AllowSymbols)
        {
            AllowLowercase = true;
        }

        Generate();
    }

    [RelayCommand]
    private void UseLivePassword()
    {
        if (!string.IsNullOrEmpty(LivePassword))
        {
            _onPasswordSelected(LivePassword);
        }
    }

    [RelayCommand]
    private void Generate()
    {
        ValidationError = string.Empty;
        Suggestions.Clear();

        IReadOnlyList<string> forbidden = ForbiddenSubstringsText
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var policy = new PasswordPolicy
        {
            UsePassphrase = UsePassphrase,
            MinLength = MinLength,
            MaxLength = MaxLength,
            AllowUppercase = AllowUppercase,
            MinUppercase = AllowUppercase ? MinUppercase : 0,
            AllowLowercase = AllowLowercase,
            MinLowercase = AllowLowercase ? MinLowercase : 0,
            AllowDigits = AllowDigits,
            MinDigits = AllowDigits ? MinDigits : 0,
            AllowSymbols = AllowSymbols,
            MinSymbols = AllowSymbols ? MinSymbols : 0,
            AllowedSymbols = AllowedSymbols,
            ExcludeAmbiguous = ExcludeAmbiguous,
            ForbiddenSubstrings = forbidden,
            PassphraseWordCount = PassphraseWordCount,
            PassphraseSeparator = PassphraseSeparator,
            CapitalizePassphraseWords = CapitalizePassphraseWords,
            IncludeDigitInPassphrase = IncludeDigitInPassphrase
        };

        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(policy);
        if (errors.Count > 0)
        {
            ValidationError = string.Join(Environment.NewLine, errors);
            LivePassword = string.Empty;
            LiveEntropyBits = 0;
            ActiveSegments = 0;
            return;
        }

        try
        {
            IReadOnlyList<PasswordSuggestion> results = PasswordSuggester.Suggest(policy);
            foreach (PasswordSuggestion suggestion in results)
            {
                Suggestions.Add(new SuggestionItemViewModel(suggestion, _onPasswordSelected));
            }

            if (results.Count > 0)
            {
                PasswordSuggestion first = results[0];
                LivePassword = first.Password;
                LiveEntropyBits = first.EntropyBits;
                LiveBadgeText = $"{first.EntropyBits:0.#} bits • {SuggestionItemViewModel.FormatStrength(first.Strength)}";
                LiveWarningsText = string.Join(" ", first.Warnings);
                ActiveSegments = first.EntropyBits switch
                {
                    < 30 => 1,
                    < 45 => 2,
                    < 60 => 3,
                    < 75 => 4,
                    < 95 => 5,
                    _ => 6
                };
            }
        }
        catch (Exception ex)
        {
            ValidationError = ex.Message;
        }
    }
}
