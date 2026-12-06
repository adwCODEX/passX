using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using passX.Core.Hygiene;
using passX.Core.Passwords;
using passX.Core.Vault;
using passX.Services;

namespace passX.ViewModels;

public enum WorkspaceTab
{
    Vault = 0,
    Suggester = 1,
    Autofill = 2,
    Settings = 3
}

public sealed partial class VaultEntryItemViewModel : ViewModelBase
{
    private readonly Action<VaultEntryItemViewModel> _onCopy;
    private readonly Action<VaultEntryItemViewModel> _onEdit;

    public VaultEntryItemViewModel(
        VaultEntry entry,
        Action<VaultEntryItemViewModel> onCopy,
        Action<VaultEntryItemViewModel> onEdit)
    {
        Entry = entry;
        _onCopy = onCopy;
        _onEdit = onEdit;
        DisplayInitial = string.IsNullOrWhiteSpace(entry.Title)
            ? "?"
            : char.ToUpperInvariant(entry.Title.Trim()[0]).ToString();
    }

    public VaultEntry Entry { get; }
    public Guid Id => Entry.Id;
    public string Title => Entry.Title;
    public string Username => Entry.Username;
    public string Category => string.IsNullOrWhiteSpace(Entry.Category) ? "General" : Entry.Category;
    public string Url => Entry.Url;
    public string DisplayInitial { get; }

    [ObservableProperty]
    public partial bool IsRevealed { get; set; }

    public string DisplayedPassword => IsRevealed ? Entry.Password : "••••••••••";

    partial void OnIsRevealedChanged(bool value)
    {
        OnPropertyChanged(nameof(DisplayedPassword));
    }

    [RelayCommand]
    private void ToggleReveal() => IsRevealed = !IsRevealed;

    [RelayCommand]
    private void CopyPassword() => _onCopy(this);

    [RelayCommand]
    private void EditEntry() => _onEdit(this);
}

public sealed partial class VaultWorkspaceViewModel : ViewModelBase, IDisposable
{
    private const string AllCategoryLabel = "All";
    private readonly VaultSession _session;
    private readonly ClipboardAutoClearCoordinator _clipboardCoordinator;
    private readonly IFileDialogService _fileDialogService;
    private readonly IThemePreferenceService _themeService;
    private readonly IStartupRegistrationService _startupService;
    private readonly InactivityMonitor _inactivityMonitor;
    private readonly Action<string?> _onLocked;
    private readonly Action<string, bool>? _onSwitchOrCreateVault;
    private bool _disposed;

    public VaultWorkspaceViewModel(
        VaultSession session,
        IClipboardService clipboardService,
        IFileDialogService fileDialogService,
        IThemePreferenceService themeService,
        IStartupRegistrationService startupService,
        InactivityMonitor inactivityMonitor,
        Action<string?> onLocked,
        Action<string, bool>? onSwitchOrCreateVault = null)
    {
        _session = session;
        _fileDialogService = fileDialogService;
        _themeService = themeService;
        _startupService = startupService;
        _inactivityMonitor = inactivityMonitor;
        _onLocked = onLocked;
        _onSwitchOrCreateVault = onSwitchOrCreateVault;
        _clipboardCoordinator = new ClipboardAutoClearCoordinator(clipboardService);

        _clipboardCoordinator.CountdownChanged += OnClipboardCountdownChanged;
        _clipboardCoordinator.ClipboardCleared += OnClipboardCleared;
        _inactivityMonitor.RemainingChanged += OnInactivityRemainingChanged;

        Suggester = new PasswordSuggesterViewModel(password =>
        {
            EditPassword = password;
            IsPasswordRevealed = true;
            IsSuggesterOpen = false;
            IsEditorOpen = true;
            ActiveTab = WorkspaceTab.Vault;
            StatusMessage = "Applied suggested password to entry editor.";
        });

        VaultPathDisplay = session.FilePath;
        SelectedThemeMode = _themeService.CurrentMode;
        KeepInTrayOnClose = _themeService.KeepInTrayOnClose;
        StartWithWindows = _startupService.IsEnabled();
        SelectedAutoLockMinutes = Math.Max(1, (int)Math.Round(_inactivityMonitor.Timeout.TotalMinutes));
        if (!AutoLockMinuteOptions.Contains(SelectedAutoLockMinutes))
        {
            SelectedAutoLockMinutes = 5;
        }

        UpdateAutoLockDisplay(_inactivityMonitor.Timeout);
        RefreshMetrics();
        RefreshCategories();
        ApplyFilter();

        if (FilteredEntries.Count > 0)
        {
            SelectedEntry = FilteredEntries[0];
        }
        else
        {
            StartNewEntry();
        }
    }

