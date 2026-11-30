using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eventide.Core.Color;
using Eventide.Core.Geo;
using Eventide.Core.Input;
using Eventide.Core.Ipc;
using Eventide.Core.Localization;
using Eventide.Core.Settings;
using Eventide.Core.Updates;
using Eventide.Platform.Windows;

namespace Eventide.App.SettingsUi;

/// <summary>File and confirmation dialogs, provided by the window (the view model has no visual tree).</summary>
public interface IDialogs
{
    Task<string?> SaveFileAsync(string title, string suggestedName);

    Task<string?> OpenFileAsync(string title, string extension);

    Task<bool> ConfirmAsync(string title, string text, string okText);
}

/// <summary>State of a result pill (green / red / grey).</summary>
public enum PillState
{
    None,
    Ok,
    Error,
    Busy,
}

/// <summary>v0.0.5 features: red light, profiles, city search, automatic pause, hotkeys, monitors, updates, backup.</summary>
public sealed partial class SettingsViewModel
{
    private readonly DispatcherTimer _citySearchDelay = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private bool _featureLoading;
    private bool _selectingCity;

    public IDialogs? Dialogs { get; set; }

    private void InitFeatures()
    {
        _featureLoading = true;
        try
        {
            AutoPauseFullscreen = _saved.AutoPauseFullscreen;
            HotkeysEnabled = _saved.HotkeysEnabled;
            UpdateCheckEnabled = _saved.UpdateCheckEnabled;
            ShowManualCoordinates = _saved.HasLocation && string.IsNullOrWhiteSpace(_saved.LocationName);
        }
        finally
        {
            _featureLoading = false;
        }

        ReloadLists(_saved);
        ShowStoredUpdateResult(_saved);
        Loc.Changed += () =>
        {
            // Texts built in code follow a language switch.
            ReloadLists(_saved);
            Hotkeys = HotkeyMap.All.Select(h => new HotkeyItem(h)).ToList();
            if (Monitors.Count > 0)
            {
                RefreshMonitors();
            }

            ShowStoredUpdateResult(_saved);
        };
        _citySearchDelay.Tick += async (_, _) =>
        {
            _citySearchDelay.Stop();
            await RunCitySearchAsync();
        };

        // First update check when the window opens (if switched on and older than 24 h).
        if (_saved.UpdateCheckEnabled && (_saved.LastUpdateCheck is not { } last || DateTimeOffset.Now - last > TimeSpan.FromHours(24)))
        {
            _ = CheckUpdateAsync();
        }
    }

    /// <summary>Changes made in the tray (hotkeys, menu) while the window is open: take them over unless the user is editing.</summary>
    private void PickUpExternalChanges()
    {
        NotifyHotkeyConflicts();
        if (IsDirty)
        {
            return;
        }

        var fresh = _store.Load();
        if (fresh.Intensity != _saved.Intensity || fresh.CustomKelvin != _saved.CustomKelvin || fresh.RedMode != _saved.RedMode
            || fresh.DayFilter != _saved.DayFilter || fresh.DayFilterKelvin != _saved.DayFilterKelvin
            || fresh.Mode != _saved.Mode || fresh.ActiveProfile != _saved.ActiveProfile || fresh.Profiles.Count != _saved.Profiles.Count)
        {
            _saved = fresh;
            LoadFrom(fresh);
            ReloadLists(fresh);
        }
    }

    private void ReloadLists(EventideSettings s)
    {
        Profiles.Clear();
        foreach (var p in s.Profiles)
        {
            Profiles.Add(new ProfileItem(p.Name, Describe(p), string.Equals(p.Name, s.ActiveProfile, StringComparison.OrdinalIgnoreCase)));
        }

        OnPropertyChanged(nameof(HasProfiles));
        AutoPauseApps.Clear();
        foreach (var app in s.AutoPauseApps)
        {
            AutoPauseApps.Add(app);
        }

        OnPropertyChanged(nameof(HasAutoPauseApps));
    }

    private void SaveNow(Action<EventideSettings> change)
    {
        var fresh = _store.Update(change);

        // Keep the user's unsaved edits on the Filter / Schedule pages; only the stored reference moves on.
        _saved = fresh;
        Changed();
        _ = TrayClient.SendAsync(new TrayRequest(TrayCommand.Reload));
    }

    // ================================================================== Red light mode (edited value, Save)

