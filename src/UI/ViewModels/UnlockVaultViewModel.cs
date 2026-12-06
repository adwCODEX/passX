using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using passX.Core.Hygiene;
using passX.Core.Passwords;
using passX.Core.Vault;
using passX.Services;

namespace passX.ViewModels;

public sealed partial class UnlockVaultViewModel : ViewModelBase
{
    private readonly IFileDialogService _fileDialogService;
    private readonly string _initialDefaultPath;
    private readonly Action<VaultSession> _onVaultUnlocked;
    private readonly Action<string>? _onPersistActiveVaultPath;
    private readonly Action? _onCycleTheme;

    public UnlockVaultViewModel(
        IFileDialogService fileDialogService,
        IVaultPathProvider vaultPathProvider,
        Action<VaultSession> onVaultUnlocked,
        string? initialVaultPath = null,
        string? noticeMessage = null,
        Action? onCycleTheme = null,
        Action<string>? onPersistActiveVaultPath = null,
        bool? forceCreateMode = null)
    {
        _fileDialogService = fileDialogService;
        _onVaultUnlocked = onVaultUnlocked;
        _onCycleTheme = onCycleTheme;
        _onPersistActiveVaultPath = onPersistActiveVaultPath;

        string targetPath = !string.IsNullOrWhiteSpace(initialVaultPath)
            ? initialVaultPath
            : vaultPathProvider.GetDefaultVaultPath();

        _initialDefaultPath = targetPath;
        VaultFilePath = targetPath;
        IsCreateMode = forceCreateMode ?? !File.Exists(targetPath);
        NoticeMessage = noticeMessage ?? string.Empty;
    }

    [ObservableProperty]
    public partial string NoticeMessage { get; set; } = string.Empty;

    public bool HasNotice => !string.IsNullOrEmpty(NoticeMessage);

    partial void OnNoticeMessageChanged(string value) => OnPropertyChanged(nameof(HasNotice));

    [ObservableProperty]
    public partial string VaultFilePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCreateMode { get; set; }