    public string VaultPathDisplay { get; }
    public PasswordSuggesterViewModel Suggester { get; }
    internal VaultSession Session => _session;

    public IReadOnlyList<int> AutoLockMinuteOptions { get; } = [1, 5, 15, 30];
    public ObservableCollection<string> Categories { get; } = [];
    public ObservableCollection<VaultEntry> FilteredEntries { get; } = [];
    public ObservableCollection<VaultEntryItemViewModel> FilteredEntryItems { get; } = [];

    [ObservableProperty]
    public partial WorkspaceTab ActiveTab { get; set; } = WorkspaceTab.Vault;

    [ObservableProperty]
    public partial AppThemeMode SelectedThemeMode { get; set; }

    [ObservableProperty]
    public partial bool KeepInTrayOnClose { get; set; } = true;

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    public bool IsStartupToggleSupported => _startupService.IsSupported;

    [ObservableProperty]
    public partial int VaultEntryCount { get; set; }

    [ObservableProperty]
    public partial int SecurityScore { get; set; }

    [ObservableProperty]
    public partial int HeroBitsEntropy { get; set; }

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedCategory { get; set; } = AllCategoryLabel;

    [ObservableProperty]
    public partial VaultEntry? SelectedEntry { get; set; }

    [ObservableProperty]
    public partial Guid? EditingEntryId { get; set; }