    [ObservableProperty]
    private bool _redMode;

    partial void OnRedModeChanged(bool value) => Changed();

    // ================================================================== Profiles (saved immediately)

    public ObservableCollection<ProfileItem> Profiles { get; } = [];

    public bool HasProfiles => Profiles.Count > 0;

    [ObservableProperty]
    private string _newProfileName = string.Empty;

    [ObservableProperty]
    private string _profileMessage = string.Empty;

    private static string Describe(FilterProfile p) =>
        (p.RedMode ? Loc.T("ProfileRed") : $"{p.NightKelvin} K") + (p.DayFilter ? Loc.F("ProfileDayFmt", p.DayKelvin) : string.Empty);

    [RelayCommand]
    private void SaveProfile()
    {
        var name = NewProfileName.Trim();
        if (name.Length == 0)
        {
            ProfileMessage = Loc.T("ProfileNameMissing");
            return;
        }

        var profile = new FilterProfile(name, Intensity, (int)Math.Round(CustomKelvin), RedMode, DayFilter, (int)Math.Round(DayFilterKelvin));
        SaveNow(s =>
        {
            s.Profiles.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            s.Profiles.Add(profile);
            s.ApplyProfile(profile);
        });
        ReloadLists(_saved);
        NewProfileName = string.Empty;
        ProfileMessage = Loc.F("ProfileSavedFmt", name);
    }

    [RelayCommand]
    private void ApplyProfile(ProfileItem? item)
    {
        if (item is null || _saved.Profiles.FirstOrDefault(p => p.Name == item.Name) is not { } profile)
        {
            return;
        }

        SaveNow(s => s.ApplyProfile(profile));
        LoadFrom(_saved);
        ReloadLists(_saved);
        if (Page == SettingsPage.Filter)
        {
            SendPreviewForCurrent();
        }
    }

    [RelayCommand]
    private void DeleteProfile(ProfileItem? item)
    {
        if (item is null)
        {
            return;
        }

        SaveNow(s =>
        {
            s.Profiles.RemoveAll(p => p.Name == item.Name);
            if (s.ActiveProfile == item.Name)
            {
                s.ActiveProfile = null;
            }
        });
        ReloadLists(_saved);
        ProfileMessage = string.Empty;
    }

    private void SendPreviewForCurrent()
    {
        // Red light has no Kelvin preview; the tray shows it at night.
        if (!RedMode)
        {
            SendPreview();
        }
    }

    // ================================================================== City search (default) / coordinates

    [ObservableProperty]
    private string _locationName = string.Empty;

    [ObservableProperty]
    private string _citySearchText = string.Empty;

    [ObservableProperty]
    private bool _showManualCoordinates;

    public ObservableCollection<CityItem> CityResults { get; } = [];

    public bool HasCityResults => CityResults.Count > 0;

    public bool HasLocationName => !string.IsNullOrWhiteSpace(LocationName);

    partial void OnLocationNameChanged(string value)
    {
        OnPropertyChanged(nameof(HasLocationName));
        Changed();
    }

    partial void OnCitySearchTextChanged(string value)
    {
        _citySearchDelay.Stop();
        _citySearchDelay.Start();
    }

    private async Task RunCitySearchAsync()
    {
        var query = CitySearchText;
        var results = await Task.Run(() => CityDatabase.Search(query, 8));
        if (query != CitySearchText)
        {
            return; // typed on meanwhile
        }

        CityResults.Clear();
        foreach (var city in results)
        {
            CityResults.Add(new CityItem(city));
        }

        OnPropertyChanged(nameof(HasCityResults));
    }

    [RelayCommand]
    private void SelectCity(CityItem? item)
    {
        if (item is null)
        {
            return;
        }

        _selectingCity = true;
        try
        {
            LatitudeText = Math.Round(item.City.Latitude, 2).ToString("0.##", Loc.Culture);
            LongitudeText = Math.Round(item.City.Longitude, 2).ToString("0.##", Loc.Culture);
        }
        finally
        {
            _selectingCity = false;
        }

        LocationName = item.City.DisplayName;
        CityResults.Clear();
        OnPropertyChanged(nameof(HasCityResults));
        CitySearchText = string.Empty;
        SetLocationStatus(Loc.F("LocCityFmt", item.City.DisplayName), LocationStatus.Ok);
    }