    [ObservableProperty]
    public partial string MasterPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ConfirmMasterPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowPassword { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double MasterEntropyBits { get; set; }

    [ObservableProperty]
    public partial string MasterStrengthText { get; set; } = "Enter a master password";

    [ObservableProperty]
    public partial double MasterStrengthProgress { get; set; }

    [ObservableProperty]
    public partial IBrush MasterStrengthBrush { get; set; } = Brushes.Gray;

    public bool IsUnlockMode
    {
        get => !IsCreateMode;
        set => IsCreateMode = !value;
    }

    [ObservableProperty]
    public partial bool IsTemporaryExistingSelection { get; set; }

    public bool ShowUnlockFooter => IsUnlockMode && !IsTemporaryExistingSelection;
    public char PasswordMaskChar => ShowPassword ? '\0' : '●';
    public string HeaderTitle => IsCreateMode ? "Create Your Vault" : "Unlock passX";
    public string HeaderSubtitle => IsCreateMode
        ? "Create a master password to protect your vault"
        : "Enter your master password";
    public string ActionButtonText => IsCreateMode ? "Create & Unlock" : "Unlock";
    public string BusyText => IsCreateMode ? "Creating vault..." : "Unlocking vault...";
    public string ActiveVaultLabel => string.IsNullOrWhiteSpace(VaultFilePath) ? "" : Path.GetFileName(VaultFilePath);
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    partial void OnVaultFilePathChanged(string value)
    {
        OnPropertyChanged(nameof(ActiveVaultLabel));
    }

    partial void OnIsTemporaryExistingSelectionChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowUnlockFooter));
    }

    partial void OnIsCreateModeChanged(bool value)
    {
        ErrorMessage = string.Empty;
        OnPropertyChanged(nameof(IsUnlockMode));
        OnPropertyChanged(nameof(ShowUnlockFooter));
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(HeaderSubtitle));
        OnPropertyChanged(nameof(ActionButtonText));
        OnPropertyChanged(nameof(BusyText));
    }

    partial void OnShowPasswordChanged(bool value)
    {
        OnPropertyChanged(nameof(PasswordMaskChar));
    }

    partial void OnErrorMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnMasterPasswordChanged(string value)
    {
        double entropy = EntropyCalculator.EstimatePasswordEntropyBits(value);
        MasterEntropyBits = entropy;

        if (string.IsNullOrEmpty(value))
        {
            MasterStrengthText = "Enter a master password";
            MasterStrengthProgress = 0;
            MasterStrengthBrush = Brushes.Gray;
            return;
        }

        PasswordStrength strength = EntropyCalculator.ClassifyStrength(entropy);
        MasterStrengthText = $"{SuggestionItemViewModel.FormatStrength(strength)} ({entropy:0.#} bits)";
        MasterStrengthProgress = Math.Min(100, entropy / 110.0 * 100.0);
        MasterStrengthBrush = SuggestionItemViewModel.GetStrengthBrush(strength);
    }

    [RelayCommand]
    private void ToggleShowPassword() => ShowPassword = !ShowPassword;

    [RelayCommand]
    private void CycleTheme() => _onCycleTheme?.Invoke();

    [RelayCommand]
    private async Task OpenExistingVaultAsync()
    {
        string? picked = await _fileDialogService.PickOpenVaultFileAsync();
        if (!string.IsNullOrWhiteSpace(picked))
        {
            VaultFilePath = picked;
            IsTemporaryExistingSelection = true;
            IsCreateMode = false;
            MasterPassword = string.Empty;
            ErrorMessage = string.Empty;
        }
    }

    [RelayCommand]
    private void BackToPreviousVault()
    {
        VaultFilePath = _initialDefaultPath;
        IsTemporaryExistingSelection = false;
        IsCreateMode = !File.Exists(_initialDefaultPath);
        MasterPassword = string.Empty;
        ConfirmMasterPassword = string.Empty;
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private async Task CreateNewVaultFromUnlockAsync()
    {
        string? picked = await _fileDialogService.PickSaveVaultFileAsync("default.passx");
        if (!string.IsNullOrWhiteSpace(picked))
        {
            VaultFilePath = picked;
            IsTemporaryExistingSelection = true;
            IsCreateMode = true;
            MasterPassword = string.Empty;
            ConfirmMasterPassword = string.Empty;
            ErrorMessage = string.Empty;
        }
    }

    [RelayCommand]
    private async Task BrowseVaultAsync()
    {
        string? picked = IsCreateMode
            ? await _fileDialogService.PickSaveVaultFileAsync()
            : await _fileDialogService.PickOpenVaultFileAsync();

        if (!string.IsNullOrWhiteSpace(picked))
        {
            VaultFilePath = picked;
        }
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(VaultFilePath))
        {
            ErrorMessage = "No .passx vault file path is configured.";
            return;
        }

        if (string.IsNullOrEmpty(MasterPassword))
        {
            ErrorMessage = "Master password cannot be empty.";
            return;
        }

        if (IsCreateMode)
        {
            if (MasterPassword != ConfirmMasterPassword)
            {
                ErrorMessage = "Master passwords do not match.";
                return;
            }

            if (File.Exists(VaultFilePath))
            {
                ErrorMessage = "A vault already exists at this location. Unlocking existing vault instead.";
                IsCreateMode = false;
                return;
            }
        }
        else if (!File.Exists(VaultFilePath))
        {
            IsCreateMode = true;
            ErrorMessage = "Vault file was not found; create a new vault or open an existing .passx file.";
            return;
        }

        string password = MasterPassword;
        string path = VaultFilePath;

        IsBusy = true;
        try
        {
            VaultSession session = IsCreateMode
                ? await Task.Run(() => VaultService.CreateAsync(path, password))
                : await Task.Run(() => VaultService.UnlockAsync(path, password));

            _onPersistActiveVaultPath?.Invoke(path);
            MasterPassword = string.Empty;
            ConfirmMasterPassword = string.Empty;
            _onVaultUnlocked(session);
        }
        catch (Exception ex) when (ex is VaultAuthenticationException or VaultFormatException or IOException or UnauthorizedAccessException)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