    [ObservableProperty]
    public partial string EditTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditUsername { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditCategory { get; set; } = "General";

    [ObservableProperty]
    public partial string EditNotes { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsPasswordRevealed { get; set; }

    [ObservableProperty]
    public partial bool IsSuggesterOpen { get; set; }

    [ObservableProperty]
    public partial int ClipboardCountdownSeconds { get; set; }

    [ObservableProperty]
    public partial int SelectedAutoLockMinutes { get; set; } = 5;

    [ObservableProperty]
    public partial string AutoLockCountdownText { get; set; } = "Auto-lock 05:00";

    [ObservableProperty]
    public partial bool IsImportDialogOpen { get; set; }

    [ObservableProperty]
    public partial string PendingImportFilePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ImportMasterPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ImportErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Ready";

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCompactLayout { get; set; } = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

    public bool IsWideLayout => !IsCompactLayout;
    public int VaultGridColumns => IsCompactLayout ? 1 : 2;
    public double MetricFontSize => IsCompactLayout ? 24 : 34;

    partial void OnIsCompactLayoutChanged(bool value)
    {
        OnPropertyChanged(nameof(IsWideLayout));
        OnPropertyChanged(nameof(VaultGridColumns));
        OnPropertyChanged(nameof(MetricFontSize));
    }

    public bool IsVaultTabActive => ActiveTab == WorkspaceTab.Vault;
    public bool IsSuggesterTabActive => ActiveTab == WorkspaceTab.Suggester;
    public bool IsAutofillTabActive => ActiveTab == WorkspaceTab.Autofill;
    public bool IsSettingsTabActive => ActiveTab == WorkspaceTab.Settings;

    public bool IsSystemTheme => SelectedThemeMode == AppThemeMode.System;
    public bool IsDarkTheme => SelectedThemeMode == AppThemeMode.Dark;
    public bool IsLightTheme => SelectedThemeMode == AppThemeMode.Light;

    public bool HasNoEntries => FilteredEntryItems.Count == 0;
    public char PasswordMaskChar => IsPasswordRevealed ? '\0' : '●';
    public string RevealButtonText => IsPasswordRevealed ? "Hide" : "Show";
    public bool CanDeleteSelected => EditingEntryId is not null;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public bool HasImportError => !string.IsNullOrEmpty(ImportErrorMessage);
    public bool IsClipboardCountdownActive => ClipboardCountdownSeconds > 0;
    public string ClipboardCountdownText => $"Clipboard clears in {ClipboardCountdownSeconds}s";
    public string EditorHeader => EditingEntryId is null ? "New Credential" : "Edit Credential";

    partial void OnActiveTabChanged(WorkspaceTab value)
    {
        OnPropertyChanged(nameof(IsVaultTabActive));
        OnPropertyChanged(nameof(IsSuggesterTabActive));
        OnPropertyChanged(nameof(IsAutofillTabActive));
        OnPropertyChanged(nameof(IsSettingsTabActive));
    }

    partial void OnSelectedThemeModeChanged(AppThemeMode value)
    {
        _themeService.SetThemeMode(value);
        OnPropertyChanged(nameof(IsSystemTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
    }

    partial void OnKeepInTrayOnCloseChanged(bool value)
    {
        _themeService.SetKeepInTrayOnClose(value);
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        _startupService.SetEnabled(value);
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    partial void OnSelectedCategoryChanged(string value) => ApplyFilter();

    partial void OnSelectedAutoLockMinutesChanged(int value)
    {
        if (value > 0)
        {
            _inactivityMonitor.Timeout = TimeSpan.FromMinutes(value);
        }
    }

    partial void OnClipboardCountdownSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(IsClipboardCountdownActive));
        OnPropertyChanged(nameof(ClipboardCountdownText));
    }

    partial void OnIsPasswordRevealedChanged(bool value)
    {
        OnPropertyChanged(nameof(PasswordMaskChar));
        OnPropertyChanged(nameof(RevealButtonText));
    }

    partial void OnEditingEntryIdChanged(Guid? value)
    {
        OnPropertyChanged(nameof(CanDeleteSelected));
        OnPropertyChanged(nameof(EditorHeader));
    }

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnImportErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasImportError));

    partial void OnSelectedEntryChanged(VaultEntry? value)
    {
        if (value is null)
        {
            return;
        }

        EditingEntryId = value.Id;
        EditTitle = value.Title;
        EditUsername = value.Username;
        EditPassword = value.Password;
        EditUrl = value.Url;
        EditCategory = string.IsNullOrWhiteSpace(value.Category) ? "General" : value.Category;
        EditNotes = value.Notes;
        IsPasswordRevealed = false;
        ErrorMessage = string.Empty;
    }

    public void RefreshAfterExternalSave(VaultEntry savedEntry)
    {
        if (_disposed || _session.IsLocked)
        {
            return;
        }

        RefreshMetrics();
        RefreshCategories();
        ApplyFilter();
        SelectedEntry = FilteredEntries.FirstOrDefault(e => e.Id == savedEntry.Id);
        StatusMessage = $"Saved \"{savedEntry.Title}\" into vault.";
    }

    [RelayCommand]
    private void SelectTab(WorkspaceTab tab) => ActiveTab = tab;

    [RelayCommand]
    private void SetThemeMode(AppThemeMode mode) => SelectedThemeMode = mode;

    [RelayCommand]
    private void StartNewEntry()
    {
        SelectedEntry = null;
        EditingEntryId = null;
        EditTitle = string.Empty;
        EditUsername = string.Empty;
        EditPassword = string.Empty;
        EditUrl = string.Empty;
        EditCategory = "General";
        EditNotes = string.Empty;
        IsPasswordRevealed = false;
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private void OpenNewEntryEditor()
    {
        StartNewEntry();
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CloseEditor() => IsEditorOpen = false;

    [RelayCommand]
    private async Task SaveEntryAsync()
    {
        ErrorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(EditTitle))
        {
            ErrorMessage = "Title is required.";
            return;
        }

        if (string.IsNullOrEmpty(EditPassword))
        {
            ErrorMessage = "Password cannot be empty.";
            return;
        }

        string category = string.IsNullOrWhiteSpace(EditCategory) ? "General" : EditCategory.Trim();

        Guid targetId;
        if (EditingEntryId is Guid existingId)
        {
            VaultEntry updated = new()
            {
                Id = existingId,
                Title = EditTitle.Trim(),
                Username = EditUsername.Trim(),
                Password = EditPassword,
                Url = EditUrl.Trim(),
                Category = category,
                Notes = EditNotes
            };
            _session.UpdateEntry(updated);
            targetId = existingId;
        }
        else
        {
            VaultEntry created = new()
            {
                Id = Guid.NewGuid(),
                Title = EditTitle.Trim(),
                Username = EditUsername.Trim(),
                Password = EditPassword,
                Url = EditUrl.Trim(),
                Category = category,
                Notes = EditNotes
            };
            _session.AddEntry(created);
            targetId = created.Id;
        }

        await _session.SaveAsync();
        RefreshMetrics();
        RefreshCategories();
        ApplyFilter();
        SelectedEntry = FilteredEntries.FirstOrDefault(e => e.Id == targetId);
        IsEditorOpen = false;
        StatusMessage = $"Saved \"{EditTitle.Trim()}\".";
    }

    [RelayCommand]
    private async Task DeleteEntryAsync()
    {
        if (EditingEntryId is not Guid id)
        {
            return;
        }

        string deletedTitle = EditTitle;
        if (_session.RemoveEntry(id))
        {
            await _session.SaveAsync();
            RefreshMetrics();
            RefreshCategories();
            ApplyFilter();

            if (FilteredEntries.Count > 0)
            {
                SelectedEntry = FilteredEntries[0];
            }
            else
            {
                StartNewEntry();
            }

            IsEditorOpen = false;
            StatusMessage = $"Deleted \"{deletedTitle}\".";
        }
    }

    [RelayCommand]
    private void ToggleRevealPassword() => IsPasswordRevealed = !IsPasswordRevealed;

    [RelayCommand]
    private async Task CopyPasswordAsync()
    {
        if (string.IsNullOrEmpty(EditPassword))
        {
            StatusMessage = "Nothing to copy.";
            return;
        }

        await _clipboardCoordinator.CopyWithAutoClearAsync(EditPassword);
        StatusMessage = "Password copied. Clipboard will auto-clear in 30s.";
    }

    [RelayCommand]
    private async Task CopyLiveSuggestedAsync()
    {
        if (string.IsNullOrEmpty(Suggester.LivePassword))
        {
            return;
        }

        await _clipboardCoordinator.CopyWithAutoClearAsync(Suggester.LivePassword);
        StatusMessage = "Suggested password copied. Clipboard will auto-clear in 30s.";
    }

    [RelayCommand]
    private async Task ClearClipboardNowAsync()
    {
        await _clipboardCoordinator.ClearNowAsync();
        StatusMessage = "Clipboard cleared.";
    }

    [RelayCommand]
    private async Task ExportVaultAsync()
    {
        ErrorMessage = string.Empty;
        string? destination = await _fileDialogService.PickSaveVaultFileAsync("passx-export.passx");
        if (string.IsNullOrWhiteSpace(destination))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => _session.ExportAsync(destination));
            StatusMessage = $"Backup saved to {Path.GetFileName(destination)}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = $"Export failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task BeginImportVaultAsync()
    {
        ErrorMessage = string.Empty;
        ImportErrorMessage = string.Empty;

        string? sourcePath = await _fileDialogService.PickOpenVaultFileAsync();
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return;
        }

        PendingImportFilePath = sourcePath;
        ImportMasterPassword = string.Empty;
        IsImportDialogOpen = true;
    }

    [RelayCommand]
    private async Task ConfirmImportVaultAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ImportErrorMessage = string.Empty;

        if (string.IsNullOrEmpty(ImportMasterPassword))
        {
            ImportErrorMessage = "Enter the master password for this backup file.";
            return;
        }

        string path = PendingImportFilePath;
        string password = ImportMasterPassword;

        IsBusy = true;
        try
        {
            int count = await Task.Run(() => VaultService.ImportEntriesAsync(path, password, _session));
            ImportMasterPassword = string.Empty;
            PendingImportFilePath = string.Empty;
            IsImportDialogOpen = false;

            RefreshMetrics();
            RefreshCategories();
            ApplyFilter();
            StatusMessage = $"Imported {count} {(count == 1 ? "entry" : "entries")} from {Path.GetFileName(path)}.";
        }
        catch (Exception ex) when (ex is VaultAuthenticationException or VaultFormatException or IOException or UnauthorizedAccessException)
        {
            ImportErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CancelImportVault()
    {
        ImportMasterPassword = string.Empty;
        PendingImportFilePath = string.Empty;
        ImportErrorMessage = string.Empty;
        IsImportDialogOpen = false;
    }

    [RelayCommand]
    private async Task SwitchVaultAsync()
    {
        string? picked = await _fileDialogService.PickOpenVaultFileAsync();
        if (string.IsNullOrWhiteSpace(picked))
        {
            return;
        }

        _themeService.SetActiveVaultPath(picked);
        DisposeClipboardAndSession();
        _onSwitchOrCreateVault?.Invoke(picked, false);
    }

    [RelayCommand]
    private async Task CreateAnotherVaultAsync()
    {
        string? picked = await _fileDialogService.PickSaveVaultFileAsync("personal.passx");
        if (string.IsNullOrWhiteSpace(picked))
        {
            return;
        }

        DisposeClipboardAndSession();
        _onSwitchOrCreateVault?.Invoke(picked, true);
    }

    private void DisposeClipboardAndSession()
    {
        if (_disposed)
        {
            return;
        }

        if (_clipboardCoordinator.IsCountdownActive)
        {
            _ = _clipboardCoordinator.ClearNowAsync();
        }

        Dispose();
    }

    [RelayCommand]
    private void OpenSuggester()
    {
        Suggester.GenerateCommand.Execute(null);
        IsSuggesterOpen = true;
    }

    [RelayCommand]
    private void CloseSuggester() => IsSuggesterOpen = false;

    [RelayCommand]
    private void LockVault() => LockInternal(reason: null);

    public void LockForInactivity() =>
        LockInternal("Vault locked automatically due to inactivity.");

    private void LockInternal(string? reason)
    {
        if (_disposed)
        {
            return;
        }

        if (_clipboardCoordinator.IsCountdownActive)
        {
            _ = _clipboardCoordinator.ClearNowAsync();
        }

        Dispose();
        _onLocked(reason);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _clipboardCoordinator.CountdownChanged -= OnClipboardCountdownChanged;
        _clipboardCoordinator.ClipboardCleared -= OnClipboardCleared;
        _inactivityMonitor.RemainingChanged -= OnInactivityRemainingChanged;

        _clipboardCoordinator.Dispose();
        _session.Lock();

        ImportMasterPassword = string.Empty;
        StartNewEntry();
        FilteredEntries.Clear();
        FilteredEntryItems.Clear();
    }

    private void OnClipboardCountdownChanged(int seconds)
    {
        Dispatcher.UIThread.Post(() => ClipboardCountdownSeconds = seconds);
    }

    private void OnClipboardCleared()
    {
        Dispatcher.UIThread.Post(() =>
        {
            ClipboardCountdownSeconds = 0;
            if (!_disposed)
            {
                StatusMessage = "Clipboard cleared.";
            }
        });
    }

    private void OnInactivityRemainingChanged(TimeSpan remaining)
    {
        Dispatcher.UIThread.Post(() => UpdateAutoLockDisplay(remaining));
    }

    private void UpdateAutoLockDisplay(TimeSpan remaining)
    {
        if (_disposed)
        {
            return;
        }

        TimeSpan clamped = remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
        AutoLockCountdownText = $"Auto-lock {(int)clamped.TotalMinutes:00}:{clamped.Seconds:00}";
    }

    private void RefreshMetrics()
    {
        IReadOnlyList<VaultEntry> entries = _session.Entries;
        VaultEntryCount = entries.Count;

        if (entries.Count == 0)
        {
            SecurityScore = 0;
            HeroBitsEntropy = (int)Math.Round(Suggester.LiveEntropyBits);
            return;
        }

        double avgEntropy = entries.Average(e => EntropyCalculator.EstimatePasswordEntropyBits(e.Password));
        HeroBitsEntropy = (int)Math.Round(avgEntropy);
        SecurityScore = Math.Clamp((int)Math.Round(avgEntropy / 90.0 * 100.0), 0, 100);
    }

    private void RefreshCategories()
    {
        string current = SelectedCategory;
        List<string> discovered = _session.Entries
            .Select(e => string.IsNullOrWhiteSpace(e.Category) ? "General" : e.Category)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Categories.Clear();
        Categories.Add(AllCategoryLabel);
        foreach (string cat in discovered)
        {
            Categories.Add(cat);
        }

        SelectedCategory = Categories.Contains(current) ? current : AllCategoryLabel;
    }

    private void ApplyFilter()
    {
        if (_session.IsLocked)
        {
            return;
        }

        string query = SearchQuery.Trim();
        string category = SelectedCategory;

        IEnumerable<VaultEntry> queryable = _session.Entries;

        if (!string.Equals(category, AllCategoryLabel, StringComparison.OrdinalIgnoreCase))
        {
            queryable = queryable.Where(e =>
                string.Equals(e.Category, category, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(query))
        {
            queryable = queryable.Where(e =>
                e.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                e.Username.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                e.Url.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                e.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                e.Notes.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        List<VaultEntry> sorted = queryable
            .OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Guid? preserveId = EditingEntryId;
        FilteredEntries.Clear();
        FilteredEntryItems.Clear();

        foreach (VaultEntry entry in sorted)
        {
            FilteredEntries.Add(entry);
            FilteredEntryItems.Add(new VaultEntryItemViewModel(
                entry,
                item => _ = CopyItemPasswordAsync(item),
                item =>
                {
                    SelectedEntry = item.Entry;
                    IsEditorOpen = true;
                }));
        }

        OnPropertyChanged(nameof(HasNoEntries));

        if (preserveId is Guid id)
        {
            VaultEntry? match = FilteredEntries.FirstOrDefault(e => e.Id == id);
            if (match is not null)
            {
                SelectedEntry = match;
            }
        }
    }

    private async Task CopyItemPasswordAsync(VaultEntryItemViewModel item)
    {
        if (string.IsNullOrEmpty(item.Entry.Password))
        {
            return;
        }

        await _clipboardCoordinator.CopyWithAutoClearAsync(item.Entry.Password);
        StatusMessage = $"Copied password for \"{item.Title}\". Clipboard will auto-clear in 30s.";
    }
}