    [RelayCommand]
    private void ToggleManualCoordinates() => ShowManualCoordinates = !ShowManualCoordinates;

    // ================================================================== Automatic pause (saved immediately)

    [ObservableProperty]
    private bool _autoPauseFullscreen;

    public ObservableCollection<string> AutoPauseApps { get; } = [];

    public bool HasAutoPauseApps => AutoPauseApps.Count > 0;

    [ObservableProperty]
    private string _newAppName = string.Empty;

    partial void OnAutoPauseFullscreenChanged(bool value)
    {
        if (!_featureLoading)
        {
            SaveNow(s => s.AutoPauseFullscreen = value);
        }
    }

    [RelayCommand]
    private void AddApp() => AddAppName(NewAppName);

    [RelayCommand]
    private async Task BrowseAppAsync()
    {
        if (Dialogs is null)
        {
            return;
        }

        var path = await Dialogs.OpenFileAsync(Loc.T("PickProgram"), "exe");
        if (path is not null)
        {
            AddAppName(path);
        }
    }

    [RelayCommand]
    private void RemoveApp(string? app)
    {
        if (app is null)
        {
            return;
        }

        SaveNow(s => s.AutoPauseApps.RemoveAll(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase)));
        ReloadLists(_saved);
    }

    private void AddAppName(string value)
    {
        var name = EventideSettings.NormalizeAppName(value);
        if (name.Length == 0)
        {
            return;
        }

        SaveNow(s =>
        {
            if (!s.AutoPauseApps.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                s.AutoPauseApps.Add(name);
            }
        });
        ReloadLists(_saved);
        NewAppName = string.Empty;
    }

    // ================================================================== Hotkeys (saved immediately)

    [ObservableProperty]
    private bool _hotkeysEnabled;

    [ObservableProperty]
    private IReadOnlyList<HotkeyItem> _hotkeys = HotkeyMap.All.Select(h => new HotkeyItem(h)).ToList();

    public string HotkeyConflictText => _status?.HotkeyConflicts is { Count: > 0 } conflicts && HotkeysEnabled
        ? Loc.F("HotkeyConflictFmt", string.Join(", ", conflicts))
        : string.Empty;

    public bool HasHotkeyConflicts => HotkeyConflictText.Length > 0;

    partial void OnHotkeysEnabledChanged(bool value)
    {
        if (!_featureLoading)
        {
            SaveNow(s => s.HotkeysEnabled = value);
        }

        NotifyHotkeyConflicts();
    }

    private void NotifyHotkeyConflicts()
    {
        OnPropertyChanged(nameof(HotkeyConflictText));
        OnPropertyChanged(nameof(HasHotkeyConflicts));
    }

    // ================================================================== Per-monitor settings (saved immediately)

    public ObservableCollection<MonitorItem> Monitors { get; } = [];

    [RelayCommand]
    private void RefreshMonitors()
    {
        Monitors.Clear();
        foreach (var display in Displays.Enumerate())
        {
            _saved.Monitors.TryGetValue(display.Key, out var stored);
            Monitors.Add(new MonitorItem(display.Key, display.FriendlyName, MonitorItem.IndexOf(stored), OnMonitorChanged));
        }

        OnPropertyChanged(nameof(HasMonitors));
    }

    public bool HasMonitors => Monitors.Count > 0;

    private void OnMonitorChanged(MonitorItem item)
    {
        // -1 = combo box detached while the list is rebuilt – never a user choice.
        if (item.SelectedIndex < 0 || item.SelectedIndex >= MonitorItem.Choices.Count)
        {
            return;
        }

        var (filter, preset) = MonitorItem.Choices[item.SelectedIndex].Value;
        SaveNow(s =>
        {
            if (filter == MonitorFilter.Global)
            {
                s.Monitors.Remove(item.Key);
            }
            else
            {
                s.Monitors[item.Key] = new MonitorSettings { Name = item.Name, Filter = filter, Preset = preset };
            }
        });
    }

    // ================================================================== Update check (opt-in)

    [ObservableProperty]
    private bool _updateCheckEnabled;

    [ObservableProperty]
    private string _updateStatusText = string.Empty;

    [ObservableProperty]
    private PillState _updateState;

    [ObservableProperty]
    private string? _updateUrl;

    [ObservableProperty]
    private bool _updateBusy;

    public bool UpdateAvailable => UpdateState == PillState.Ok && UpdateUrl is not null && _updateIsNewer;

    private bool _updateIsNewer;

    partial void OnUpdateCheckEnabledChanged(bool value)
    {
        if (!_featureLoading)
        {
            SaveNow(s => s.UpdateCheckEnabled = value);
        }
    }

    partial void OnUpdateStateChanged(PillState value) => OnPropertyChanged(nameof(UpdateAvailable));

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        UpdateBusy = true;
        UpdateState = PillState.Busy;
        UpdateStatusText = Loc.T("UpdChecking");
        try
        {
            var result = await UpdateChecker.CheckAsync(Version);
            SaveNow(s =>
            {
                s.LastUpdateCheck = DateTimeOffset.Now;
                if (result.Outcome is UpdateCheckOutcome.UpToDate or UpdateCheckOutcome.UpdateAvailable)
                {
                    s.LatestVersion = result.LatestVersion;
                    s.LatestReleaseUrl = result.ReleaseUrl;
                }
            });
            ShowUpdateResult(result);
        }
        catch (Exception)
        {
            ShowUpdateResult(new UpdateCheckResult(UpdateCheckOutcome.Failed));
        }
        finally
        {
            UpdateBusy = false;
        }
    }

    [RelayCommand]
    private void OpenRelease() => Open(UpdateUrl ?? UpdateChecker.ReleasesPage);

    private void ShowStoredUpdateResult(EventideSettings s)
    {
        if (s.LatestVersion is { } latest)
        {
            ShowUpdateResult(new UpdateCheckResult(
                UpdateChecker.IsNewer(latest, Version) ? UpdateCheckOutcome.UpdateAvailable : UpdateCheckOutcome.UpToDate,
                latest,
                s.LatestReleaseUrl));
        }
    }

    private void ShowUpdateResult(UpdateCheckResult result)
    {
        _updateIsNewer = result.Outcome == UpdateCheckOutcome.UpdateAvailable;
        UpdateUrl = result.ReleaseUrl;
        (UpdateStatusText, UpdateState) = result.Outcome switch
        {
            UpdateCheckOutcome.UpdateAvailable => (Loc.F("UpdAvailableFmt", result.LatestVersion), PillState.Ok),
            UpdateCheckOutcome.UpToDate => (Loc.F("UpdCurrentFmt", Version), PillState.Ok),
            UpdateCheckOutcome.NoReleases => (Loc.T("UpdNoReleases"), PillState.Busy),
            _ => (Loc.T("UpdFailed"), PillState.Error),
        };
        OnPropertyChanged(nameof(UpdateAvailable));
    }

    // ================================================================== Export / import / reset

    [ObservableProperty]
    private string _backupMessage = string.Empty;

    [ObservableProperty]
    private PillState _backupState;

    [RelayCommand]
    private async Task ExportSettingsAsync()
    {
        if (Dialogs is null)
        {
            return;
        }

        var path = await Dialogs.SaveFileAsync(Loc.T("ExportTitle"), $"eventide-settings-{DateTime.Now:yyyy-MM-dd}.json");
        if (path is null)
        {
            return;
        }

        try
        {
            await File.WriteAllTextAsync(path, SettingsStore.Export(_store.Load()));
            SetBackup(Loc.F("ExportOkFmt", Path.GetFileName(path)), PillState.Ok);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetBackup(Loc.T("ExportFailed"), PillState.Error);
        }
    }

    [RelayCommand]
    private async Task ImportSettingsAsync()
    {
        if (Dialogs is null)
        {
            return;
        }

        var path = await Dialogs.OpenFileAsync(Loc.T("ImportTitle"), "json");
        if (path is null)
        {
            return;
        }

        try
        {
            var json = await File.ReadAllTextAsync(path);
            _saved = _store.Import(json);
            AfterReplace();
            SetBackup(Loc.F("ImportOkFmt", Path.GetFileName(path)), PillState.Ok);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException or NotSupportedException)
        {
            SetBackup(Loc.T("ImportFailed"), PillState.Error);
        }
    }

    [RelayCommand]
    private async Task ResetSettingsAsync()
    {
        if (Dialogs is null || !await Dialogs.ConfirmAsync(Loc.T("ResetTitle"), Loc.T("ResetText"), Loc.T("BtnReset")))
        {
            return;
        }

        _saved = _store.Reset();
        AfterReplace();
        SetBackup(Loc.T("ResetOk"), PillState.Ok);
    }

    /// <summary>After import / reset: every page shows the new values, the tray reloads.</summary>
    private void AfterReplace()
    {
        Loc.SetLanguage(_saved.Language);
        LoadFrom(_saved);
        _featureLoading = true;
        try
        {
            AutoPauseFullscreen = _saved.AutoPauseFullscreen;
            HotkeysEnabled = _saved.HotkeysEnabled;
            UpdateCheckEnabled = _saved.UpdateCheckEnabled;
            ShowManualCoordinates = _saved.HasLocation && string.IsNullOrWhiteSpace(_saved.LocationName);
        }
        finally
        {
            _featureLoading = false;
        }

        // Language and pause choice without writing them back (they come from the file just written).
#pragma warning disable MVVMTK0034
        _languageIndex = _saved.Language switch { "en" => 1, "de" => 2, _ => 0 };
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(LanguageIndex));
        InitPause(_saved.PauseMinutes);
        Autostart = Platform.Windows.Autostart.IsEnabled();

        ReloadLists(_saved);
        RefreshMonitors();
        LoadAppearance(_saved);
        Eventide.App.Theme.ThemeManager.Apply(_saved);
        _ = TrayClient.SendAsync(new TrayRequest(TrayCommand.Reload));
    }

    private void SetBackup(string message, PillState state)
    {
        BackupMessage = message;
        BackupState = state;
    }
}

/// <summary>Profile chip on the Filter page.</summary>
public sealed record ProfileItem(string Name, string Detail, bool IsActive);

/// <summary>Search hit of the city search.</summary>
public sealed class CityItem(City city)
{
    public City City { get; } = city;

    public string Title => City.Name;

    public string Detail => $"{City.CountryName(City.CountryCode)} · {City.Latitude:0.00}, {City.Longitude:0.00}";
}

/// <summary>Row of the hotkey table.</summary>
public sealed class HotkeyItem(Hotkey hotkey)
{
    public string Keys => hotkey.Display;

    public string Label => Loc.T(hotkey.LabelKey);
}

/// <summary>Row of the Displays page: monitor name and what it shows at night.</summary>
public sealed partial class MonitorItem : ObservableObject
{
    /// <summary>Combo box entries: label key → (filter, preset).</summary>
    public static readonly IReadOnlyList<KeyValuePair<string, (MonitorFilter Filter, IntensityPreset Preset)>> Choices =
    [
        new("MonGlobal", (MonitorFilter.Global, IntensityPreset.Medium)),
        new("MonOff", (MonitorFilter.Off, IntensityPreset.Medium)),
        new("IntSoftTitle", (MonitorFilter.Preset, IntensityPreset.Soft)),
        new("IntMediumTitle", (MonitorFilter.Preset, IntensityPreset.Medium)),
        new("IntWarmTitle", (MonitorFilter.Preset, IntensityPreset.Warm)),
        new("IntStrongTitle", (MonitorFilter.Preset, IntensityPreset.Strong)),
        new("IntExtremeTitle", (MonitorFilter.Preset, IntensityPreset.Extreme)),
    ];

    private readonly Action<MonitorItem> _changed;

    [ObservableProperty]
    private int _selectedIndex;

    public MonitorItem(string key, string name, int selectedIndex, Action<MonitorItem> changed)
    {
        Key = key;
        Name = name;
#pragma warning disable MVVMTK0034 // start value without the change callback
        _selectedIndex = selectedIndex;
#pragma warning restore MVVMTK0034
        _changed = changed;
    }

    public string Key { get; }

    public string Name { get; }

    /// <summary>Labels of the combo box (own list per row – no binding to the window that could get lost).</summary>
    public IReadOnlyList<string> ChoiceLabels { get; } = Choices.Select(c => Loc.T(c.Key)).ToList();

    public static int IndexOf(MonitorSettings? stored)
    {
        if (stored is null || stored.Filter == MonitorFilter.Global)
        {
            return 0;
        }

        if (stored.Filter == MonitorFilter.Off)
        {
            return 1;
        }

        for (var i = 2; i < Choices.Count; i++)
        {
            if (Choices[i].Value.Preset == stored.Preset)
            {
                return i;
            }
        }

        return 0;
    }

    partial void OnSelectedIndexChanged(int value)
    {
        if (value >= 0)
        {
            _changed(this);
        }
    }
}
