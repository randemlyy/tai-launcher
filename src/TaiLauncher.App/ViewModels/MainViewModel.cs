using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;

using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaiLauncher.Core;

namespace TaiLauncher.App.ViewModels;

public partial class MainViewModel : ViewModelBase, IDisposable
{
    private readonly LauncherPaths _paths;
    private readonly InstanceStore _store;
    private readonly GameLauncher _launcher;
    private readonly StringBuilder _log = new();
    private readonly SettingsStore _settingsStore;
    private readonly LauncherSettings _settings;
    private readonly ContentStore _content;
    private readonly ModrinthClient _modrinth;
    private readonly StreamWriter? _logFile;
    private readonly ModpackImporter _packs;
    private readonly ModpackExporter _exporter;
    private readonly ModpackUpdater _updater;
    private readonly WorldStore _worlds;
    private readonly ServerStore _servers;
    private readonly LogUploader _uploader;
    private const int PackPageSize = 20;
    private ModrinthSearchQuery? _lastPackQuery;
    private int _packFetched;
    private bool _packCategoriesLoaded;
    private bool _loadingPackCategories;
    private bool _searchAgain;
    private bool _packSearchAgain;
    private List<(string Name, string Type)> _versionCatalog = [];

    private Instance? _attached;
    private string? _trackedInstanceId;
    private string? _trackedVersion;
    private string? _trackedLoader;
    private string? _trackedLoaderVersion;
    private bool _restorePointCapturedForEdit;
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _updatesCts;
    private readonly Dictionary<ContentType, List<CategoryOption>> _categoryCache = new();
    private readonly ModrinthCacheStore _identityStore;
    private readonly Dictionary<string, ContentIdentity> _identities;
    private readonly Dictionary<string, (long Length, DateTime Modified, string Sha1)> _hashCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _identityMisses = new(StringComparer.OrdinalIgnoreCase);

    private const int PageSize = 20;
    private ModrinthSearchQuery? _lastQuery;
    private int _fetched;

    private LaunchSession? _session;
    private string? _runningInstanceId;
    private bool _opened;
    private static readonly bool UpdatesEnabled = true;

    public ObservableCollection<Instance> RailInstances { get; } = new();

    public string[] InstanceSortOptions { get; } = ["Name", "Last played"];

    [ObservableProperty]
    public partial string InstanceSearch { get; set; } = "";

    [ObservableProperty]
    public partial string InstanceSort { get; set; } = "Name";

    private bool _refreshingRail;

    public ObservableCollection<Instance> Instances { get; } = new();
    public ObservableCollection<string> Versions { get; } = new();
    public ObservableCollection<ModrinthSearchHit> SearchResults { get; } = new();

    public ObservableCollection<ModrinthSearchHit> PackResults { get; } = new();
    public ObservableCollection<PackVersionOption> PackVersions { get; } = new();
    public ObservableCollection<CategoryOption> PackCategoryOptions { get; } = new();
    public ObservableCollection<string> PackVersionFilters { get; } = new();
    public string[] PackLoaderOptions { get; } = ["Any loader", "Fabric", "Quilt", "Forge", "NeoForge"];

    public ObservableCollection<CategoryOption> CategoryOptions { get; } = new();

    public ObservableCollection<string> JavaPaths { get; } = new();

    public SortOption[] SortOptions { get; } =
    [
        new("Downloads", "downloads"),
        new("Relevance", "relevance"),
        new("Newest", "newest"),
        new("Recently updated", "updated")
    ];

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial SortOption? SelectedSort { get; set; }

    public ObservableCollection<ContentRow> ContentFiles { get; } = new();

    public string[] RamOptions { get; } = ["1024", "2048", "4096", "6144", "8192", "12288", "16384"];

    [ObservableProperty]
    public partial string RamInput { get; set; } = "4096";

    public string[] LoaderOptions { get; } = ["Vanilla", "Fabric", "Quilt", "Forge", "NeoForge"];

    [ObservableProperty]
    public partial bool IncludePrereleaseVersions { get; set; }

    partial void OnIncludePrereleaseVersionsChanged(bool value)
    {
        _settings.IncludePrereleaseVersions = value;
        _settingsStore.Save(_settings);
        RefreshVersionChoices();
    }
    
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccount))]
    [NotifyPropertyChangedFor(nameof(SetupButtonText))]
    public partial string Username { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNameValid))]
    public partial string NameInput { get; set; } = "";

    [ObservableProperty]
    public partial bool IsSettingUp { get; set; }

    public ObservableCollection<string> Accounts { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNewAccountNameValid))]
    public partial string NewAccountName { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRemoveAccount))]
    public partial string? SelectedAccount { get; set; }



    public bool HasAccount => !string.IsNullOrEmpty(Username);
    public bool IsNameValid => Regex.IsMatch(NameInput, "^[A-Za-z0-9_]{3,16}$");
    public string SetupButtonText => HasAccount ? "Save" : "Start playing";
    public bool IsNewAccountNameValid => Regex.IsMatch(NewAccountName.Trim(), "^[A-Za-z0-9_]{3,16}$");
    public bool CanRemoveAccount => SelectedAccount is not null;

    partial void OnSelectedAccountChanged(string? value)
    {
        if (string.IsNullOrEmpty(value) || string.Equals(value, Username, StringComparison.OrdinalIgnoreCase))
            return;
        Username = value;
        _settings.Username = value;
        _settings.Accounts = Accounts.ToList();
        _settingsStore.Save(_settings);
        Status = $"Switched to {value}";

    }

    [ObservableProperty]
    public partial string Status { get; set; } = "Ready";

    [ObservableProperty]
    public partial double ProgressPercent { get; set; }

    [ObservableProperty]
    public partial string LogText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ConfirmFileDelete { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNavVisible))]
    public partial bool IsEditOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNavVisible))]
    public partial bool IsSettingsOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNavVisible))]
    public partial bool IsAccountsOpen { get; set; }


    public bool IsNavVisible => !IsEditOpen && !IsSettingsOpen && !IsAccountsOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContentTab))]
    [NotifyPropertyChangedFor(nameof(IsContentListTab))]
    [NotifyPropertyChangedFor(nameof(IsModpacksPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsWorldsPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsServersPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsBrowseSupported))]
    [NotifyPropertyChangedFor(nameof(IsInstalledTab))]
    [NotifyPropertyChangedFor(nameof(IsBrowseTab))]
    [NotifyPropertyChangedFor(nameof(IsModTab))]
    [NotifyPropertyChangedFor(nameof(IsPackTab))]
    [NotifyPropertyChangedFor(nameof(IsShaderTab))]
    public partial bool IsLogsTab { get; set; }

    public bool IsContentTab => !IsLogsTab && !IsModpacksTab;
    public bool IsContentListTab => IsContentTab && !IsWorldsTab && !IsServersTab;
    public bool IsModpacksPanelVisible => IsModpacksTab && !IsLogsTab;
    public bool IsWorldsPanelVisible => IsContentTab && IsWorldsTab;
    public bool IsServersPanelVisible => IsContentTab && IsServersTab;
    public bool IsBrowseSupported => IsContentTab && !IsWorldsTab && !IsServersTab;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInstance))]
    [NotifyPropertyChangedFor(nameof(CanLaunch))]
    [NotifyPropertyChangedFor(nameof(SearchPlaceholder))]
    [NotifyPropertyChangedFor(nameof(SelectedRailItem))]
    [NotifyPropertyChangedFor(nameof(CanBeginAddServer))]
    [NotifyPropertyChangedFor(nameof(HasRestorePoint))]
    [NotifyPropertyChangedFor(nameof(RestorePointSummary))]
    public partial Instance? SelectedInstance { get; set; }

    public bool HasRestorePoint => SelectedInstance is { } instance && _store.GetRestorePoint(instance.Id) is not null;

    public string RestorePointSummary
    {
        get
        {
            var point = SelectedInstance is { } instance ? _store.GetRestorePoint(instance.Id) : null;
            return point is null ? "" : $"Before {point.Version} / {point.Loader}";
        }
    }

    public ObservableCollection<WorldInfo> Worlds { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedWorld))]
    [NotifyPropertyChangedFor(nameof(CanActOnWorld))]
    public partial WorldInfo? SelectedWorld { get; set; }

    public bool HasSelectedWorld => SelectedWorld is not null;
    public bool CanActOnWorld => HasSelectedWorld && !IsBusy;

    [ObservableProperty]
    public partial bool HasWorlds { get; set; }

    [ObservableProperty]
    public partial bool ConfirmWorldDelete { get; set; }

    public ObservableCollection<ServerInfo> Servers { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedServer))]
    [NotifyPropertyChangedFor(nameof(CanActOnServer))]
    [NotifyPropertyChangedFor(nameof(CanJoinServer))]
    public partial ServerInfo? SelectedServer { get; set; }

    public bool HasSelectedServer => SelectedServer is not null;
    public bool CanActOnServer => HasSelectedServer && !IsBusy;
    public bool CanJoinServer => HasSelectedServer && !IsBusy && !IsRunning;

    [ObservableProperty]
    public partial bool HasServers { get; set; }

    [ObservableProperty]
    public partial bool ConfirmServerDelete { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanBeginAddServer))]
    public partial bool IsAddingServer { get; set; }

    [ObservableProperty]
    public partial string NewServerName { get; set; } = "";

    [ObservableProperty]
    public partial string NewServerHost { get; set; } = "";

    [ObservableProperty]
    public partial string NewServerPort { get; set; } = "25565";

    public bool CanBeginAddServer => HasInstance && !IsAddingServer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContentListTab))]
    [NotifyPropertyChangedFor(nameof(IsWorldsPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsBrowseSupported))]
    [NotifyPropertyChangedFor(nameof(IsInstalledTab))]
    [NotifyPropertyChangedFor(nameof(IsBrowseTab))]
    [NotifyPropertyChangedFor(nameof(IsModTab))]
    [NotifyPropertyChangedFor(nameof(IsPackTab))]
    [NotifyPropertyChangedFor(nameof(IsShaderTab))]
    public partial bool IsWorldsTab { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContentListTab))]
    [NotifyPropertyChangedFor(nameof(IsServersPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsBrowseSupported))]
    [NotifyPropertyChangedFor(nameof(IsInstalledTab))]
    [NotifyPropertyChangedFor(nameof(IsBrowseTab))]
    [NotifyPropertyChangedFor(nameof(IsModTab))]
    [NotifyPropertyChangedFor(nameof(IsPackTab))]
    [NotifyPropertyChangedFor(nameof(IsShaderTab))]
    public partial bool IsServersTab { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContentTab))]
    [NotifyPropertyChangedFor(nameof(IsContentListTab))]
    [NotifyPropertyChangedFor(nameof(IsModpacksPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsWorldsPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsServersPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsBrowseSupported))]
    [NotifyPropertyChangedFor(nameof(IsInstalledTab))]
    [NotifyPropertyChangedFor(nameof(IsBrowseTab))]
    [NotifyPropertyChangedFor(nameof(IsModTab))]
    [NotifyPropertyChangedFor(nameof(IsPackTab))]
    [NotifyPropertyChangedFor(nameof(IsShaderTab))]
    public partial bool IsModpacksTab { get; set; }

    public Instance? SelectedRailItem
    {
        get => SelectedInstance;
        set
        {
            if (!_refreshingRail && value is not null)
                SelectedInstance = value;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedFile))]
    public partial ContentRow? SelectedFile { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyPropertyChangedFor(nameof(CanLaunch))]
    [NotifyPropertyChangedFor(nameof(CanLoadMore))]
    [NotifyPropertyChangedFor(nameof(CanLoadMorePacks))]
    [NotifyPropertyChangedFor(nameof(CanCreatePack))]
    [NotifyPropertyChangedFor(nameof(CanUpdateModpack))]
    [NotifyPropertyChangedFor(nameof(CanActOnWorld))]
    [NotifyPropertyChangedFor(nameof(CanActOnServer))]
    [NotifyPropertyChangedFor(nameof(CanJoinServer))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLaunch))]
    [NotifyPropertyChangedFor(nameof(CanJoinServer))]
    [NotifyPropertyChangedFor(nameof(CanCreatePack))]
    [NotifyPropertyChangedFor(nameof(CanUpdateModpack))]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUpdateModpack))]
    public partial bool HasModpack { get; set; }

    [ObservableProperty]
    public partial bool HasCrash { get; set; }

    public bool CanUpdateModpack => HasModpack && !IsBusy && !IsRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsModSelected))]
    [NotifyPropertyChangedFor(nameof(IsPackSelected))]
    [NotifyPropertyChangedFor(nameof(IsShaderSelected))]
    [NotifyPropertyChangedFor(nameof(IsModTab))]
    [NotifyPropertyChangedFor(nameof(IsPackTab))]
    [NotifyPropertyChangedFor(nameof(IsShaderTab))]
    [NotifyPropertyChangedFor(nameof(SearchPlaceholder))]
    [NotifyPropertyChangedFor(nameof(EmptyText))]
    public partial ContentType SelectedType { get; set; } = ContentType.Mod;

    public bool IsModSelected => SelectedType == ContentType.Mod;
    public bool IsPackSelected => SelectedType == ContentType.ResourcePack;
    public bool IsShaderSelected => SelectedType == ContentType.Shader;
    public bool IsModTab => IsContentTab && !IsWorldsTab && !IsServersTab && IsModSelected;
    public bool IsPackTab => IsContentTab && !IsWorldsTab && !IsServersTab && IsPackSelected;
    public bool IsShaderTab => IsContentTab && !IsWorldsTab && !IsServersTab && IsShaderSelected;
    public string EmptyText => SelectedType.EmptyText();

    [ObservableProperty]
    public partial bool HasFiles { get; set; }

    public bool HasSelectedFile => SelectedFile is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInstalledMode))]
    [NotifyPropertyChangedFor(nameof(IsInstalledTab))]
    [NotifyPropertyChangedFor(nameof(IsBrowseTab))]
    public partial bool IsBrowse { get; set; }

    public bool IsInstalledMode => !IsBrowse;
    public bool IsInstalledTab => IsContentTab && !IsWorldsTab && !IsServersTab && IsInstalledMode;
    public bool IsBrowseTab => IsContentTab && !IsWorldsTab && !IsServersTab && IsBrowse;
    public bool HasInstance => SelectedInstance is not null;
    public bool CanLaunch => HasInstance && !IsBusy && !IsRunning;
    public string SearchPlaceholder => SelectedInstance is null
        ? "Search Modrinth"
        : SelectedType == ContentType.Mod
            ? $"Search {SelectedInstance.Loader} {SelectedInstance.Version}"
            : $"Search {SelectedInstance.Version}";

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLoadMore))]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial bool HasResults { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLoadMore))]
    public partial bool HasMore { get; set; }

    public bool CanLoadMore => HasMore && !IsSearching && !IsBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedHit))]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    public partial ModrinthSearchHit? SelectedHit { get; set; }

    public bool HasSelectedHit => SelectedHit is not null;
    public bool CanInstall => HasSelectedHit && !IsBusy;

    [ObservableProperty]
    public partial string PackSearchText { get; set; } = "";

    [ObservableProperty]
    public partial string SelectedPackVersionFilter { get; set; } = "Any version";

    [ObservableProperty]
    public partial string SelectedPackLoader { get; set; } = "Any loader";

    [ObservableProperty]
    public partial CategoryOption? SelectedPackCategory { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLoadMorePacks))]
    [NotifyPropertyChangedFor(nameof(CanCreatePack))]
    public partial bool IsPackSearching { get; set; }

    [ObservableProperty]
    public partial bool HasPackResults { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLoadMorePacks))]
    public partial bool HasMorePacks { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreatePack))]
    public partial ModrinthSearchHit? SelectedPack { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreatePack))]
    public partial PackVersionOption? SelectedPackVersionOption { get; set; }

    public bool CanLoadMorePacks => HasMorePacks && !IsPackSearching && !IsBusy;
    public bool CanCreatePack => SelectedPack is not null && SelectedPackVersionOption is not null && !IsBusy && !IsPackSearching && !IsRunning;

    [ObservableProperty]
    public partial string DefaultJvmArgs { get; set; } = "";

    [ObservableProperty]
    public partial string DefaultGameArgs { get; set; } = "";

    [ObservableProperty]
    public partial string DefaultEnvVars { get; set; } = "";

    [ObservableProperty]
    public partial string DefaultInstanceVersion { get; set; } = "1.21.4";

    [ObservableProperty]
    public partial string DefaultInstanceLoader { get; set; } = "Vanilla";

    [ObservableProperty]
    public partial string DefaultInstanceRamInput { get; set; } = "4096";

    partial void OnDefaultJvmArgsChanged(string value)
    {
        _settings.DefaultJvmArgs = value;
        _settingsStore.Save(_settings);
    }

    partial void OnDefaultGameArgsChanged(string value)
    {
        _settings.DefaultGameArgs = value;
        _settingsStore.Save(_settings);
    }

    partial void OnDefaultEnvVarsChanged(string value)
    {
        _settings.DefaultEnvVars = value;
        _settingsStore.Save(_settings);
    }

    partial void OnDefaultInstanceVersionChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            var saved = string.IsNullOrWhiteSpace(_settings.DefaultInstanceVersion)
                ? "1.21.4"
                : _settings.DefaultInstanceVersion;
            if (!string.IsNullOrWhiteSpace(saved))
                DefaultInstanceVersion = saved;
            return;
        }

        _settings.DefaultInstanceVersion = value;
        _settingsStore.Save(_settings);
        RefreshVersionChoices();
    }

    partial void OnDefaultInstanceLoaderChanged(string value)
    {
        _settings.DefaultInstanceLoader = value;
        _settingsStore.Save(_settings);
    }

    partial void OnDefaultInstanceRamInputChanged(string value)
    {
        if (!int.TryParse(value, out var ramMb) || !RamOptions.Contains(value))
            return;

        _settings.DefaultInstanceRamMb = ramMb;
        _settingsStore.Save(_settings);
    }

    [ObservableProperty]
    public partial bool ConfirmDelete { get; set; }

    [RelayCommand]
    private void ShowLogs()
    {
        IsLogsTab = !IsLogsTab;
        if (IsLogsTab)
            IsModpacksTab = false;
        Status = "Ready";
    }

    [RelayCommand]
    private void ToggleEdit()
    {
        ConfirmDelete = false;

        if (!IsEditOpen)
        {
            TrackSelectedInstanceSettings();
            IsLogsTab = false;
            IsSettingsOpen = false;
            IsAccountsOpen = false;
        }

        IsEditOpen = !IsEditOpen;
    }

    [RelayCommand]
    private void ToggleSettings()
    {
        if (!IsSettingsOpen)
        {
            IsEditOpen = false;
            IsAccountsOpen = false;
            ConfirmDelete = false;
        }

        IsSettingsOpen = !IsSettingsOpen;
    }

    [RelayCommand]
    private void ToggleAccounts()
    {
        if (!IsAccountsOpen)
        {
            IsEditOpen = false;
            IsSettingsOpen = false;
            ConfirmDelete = false;
        }

        IsAccountsOpen = !IsAccountsOpen;
    }

    [RelayCommand]
    private void ShowMods() => ShowType(ContentType.Mod);

    [RelayCommand]
    private void ShowPacks() => ShowType(ContentType.ResourcePack);

    [RelayCommand]
    private void ShowShaders() => ShowType(ContentType.Shader);

    private void ShowType(ContentType type)
    {
        IsLogsTab = false;
        IsModpacksTab = false;
        IsWorldsTab = false;
        IsServersTab = false;
        SelectedType = type;

        if (!IsBrowse)
            Status = ContentFiles.Count == 0 ? "nothing installed yet" : $"{ContentFiles.Count} installed";
    }

    [RelayCommand]
    private void ShowWorlds()
    {
        IsLogsTab = false;
        IsModpacksTab = false;

        IsServersTab = false;
        IsWorldsTab = true;
        IsAddingServer = false;
        RefreshWorlds();
        Status = Worlds.Count == 0 ? "No worlds yet" : $"{Worlds.Count} {(Worlds.Count == 1 ? "world" : "worlds")}";
    }

    [RelayCommand]
    private void OpenWorldsFolder()
    {
        if (SelectedInstance is not null)
            OpenDirectory(_paths.InstanceSaves(SelectedInstance.Id));
    }

    [RelayCommand]
    private void OpenScreenshotsFolder()
    {
        if (SelectedInstance is not null)
            OpenDirectory(_paths.InstanceScreenshots(SelectedInstance.Id));
    }

    private void RefreshWorlds()
    {
        Worlds.Clear();
        SelectedWorld = null;
        ConfirmWorldDelete = false;

        if (SelectedInstance is not null)
        {
            foreach (var world in _worlds.List(SelectedInstance.Id))
                Worlds.Add(world);
        }

        HasWorlds = Worlds.Count > 0;
    }

    [RelayCommand]
    private void ShowServers()
    {
        IsLogsTab = false;
        IsModpacksTab = false;
        IsWorldsTab = false;
        IsServersTab = true;
        CancelAddServer();
        RefreshServers();
        Status = Servers.Count == 0 ? "No servers yet" : $"{Servers.Count} {(Servers.Count == 1 ? "server" : "servers")}";
    }

    private void RefreshServers()
    {
        var previousId = SelectedServer?.Id;

        Servers.Clear();
        SelectedServer = null;
        ConfirmServerDelete = false;

        if (SelectedInstance is not null)
        {
            foreach (var server in _servers.List(SelectedInstance.Id))
                Servers.Add(server);
        }

        HasServers = Servers.Count > 0;
        SelectedServer = Servers.FirstOrDefault(server => server.Id == previousId);
    }

    [RelayCommand]
    private void BeginAddServer()
    {
        if (!HasInstance)
            return;

        ConfirmServerDelete = false;
        NewServerName = "";
        NewServerHost = "";
        NewServerPort = "25565";
        IsAddingServer = true;
    }

    [RelayCommand]
    private void CancelAddServer()
    {
        IsAddingServer = false;
        NewServerName = "";
        NewServerHost = "";
        NewServerPort = "25565";
    }

    [RelayCommand]
    private void SaveServer()
    {
        if (SelectedInstance is not { } instance)
            return;

        ServerInfo? added;
        var error = "";

        try
        {
            added = _servers.Add(instance.Id, NewServerName, NewServerHost, NewServerPort, out error);
        }
        catch (Exception ex)
        {
            Status = "could not save server: " + ex.Message;
            return;
        }

        if (added is null)
        {
            Status = error;
            return;
        }

        CancelAddServer();
        RefreshServers();
        SelectedServer = Servers.FirstOrDefault(server => server.Id == added.Id);
        Status = $"added {added.Name}";
    }

    [RelayCommand]
    private void DeleteSelectedServer()
    {
        if (SelectedInstance is not { } instance || SelectedServer is not { } server || IsBusy)
            return;

        if (!ConfirmServerDelete)
        {
            ConfirmServerDelete = true;
            return;
        }

        try
        {
            _servers.Remove(instance.Id, server.Id);
        }
        catch (Exception ex)
        {
            Status = "could not delete server: " + ex.Message;
            return;
        }

        RefreshServers();
        Status = $"deleted {server.Name}";
    }

    public string? GetBackupsFolder()
    {
        if (SelectedInstance is null)
            return null;
        
        var dir = _paths.InstanceBackups(SelectedInstance.Id);
        Directory.CreateDirectory(dir);
        return dir;
    }

    [RelayCommand]
    private void OpenBackupsFolder()
    {
        if (GetBackupsFolder() is { } dir)
            OpenDirectory(dir);
    }

    [RelayCommand]
    private async Task BackupWorld()
    {
        if (SelectedInstance is not { } instance || SelectedWorld is not { } world || IsBusy)
            return;
        
        await RunBusyAsync(async ct =>
        {
            Status = $"backing up {world.Name}...";

            var progress = new Progress<FileProgress>(file =>
            {
                ProgressPercent = file.Percent;
                Status = file.BytesTotal > 0
                    ? $"backing up {world.Name} · {file.BytesDone / 1_000_000.0:0.0} / {file.BytesTotal / 1_000_000.0:0.0} MB"
                    : $"backing up {world.Name}...";
            });

            var zip = await Task.Run(() => _worlds.Backup(instance.Id, world, progress, ct), ct);
            Status = $"backed up {world.Name} ({Path.GetFileName(zip)})";
        }, _ => $"could not back up {world.Name}, try again");
    }

    [RelayCommand]
    private async Task BackupAllWorlds()
    {
        if (SelectedInstance is not { } instance || !HasWorlds || IsBusy)
            return;
        
        var list = Worlds.ToList();

        await RunBusyAsync(async ct =>
        {
            for (var i = 0; i < list.Count; i++)
            {
                var world = list[i];
                var index = i;

                var progress = new Progress<FileProgress>(file =>
                {
                    ProgressPercent = Math.Clamp((index + file.Percent / 100.0) * 100.0 / list.Count, 0, 100);
                    Status = $"backing up {world.Name} ({index +1 }/{list.Count})...";
                });

                await Task.Run(() => _worlds.Backup(instance.Id, world, progress, ct), ct);
            }

            Status = $"backed up {list.Count} {(list.Count == 1 ? "world" : "worlds")}";
        }, _ => "could not back up all worlds, try again");
    }

    public async Task RestoreWorld(string? zipPath)
    {
        if (SelectedInstance is not { } instance || string.IsNullOrWhiteSpace(zipPath))
            return;
        
        await RunBusyAsync(async ct =>
        {
            Status = "restoring world...";
            var folder = await Task.Run(() => _worlds.Restore(instance.Id, zipPath), ct);
            RefreshWorlds();
            Status = $"restored {folder}";
        }, ex => ex is InvalidDataException ? ex.Message : "could not restore that backup");
    }

    [RelayCommand]
    private void DeleteSelectedWorld()
    {
        if (SelectedWorld is null)
            return;
        
        if (!ConfirmWorldDelete)
        {
            ConfirmWorldDelete = true;
            return;
        }

        var world = SelectedWorld;

        try
        {
            _worlds.Delete(world);
        }
        catch (Exception ex)
        {
            Status = "could not delete world: " + ex.Message;
            return;
        }

        RefreshWorlds();
        Status = $"deleted {world.Name}";
    }

    [RelayCommand]
    private void ShowInstalled()
    {
        IsLogsTab = false;
        IsModpacksTab = false;

        IsBrowse = false;
        RefreshContent();
        Status = ContentFiles.Count == 0 ? "nothing installed yet" : $"{ContentFiles.Count} installed";
    }

    [RelayCommand]
    private void ShowBrowse()
    {
        if (SelectedInstance is null)
        {
            Status = "pick an instance before browsing";
            return;
        }

        IsLogsTab = false;
        IsModpacksTab = false;
        IsBrowse = true;
        _ = LoadCategoriesAsync(SelectedType);
        _ = Search();
    }

    [RelayCommand]
    private void ShowModpacks()
    {
        IsLogsTab = false;
        IsWorldsTab = false;
        IsServersTab = false;
        IsAddingServer = false;
        IsModpacksTab = true;
        _ = LoadPackCategoriesAsync();
        _ = SearchPacks();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SearchPacks()
    {
        if (IsBusy)
            return;

        if (IsPackSearching)
        {
            _packSearchAgain = true;
            return;
        }
        
        IsPackSearching = true;

        try
        {
            var text = PackSearchText.Trim();
            var version = SelectedPackVersionFilter == "Any version" ? null : SelectedPackVersionFilter;
            var loader = PackLoaderSlug(SelectedPackLoader);
            var query = new ModrinthSearchQuery
            {
                Text = text,
                ProjectType = "modpack",
                Category = SelectedPackCategory?.Slug,
                Loader = loader,
                GameVersion = version,
                Index = text.Length == 0 ? "downloads" : "relevance",
                Limit = PackPageSize,
            };


            Status = text.Length == 0 ? "loading popular modpacks..." : $"searching for {text}...";

            var page = await _modrinth.SearchAsync(query);

            if (_packSearchAgain)
                return;

            _lastPackQuery = query;
            _packFetched = page.Hits.Count;
            ApplyPackResults(page, append: false);

            Status = !HasPackResults
                ? "no modpacks matched, try another filter"
                : page.TotalHits == 1
                    ? "1 modpack"
                    : $"{page.TotalHits} modpacks";
        }
        catch (Exception ex)
        {
            Status = "Modrinth did not answer, try again";
            AppendLog(ex.ToString());
        }
        finally
        {
            IsPackSearching = false;
            if (_packSearchAgain)
            {
                _packSearchAgain = false;
                _ = SearchPacks();
            }
        }
    }

    [RelayCommand]
    private async Task LoadMorePacks()
    {
        if (_lastPackQuery is not { } query || !HasMorePacks || IsPackSearching || IsBusy)
            return;
        
        IsPackSearching = true;

        try
        {
            Status = "loading more...";

            var page = await _modrinth.SearchAsync(query with { Offset = _packFetched });

            _packFetched += page.Hits.Count;
            ApplyPackResults(page, append: true);

            Status = $"showing {PackResults.Count} of {page.TotalHits}";
        }
        catch (Exception ex)
        {
            Status = "Modrinth did not answer, try again";
            AppendLog(ex.ToString());
        }
        finally
        {
            IsPackSearching = false;
        }
    }

    private void ApplyPackResults(ModrinthSearchResponse page, bool append)
    {
        if (!append)
        {
            PackResults.Clear();
            SelectedPack = null;
            PackVersions.Clear();
            SelectedPackVersionOption = null;
        }

        var seen = PackResults.Select(hit => hit.ProjectId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var hit in page.Hits.Where(hit => seen.Add(hit.ProjectId)))
            PackResults.Add(hit);
        
        HasPackResults = PackResults.Count > 0;
        HasMorePacks = page.Hits.Count > 0 && _packFetched < page.TotalHits;
    }

    private async Task LoadPackCategoriesAsync()
    {
        if (_packCategoriesLoaded)
            return;
        
        _packCategoriesLoaded = true;

        try
        {
            var categories = await _modrinth.GetCategoriesAsync();
            _loadingPackCategories = true;

            PackCategoryOptions.Clear();
            PackCategoryOptions.Add(new CategoryOption("Any category", null));

            foreach (var option in categories
                .Where(category => category.ProjectType == "modpack" && category.Header == "categories")
                .Select(category => new CategoryOption(CategoryLabel(category.Name), category.Name))
                .OrderBy(option => option.Label, StringComparer.OrdinalIgnoreCase))
            {
                PackCategoryOptions.Add(option);
            }
            
            SelectedPackCategory = PackCategoryOptions[0];
        }
        catch (Exception ex)
        {
            _packCategoriesLoaded = false;
            AppendLog("could not load categories: " + ex.Message);
        }
        finally
        {
            _loadingPackCategories = false;
        }
    }

        [RelayCommand]
    private async Task CreatePackInstance()
    {
        if (SelectedPack is not { } pack || SelectedPackVersionOption is not { } option || IsBusy || IsRunning || IsPackSearching)
            return;

        var version = option.Version;
        var name = pack.Title;

        await RunBusyAsync(async ct =>
        {
            var temp = Path.Combine(Path.GetTempPath(), "tai-mrpack-" + Guid.NewGuid().ToString("n")[..8]);
            Directory.CreateDirectory(temp);

            try
            {
                Status = $"Downloading {name}...";

                var progress = new Progress<FileProgress>(file =>
                {
                    ProgressPercent = file.Percent;
                    Status = $"Downloading {name} · {file.BytesDone / 1_000_000.0:0.0} / {file.BytesTotal / 1_000_000.0:0.0} MB";
                });

                var file = await _modrinth.DownloadAsync(version, temp, progress, ct);
                ct.ThrowIfCancellationRequested();

                Status = $"Importing {name}...";

                var instance = await _packs.ImportAsync(file, ct, pack.ProjectId, version.Id);

                Instances.Add(instance);
                RefreshRail();

                IsLogsTab = false;
                IsModpacksTab = false;
                IsWorldsTab = false;
                IsServersTab = false;
                IsBrowse = false;
                SelectedType = ContentType.Mod;
                SelectedInstance = instance;
                RefreshContent();

                Status = $"Created {instance.Name}";
            }
            finally
            {
                try
                {
                    Directory.Delete(temp, true);
                }
                catch
                {
                }
            }
        }, _ => $"Could not create an instance from {name}, try again");
    }

    private async Task LoadPackVersionsAsync(ModrinthSearchHit hit)
    {
        try
        {
            var loader = PackLoaderSlug(SelectedPackLoader);
            var version = SelectedPackVersionFilter == "Any version" ? null : SelectedPackVersionFilter;
            var versions = await _modrinth.GetVersionsAsync(hit.ProjectId, loader, version);

            if (SelectedPack?.ProjectId != hit.ProjectId
                || PackLoaderSlug(SelectedPackLoader) != loader
                || (SelectedPackVersionFilter == "Any version" ? null : SelectedPackVersionFilter) != version)
                return;

            var ordered = versions
                .OrderByDescending(item => item.VersionType == "release")
                .ThenByDescending(item => item.DatePublished)
                .Select(item => new PackVersionOption(item, $"{item.VersionNumber} · {item.VersionType}"))
                .ToList();

            PackVersions.Clear();

            foreach (var item in ordered)
                PackVersions.Add(item);

            SelectedPackVersionOption = PackVersions.FirstOrDefault();

            Status = PackVersions.Count == 0
                ? $"No versions of {hit.Title} match those filters"
                : $"{hit.Title}: {PackVersions.Count} {(PackVersions.Count == 1 ? "version" : "versions")}";
        }
        catch (Exception ex)
        {
            Status = "Could not load versions, try again";
            AppendLog(ex.ToString());
        }
    }

    private static string? PackLoaderSlug(string loader) => loader switch
    {
        "Fabric" => "fabric",
        "Quilt" => "quilt",
        "Forge" => "forge",
        "NeoForge" => "neoforge",
        _ => null,
    };


    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Search()
    {
        if (SelectedInstance is not { } instance || IsBusy)
            return;

        if (IsSearching)
        {
            _searchAgain = true;
            return;
        }

        IsSearching = true;

        try
        {
            var text = SearchText.Trim();
            var category = SelectedCategory?.Slug;
            var type = SelectedType;
            var query = new ModrinthSearchQuery
            {
                Text = text,
                ProjectType = type.ProjectType(),
                Category = category,
                Loader = type == ContentType.Mod ? LoaderSlug(instance.Loader) : null,
                GameVersion = instance.Version,
                Index = SelectedSort?.Index ?? "downloads",
                Limit = PageSize,
            };

            Status = text.Length == 0
                ? category is null
                    ? "loading popular picks..."
                    : "loading popular picks in that category..."
                : $"searching for {text}...";

            var page = await _modrinth.SearchAsync(query);

            if (_searchAgain || SelectedInstance?.Id != instance.Id || SelectedType != type)
                return;

            _lastQuery = query;
            _fetched = page.Hits.Count;
            ApplyResults(page, append: false);

            var scope = SelectedCategory?.Label is { } label ? $" in {label}" : "";
            Status = !HasResults
                ? "nothing matched, try another category or fewer words"
                : page.TotalHits == 1
                    ? $"1 result{scope}"
                    : $"{page.TotalHits} results{scope}";
        }
        catch (Exception ex)
        {
            Status = "Modrinth didn't answer, try again";
            AppendLog(ex.ToString());
        }
        finally
        {
            IsSearching = false;
            if (_searchAgain)
            {
                _searchAgain = false;
                _ = Search();
            }
        }
    }

    [RelayCommand]
    private async Task LoadMore()
    {
        if (_lastQuery is not { } query || !HasMore || IsSearching || IsBusy || SelectedInstance is not { } instance)
            return;

        IsSearching = true;

        try
        {
            var type = SelectedType;
            Status = "loading more...";

            var page = await _modrinth.SearchAsync(query with { Offset = _fetched });

            if (SelectedInstance?.Id != instance.Id || SelectedType != type)
                return;

            _fetched += page.Hits.Count;
            ApplyResults(page, append: true);

            Status = $"showing {SearchResults.Count} of {page.TotalHits}";
        }
        catch (Exception ex)
        {
            Status = "Modrinth didn't answer, try again";
            AppendLog(ex.ToString());
        }
        finally
        {
            IsSearching = false;
        }
    }

    private void ApplyResults(ModrinthSearchResponse page, bool append)
    {
        if (!append)
        {
            SearchResults.Clear();
            SelectedHit = null;
        }

        var seen = SearchResults.Select(hit => hit.ProjectId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var hit in page.Hits.Where(hit => seen.Add(hit.ProjectId)))
            SearchResults.Add(hit);

        HasResults = SearchResults.Count > 0;
        HasMore = page.Hits.Count > 0 && _fetched < page.TotalHits;
    }

    [RelayCommand]
    private async Task InstallSelected()
    {
        if (SelectedHit is null || SelectedInstance is null || IsBusy)
            return;

        var hit = SelectedHit;
        var instance = SelectedInstance;
        var type = SelectedType;
        var loader = type == ContentType.Mod ? LoaderSlug(instance.Loader) : null;

        if (type == ContentType.Mod && loader is null)
        {
            Status = "This instance is Vanilla; mods need Fabric, Forge, Quilt, or NeoForge";
            return;
        }

        await RunBusyAsync(async ct =>
        {
            Status = $"Finding {hit.Title}...";

            var versions = await _modrinth.GetVersionsAsync(hit.ProjectId, loader, instance.Version, ct);
            var latest = versions
                .OrderByDescending(version => version.VersionType == "release")
                .ThenByDescending(version => version.DatePublished)
                .FirstOrDefault();

            if (latest is null)
            {
                Status = $"No {instance.Version} build of {hit.Title}; try another version";
                return;
            }

            var plan = await _modrinth.ResolveAsync(latest, loader, instance.Version, ct);
            var dir = _paths.InstanceContent(instance.Id, type);

            try
            {
                await DownloadPlanAsync(plan, dir, hit.Title, ct);
                RefreshContent();
            }
            catch (OperationCanceledException)
            {
                RefreshContent();
                throw;
            }

            Status = plan.Count == 1
                ? $"Installed {latest.Name}"
                : $"Installed {latest.Name} + {plan.Count - 1} {(plan.Count == 2 ? "dependency" : "dependencies")}";
        }, _ => $"Could not install {hit.Title}, try again");
    }

    private static string? LoaderSlug(string loader) => loader switch
    {
        "Fabric" => "fabric",
        "Quilt" => "quilt",
        "Forge" => "forge",
        "NeoForge" => "neoforge",
        _ => null,
    };

    private IProgress<FileProgress> JobProgress(
        string title,
        int index,
        int total,
        long startBytes,
        long totalBytes) =>
        new Progress<FileProgress>(file =>
        {
            var bytes = totalBytes > 0
                ? Math.Min(startBytes + file.BytesDone, totalBytes)
                : startBytes + file.BytesDone;

            ProgressPercent = totalBytes > 0
                ? Math.Clamp(bytes * 100.0 / totalBytes, 0, 100)
                : Math.Clamp((index + file.Percent / 100) * 100 / total, 0, 100);

            Status = totalBytes > 0
                ? $"{title} · {index + 1} of {total} · {bytes / 1_000_000.0:0.0} / {totalBytes / 1_000_000.0:0.0} MB"
                : $"{title} · {index + 1} of {total}";
        });

    private async Task RunBusyAsync(Func<CancellationToken, Task> work, Func<Exception, string> onError)
    {
        if (IsBusy)
            return;

        IsBusy = true;
        ProgressPercent = 0;
        _cts = new CancellationTokenSource();

        try
        {
            await work(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            Status = "Cancelled";
        }
        catch (Exception ex)
        {
            Status = onError(ex);
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            ProgressPercent = 0;
            _cts.Dispose();
            _cts = null;
        }
    }

    private async Task<List<string>> DownloadPlanAsync(
        IReadOnlyList<ModrinthVersion> plan,
        string dir,
        string title,
        CancellationToken ct,
        Func<ModrinthVersion, string, string>? onDownloaded = null)
    {
        var totalBytes = plan.Sum(version => version.PrimaryFile?.Size ?? 0);
        var startBytes = 0L;
        var downloaded = new List<string>(plan.Count);

        for (var i = 0; i < plan.Count; i++)
        {
            var version = plan[i];
            var progress = JobProgress(title, i, plan.Count, startBytes, totalBytes);
            var path = await _modrinth.DownloadAsync(version, dir, progress, ct);

            startBytes += version.PrimaryFile?.Size ?? 0;
            if (totalBytes > 0)
                startBytes = Math.Min(startBytes, totalBytes);

            if (onDownloaded is not null)
                path = onDownloaded(version, path);

            downloaded.Add(path);
        }

        ct.ThrowIfCancellationRequested();
        return downloaded;
    }

    [RelayCommand]
    private void ToggleFile(ContentRow? row)
    {
        if (row is null)
            return;

        var index = ContentFiles.IndexOf(row);
        if (index < 0)
            return;

        var updated = _content.SetEnabled(row.File, !row.File.IsEnabled);
        var replacement = new ContentRow(updated)
        {
            Identity = row.Identity,
            Update = row.Update,
        };

        ContentFiles[index] = replacement;
        SelectedFile = replacement;
    }

    [RelayCommand]
    private void DeleteSelectedFile()
    {
        if (SelectedFile is null)
            return;

        if (!ConfirmFileDelete)
        {
            ConfirmFileDelete = true;
            return;
        }

        _content.Delete(SelectedFile.File);
        RefreshContent();
    }

    [RelayCommand]
    private async Task UpdateSelected()
    {
        if (SelectedFile?.Update is not { } update || SelectedInstance is null || IsBusy)
            return;

        var instance = SelectedInstance;
        var type = SelectedType;
        var old = SelectedFile.File;
        var loader = type == ContentType.Mod ? LoaderSlug(instance.Loader) : null;

        await RunBusyAsync(async ct =>
        {
            Status = $"Updating {old.Name}...";

            var plan = await _modrinth.ResolveAsync(update, loader, instance.Version, ct);
            var dir = _paths.InstanceContent(instance.Id, type);

            List<string> downloaded;
            try
            {
                downloaded = await DownloadPlanAsync(plan, dir, update.Name, ct, (version, path) =>
                {
                    if (!old.IsEnabled && version.Id == update.Id)
                    {
                        var disabled = path + ".disabled";
                        File.Move(path, disabled, overwrite: true);
                        return disabled;
                    }

                    return path;
                });
            }
            catch (OperationCanceledException)
            {
                RefreshContent();
                throw;
            }

            if (!downloaded.Contains(old.FilePath, StringComparer.OrdinalIgnoreCase) && File.Exists(old.FilePath))
                File.Delete(old.FilePath);

            RefreshContent();
            Status = $"Updated {update.Name}";
        }, _ => $"Could not update {old.Name}, try again");
    }

    [RelayCommand]
    private async Task UpdateModpack()
    {
        if (SelectedInstance is not { } instance || !HasModpack || IsBusy || IsRunning)
            return;

        await RunBusyAsync(async ct =>
        {
            var manifest = _updater.LoadManifest(instance);
            if (manifest is null)
            {
                Status = "Could not read the modpack info";
                return;
            }

            Status = $"Checking {instance.Name} for updates...";

            var progress = new Progress<FileProgress>(file =>
            {
                ProgressPercent = file.Percent;
                Status = $"Downloading modpack update · {file.BytesDone / 1_000_000.0:0.0} / {file.BytesTotal / 1_000_000.0:0.0} MB";
            });

            var result = await _updater.UpdateAsync(instance, manifest, _modrinth, progress, ct);
            Status = result.Message;

            if (result.Updated)
                RefreshContent();
        }, _ => $"Could not update {instance.Name}");
    }

    [RelayCommand]
    private void OpenContentFolder()
    {
        if (SelectedInstance is not null)
            OpenDirectory(_paths.InstanceContent(SelectedInstance.Id, SelectedType));
    }

    [RelayCommand]
    private void FinishSetup()
    {
        if (!IsNameValid)
            return;
        
        Username = NameInput.Trim();

        if (!Accounts.Contains(Username, StringComparer.OrdinalIgnoreCase))
            Accounts.Add(Username);

        SelectedAccount = Accounts.FirstOrDefault(a => string.Equals(a, Username, StringComparison.OrdinalIgnoreCase));
        _settings.Username = Username;
        _settings.Accounts = Accounts.ToList();
        _settingsStore.Save(_settings);
        IsSettingUp = false;
    }

    [RelayCommand]
    private void AddAccount()
    {
        var name = NewAccountName.Trim();

        if (!Regex.IsMatch(name, "^[A-Za-z0-9_]{3,16}$"))
            return;

        var existing = Accounts.FirstOrDefault(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            SelectedAccount = existing;
            NewAccountName = "";
            Status = $"{existing} already exists";
            return;
        }

        Accounts.Add(name);
        SelectedAccount = name;
        _settings.Username = Username;
        _settings.Accounts = Accounts.ToList();
        _settingsStore.Save(_settings);
        NewAccountName = "";
        Status = $"Added {name}";
    }

    [RelayCommand]
    private void RemoveAccount()
    {
        if (SelectedAccount is not { } account)
            return;

        var index = Accounts.IndexOf(account);
        if (index < 0)
            return;

        Accounts.RemoveAt(index);
        _settings.Accounts = Accounts.ToList();

        if (Accounts.Count == 0)
        {
            Username = "";
            SelectedAccount = null;
            _settings.Username = null;
            _settingsStore.Save(_settings);
            NameInput = "";
            IsAccountsOpen = false;
            IsSettingUp = true;
            Status = "Add an offline account to play";
            return;
        }

        SelectedAccount = null;
        SelectedAccount = Accounts[Math.Min(index, Accounts.Count - 1)];
        _settingsStore.Save(_settings);
        Status = $"Removed {account}";

    }
    [RelayCommand]
    private void CancelSetup()
    {
        NameInput = Username;
        IsSettingUp = false;
    }

    public MainViewModel() : this(new LauncherPaths()) { }

    public MainViewModel(LauncherPaths paths)
    {
        _paths = paths;
        _logFile = OpenLogFile();
        _logFile?.WriteLine($"{DateTime.Now:u} {Environment.OSVersion}");
        _settingsStore = new SettingsStore(paths);
        _settings = _settingsStore.Load();

        foreach (var account in _settings.Accounts ?? new List<string>())
        {
            if(!string.IsNullOrWhiteSpace(account) && !Accounts.Contains(account, StringComparer.OrdinalIgnoreCase))
                Accounts.Add(account);

        }

        Username = string.IsNullOrWhiteSpace(_settings.Username) ? Accounts.FirstOrDefault() ?? "" : _settings.Username;

        if (HasAccount && !Accounts.Contains(Username, StringComparer.OrdinalIgnoreCase))
            Accounts.Add(Username);

        SelectedAccount = Accounts.FirstOrDefault(a => string.Equals(a, Username, StringComparison.OrdinalIgnoreCase));
        DefaultJvmArgs = _settings.DefaultJvmArgs ?? "";
        DefaultGameArgs = _settings.DefaultGameArgs ?? "";
        DefaultEnvVars = _settings.DefaultEnvVars ?? "";
        DefaultInstanceVersion = string.IsNullOrWhiteSpace(_settings.DefaultInstanceVersion)
            ? "1.21.4"
            : _settings.DefaultInstanceVersion;
        DefaultInstanceLoader = LoaderOptions.Contains(_settings.DefaultInstanceLoader, StringComparer.OrdinalIgnoreCase)
            ? _settings.DefaultInstanceLoader!
            : "Vanilla";
        DefaultInstanceRamInput = _settings.DefaultInstanceRamMb is int defaultRamMb
            && RamOptions.Contains(defaultRamMb.ToString())
                ? defaultRamMb.ToString()
                : "4096";
        InstanceSort = InstanceSortOptions.Contains(_settings.InstanceSort, StringComparer.OrdinalIgnoreCase)
            ? _settings.InstanceSort!
            : "Name";
        IncludePrereleaseVersions = _settings.IncludePrereleaseVersions;
        NameInput = Username;
        IsSettingUp = !HasAccount;


        _store = new InstanceStore(paths);
        _content = new ContentStore(paths);
        _identityStore = new ModrinthCacheStore(paths);
        _identities = _identityStore.Load();
        _modrinth = new ModrinthClient();
        _worlds = new WorldStore(paths);
        _servers = new ServerStore(paths);
        SelectedSort = SortOptions[0];
        PackVersionFilters.Add("Any version");
        _launcher = new GameLauncher(paths);
        ScanJavaRuntimes();

        _packs = new ModpackImporter(paths, _store);
        _exporter = new ModpackExporter(paths);
        _updater = new ModpackUpdater(paths, _store);
        _uploader = new LogUploader();
        _packs.Log += line => OnUi(() => AppendLog(line));
        _packs.Progress += (done, total) => OnUi(() =>
        {
            ProgressPercent = total > 0 ? done * 100.0 / total : 0;
            Status = $"importing pack: {done}/{total}";
        });
        _updater.Log += line => OnUi(() => AppendLog(line));
        _updater.Progress += (done, total) => OnUi(() =>
        {
            ProgressPercent = total > 0 ? done * 100.0 / total : 0;
            Status = $"updating modpack: {done}/{total}";
        });

        foreach (var instance in _store.LoadAll())
        {
            Instances.Add(instance);
        }

        RefreshRail();
        SelectedInstance = Instances.FirstOrDefault(instance => instance.Id == _settings.SelectedInstanceId)
            ?? RailInstances.FirstOrDefault()
            ?? Instances.FirstOrDefault();

        _launcher.LogReceived += line =>
            Dispatcher.UIThread.Post(() => AppendLog(line));

        _launcher.ProgressChanged += progress =>
            Dispatcher.UIThread.Post(() =>
            {
                ProgressPercent = progress.Percent;

                if (progress.BytesTotal > 0)
                {
                    var done = progress.BytesDone / 1_000_000.0;
                    var total = progress.BytesTotal / 1_000_000.0;
                    Status = $"Downloading: {done:0.0} MB / {total:0.0} MB";
                }
                else
                {
                    Status = "Checking files...";
                }
            });
        
    }

    public void OnOpened()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_opened)
                return;

            _opened = true;

            _ = LoadVersionsAsync();
            if (UpdatesEnabled)
                _ = CheckUpdatesAsync();
            if (!IsBrowse)
                _ = LoadContentMetadataAsync();
        }, DispatcherPriority.Background);
    }
    
    private static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.Post(action);
    }

    private async Task CheckUpdatesAsync()
    {
        try
        {
            var version = await Updates.CheckAsync();
            if (version is not null)
                Dispatcher.UIThread.Post(() => Status = $"update {version} is ready, restart to apply");
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => AppendLog("update check failed: " + ex.Message));
        }
    }

    private async Task LoadVersionsAsync()
    {
        var cached = _launcher.GetCachedReleaseVersions();

        if (cached.Count > 0)
            ApplyVersions(cached.Select(version => (version, "release")).ToList());

        if (!NetworkInterface.GetIsNetworkAvailable())
        {
            Status = cached.Count > 0 ? "offline - using cached versions" : "offline - connect once to load versions";
            return;
        }

        try
        {
            var versions = await _launcher.GetVersionsAsync();
            await Dispatcher.UIThread.InvokeAsync(() => ApplyVersions(versions));
        }
        catch (Exception ex)
        {
            if (cached.Count > 0)
            {
                Status = "offline - using cached versions";
                return;
            }

            Status = "offline - connect once to load versions";
            AppendLog("could not load the version list: " + ex.Message);
        }
    }

    private void ApplyVersions(IReadOnlyList<(string Name, string Type)> versions)
    {
        _versionCatalog = versions
            .Where(version => !string.IsNullOrWhiteSpace(version.Name))
            .DistinctBy(version => version.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var releases = _versionCatalog
            .Where(version => string.Equals(version.Type, "release", StringComparison.OrdinalIgnoreCase))
            .Select(version => version.Name)
            .ToList();

        PackVersionFilters.Clear();
        PackVersionFilters.Add("Any version");
        foreach (var version in releases)
            PackVersionFilters.Add(version);

        RefreshVersionChoices();
    }

    private void RefreshVersionChoices()
    {
        var choices = _versionCatalog
            .Where(version => IncludePrereleaseVersions || string.Equals(version.Type, "release", StringComparison.OrdinalIgnoreCase))
            .Select(version => version.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var selectedVersion in new[] { DefaultInstanceVersion, SelectedInstance?.Version })
        {
            if (!string.IsNullOrWhiteSpace(selectedVersion)
                && !choices.Contains(selectedVersion, StringComparer.OrdinalIgnoreCase))
            {
                choices.Insert(0, selectedVersion);
            }
        }

        for (var i = Versions.Count - 1; i >= 0; i--)
        {
            if (!choices.Contains(Versions[i], StringComparer.OrdinalIgnoreCase))
                Versions.RemoveAt(i);
        }

        for (var i = 0; i < choices.Count; i++)
        {
            if (i < Versions.Count && string.Equals(Versions[i], choices[i], StringComparison.OrdinalIgnoreCase))
                continue;

            var existing = -1;
            for (var j = 0; j < Versions.Count; j++)
            {
                if (string.Equals(Versions[j], choices[i], StringComparison.OrdinalIgnoreCase))
                {
                    existing = j;
                    break;
                }
            }
            if (existing >= 0)
                Versions.Move(existing, i);
            else
                Versions.Insert(i, choices[i]);
        }
    }

    private void ScanJavaRuntimes()
    {
        var runtime = Path.Combine(_paths.Shared, "runtime");
        if (!Directory.Exists(runtime))
            return;

        _ = Task.Run(() =>
        {
            try
            {
                var executable = OperatingSystem.IsWindows() ? "java.exe" : "java";
                var paths = Directory.EnumerateFiles(runtime, executable, SearchOption.AllDirectories)
                    .Where(path => string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "bin", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                Dispatcher.UIThread.Post(() =>
                {
                    JavaPaths.Clear();
                    foreach (var path in paths)
                        JavaPaths.Add(path);
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Dispatcher.UIThread.Post(() => AppendLog("could not scan java runtimes: " + ex.Message));
            }
        });
    }

    partial void OnRamInputChanged(string value)
    {
        if (SelectedInstance is null)
            return;

        if (int.TryParse(value, out var ram) && ram is >= 512 and <= 32768)
            SelectedInstance.RamMb = ram;
    }

    public void RestoreRamInput()
    {
        if (SelectedInstance is null)
            return;

        if (!int.TryParse(RamInput, out var ram) || ram < 512 || ram > 32768)
            RamInput = SelectedInstance.RamMb.ToString();
    }

    partial void OnSelectedInstanceChanged(Instance? value)
    {
        TrackSelectedInstanceSettings();
        OnPropertyChanged(nameof(HasRestorePoint));
        OnPropertyChanged(nameof(RestorePointSummary));

        if (_attached is not null)
            _attached.PropertyChanged -= OnInstanceEdited;
        
        _attached = value;

        if (_attached is not null)
            _attached.PropertyChanged += OnInstanceEdited;

        if (value is not null)
        {
            _settings.SelectedInstanceId = value.Id;
            _settingsStore.Save(_settings);
        }

        RefreshVersionChoices();

        RamInput = value?.RamMb.ToString() ?? "";
        
        ConfirmDelete = false;
        IsEditOpen = false;
        CancelAddServer();
        ConfirmServerDelete = false;
        HasModpack = value is not null && _updater.HasManifest(value);

        if (value is null)
            IsBrowse = false;

        if (IsModpacksTab)
            return;

        if (IsWorldsTab)
            RefreshWorlds();
        else if (IsServersTab)
            RefreshServers();
        else if (IsBrowse)
            _ = Search();
        else
            RefreshContent();
    }
    
    partial void OnSelectedFileChanged(ContentRow? value) => ConfirmFileDelete = false;
    partial void OnSelectedWorldChanged(WorldInfo? value) => ConfirmWorldDelete = false;
    partial void OnSelectedServerChanged(ServerInfo? value) => ConfirmServerDelete = false;

    partial void OnSelectedPackChanged(ModrinthSearchHit? value)
    {
        PackVersions.Clear();
        SelectedPackVersionOption = null;

        if (value is not null)
        {
            _ = LoadPackVersionsAsync(value);
        }
    }

    partial void OnSelectedPackLoaderChanged(string value)
    {
        if (IsModpacksPanelVisible && !_loadingPackCategories)
            _ = SearchPacks();
    }

    partial void OnSelectedPackVersionFilterChanged(string value)
    {
        if (IsModpacksPanelVisible && !_loadingPackCategories)
            _ = SearchPacks();
    }

    partial void OnSelectedPackCategoryChanged(CategoryOption? value)
    {
        if (IsModpacksPanelVisible && !_loadingPackCategories)
            _ = SearchPacks();
    }

    partial void OnSelectedTypeChanged(ContentType value)
    {
        if (IsModpacksTab)
            return;
            
        if (IsBrowse)
        {
            _ = LoadCategoriesAsync(value);
            _ = Search();
        }
        else
        {
            RefreshContent();
        }
    }

    private async Task LoadCategoriesAsync(ContentType type)
    {
        if (!_categoryCache.TryGetValue(type, out var options))
        {
            try
            {
                var categories = await _modrinth.GetCategoriesAsync();

                options = categories
                    .Where(category => category.ProjectType == type.ProjectType() && category.Header == "categories")
                    .Select(category => new CategoryOption(CategoryLabel(category.Name), category.Name))
                    .OrderBy(option => option.Label, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                _categoryCache[type] = options;
            }
            catch (Exception ex)
            {
                AppendLog("could not load categories: " + ex.Message);
                options = [];
            }
        }

        if (SelectedType != type)
            return;
        
        var previous = SelectedCategory?.Slug;

        CategoryOptions.Clear();
        CategoryOptions.Add(new CategoryOption("Any category", null));

        foreach (var option in options)
            CategoryOptions.Add(option);

        SelectedCategory = CategoryOptions.FirstOrDefault(option => option.Slug == previous) ?? CategoryOptions[0];
    }

    private static string CategoryLabel(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return slug;
        
        var words = slug.Replace('-', ' ');
        return char.ToUpperInvariant(words[0]) + words[1..];
    }

    partial void OnSelectedCategoryChanged(CategoryOption? value)
    {
        if (IsBrowse)
            _ = Search();
    }

    partial void OnSelectedSortChanged(SortOption? value)
    {
        if (IsBrowse)
            _ = Search();
    }

    partial void OnInstanceSearchChanged(string value) => RefreshRail();

    partial void OnInstanceSortChanged(string value)
    {
        _settings.InstanceSort = value;
        _settingsStore.Save(_settings);
        RefreshRail();
    }

    private void RefreshRail()
    {
        _refreshingRail = true;

        try
        {
            var query = InstanceSearch.Trim();

            IEnumerable<Instance> items = string.IsNullOrEmpty(query) ? Instances : Instances.Where(i => i.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase));

            items = InstanceSort == "Last played" ? items.OrderByDescending(i => i.LastPlayed.HasValue).ThenByDescending(i => i.LastPlayed).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase) : items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase);

            RailInstances.Clear();

            foreach (var item in items)
                RailInstances.Add(item);
        }
        finally
        {
            _refreshingRail = false;
        }

        OnPropertyChanged(nameof(SelectedRailItem));
    }



    private void OnInstanceEdited(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not Instance instance)
            return;

        if (e.PropertyName == nameof(Instance.Version) && string.IsNullOrWhiteSpace(instance.Version))
        {
            instance.Version = _trackedInstanceId == instance.Id && !string.IsNullOrWhiteSpace(_trackedVersion) ? _trackedVersion : "1.21.4";
            return;
        }
        var isVersionOrLoaderChange = e.PropertyName is nameof(Instance.Version) or nameof(Instance.Loader);
        if (isVersionOrLoaderChange
            && !_restorePointCapturedForEdit
            && _trackedInstanceId == instance.Id
            && _trackedVersion is not null
            && _trackedLoader is not null)
        {
            _store.SaveRestorePoint(instance.Id, _trackedVersion, _trackedLoader, _trackedLoaderVersion);
            _restorePointCapturedForEdit = true;
            OnPropertyChanged(nameof(HasRestorePoint));
            OnPropertyChanged(nameof(RestorePointSummary));
        }

        if (isVersionOrLoaderChange)
        {
            if (instance.LoaderVersion is not null)
                instance.LoaderVersion = null;

            OnPropertyChanged(nameof(SearchPlaceholder));
        }

        _store.Save(instance);

        if (isVersionOrLoaderChange)
            TrackSelectedInstanceSettings();

        if (e.PropertyName is nameof(Instance.Name) or nameof(Instance.LastPlayed))
            RefreshRail();
    }

    private void TrackSelectedInstanceSettings()
    {
        _trackedInstanceId = SelectedInstance?.Id;
        _trackedVersion = SelectedInstance?.Version;
        _trackedLoader = SelectedInstance?.Loader;
        _trackedLoaderVersion = SelectedInstance?.LoaderVersion;
        _restorePointCapturedForEdit = false;
    }

    [RelayCommand]
    private void RestorePreviousVersionAndLoader()
    {
        if (SelectedInstance is not { } instance || IsBusy || IsRunning)
            return;

        var restorePoint = _store.GetRestorePoint(instance.Id);
        if (restorePoint is null)
            return;

        _store.SaveRestorePoint(instance.Id, instance.Version, instance.Loader, instance.LoaderVersion);
        _restorePointCapturedForEdit = true;

        instance.Loader = restorePoint.Loader;
        instance.Version = restorePoint.Version;
        instance.LoaderVersion = restorePoint.LoaderVersion;
        TrackSelectedInstanceSettings();
        _restorePointCapturedForEdit = true;
        OnPropertyChanged(nameof(HasRestorePoint));
        OnPropertyChanged(nameof(RestorePointSummary));
        Status = $"Restored {instance.Version} / {instance.Loader}";
    }

    private StreamWriter? OpenLogFile()
    {
        try
        {
            var path = Path.Combine(_paths.Logs, "launcher.log");
            var info = new FileInfo(path);

            if (info.Exists && info.Length > 2_000_000)
                info.MoveTo(Path.Combine(_paths.Logs, "launcher.old.log"), overwrite: true);
            
            return new StreamWriter(path, append: true) { AutoFlush = true };
        }
        catch
        {
            return null;
        }
    }

    [RelayCommand]
    private Task Play() => LaunchInstanceAsync();

    [RelayCommand]
    private Task JoinServer()
    {
        if (SelectedServer is not { } server || IsBusy || IsRunning)
            return Task.CompletedTask;

        return LaunchInstanceAsync($"--server {server.Host} --port {server.Port}");
    }

    private async Task LaunchInstanceAsync(string? gameArgs = null)
    {
        if (SelectedInstance is not { } instance || IsBusy || IsRunning)
            return;
        
        if (!Regex.IsMatch(Username, "^[A-Za-z0-9_]{3,16}$"))
        {
            Status = "Name must be 3-16 characters long and contain only letters, numbers, and underscores.";
            return;
        }

        if (GameLauncher.GetPreflightIssue(instance) is { } profileIssue)
        {
            OpenInstanceSettings(profileIssue);
            return;
        }

        var rawJavaPath = instance.JavaPath?.Trim();
        var javaPath = GameLauncher.ResolveJava(rawJavaPath);

        if (!string.IsNullOrEmpty(rawJavaPath) && javaPath is null)
        {
            OpenInstanceSettings("The selected Java runtime is missing. Choose a valid runtime or clear the field to use the bundled runtime.");
            return;
        }

        if (javaPath is not null && GameLauncher.RequiredJavaMajor(instance.Version) is { } requiredJava)
        {
            int? javaMajor;
            try
            {
                javaMajor = await GameLauncher.ReadJavaMajorAsync(javaPath);
            }
            catch
            {
                javaMajor = null;
            }

            if (javaMajor is null)
            {
                OpenInstanceSettings("Could not read the selected Java runtime. Choose a valid Java executable or clear the field to use the bundled runtime.");
                return;
            }

            if (javaMajor < requiredJava)
            {
                OpenInstanceSettings($"Java {javaMajor} is too old for Minecraft {instance.Version}. Choose Java {requiredJava} or newer, or clear the field to use the bundled runtime.");
                return;
            }
        }

        using var instanceLock = InstanceLock.TryAcquire(_paths.InstanceLockFile(instance.Id));

        if (instanceLock is null)
        {
            Status = $"{instance.Name} is already running. Stop it first.";
            return;
        }

        IsLogsTab = true;
        IsEditOpen = false;
        IsSettingsOpen = false;
        IsAccountsOpen = false;
        IsBusy = true;
        ProgressPercent = 0;
        _log.Clear();
        LogText = string.Empty;
        HasCrash = false;
        _cts = new CancellationTokenSource();

        LaunchSession? session = null;

        try
        {
            Status = instance.Loader == "Vanilla"
                ? "Checking files..."
                : $"Preparing {instance.Loader}...";
            
            instance.LastPlayed = DateTime.UtcNow;

            var gameDir = _paths.InstanceGame(instance.Id);
            var version = await _launcher.PrepareAsync(instance, _cts.Token);

            var jvmArgs = string.IsNullOrWhiteSpace(instance.JvmArgs)
                ? _settings.DefaultJvmArgs
                : instance.JvmArgs;
            var instanceGameArgs = string.IsNullOrWhiteSpace(instance.GameArgs)
                ? _settings.DefaultGameArgs
                : instance.GameArgs;
            var envVars = string.IsNullOrWhiteSpace(instance.EnvVars)
                ? _settings.DefaultEnvVars
                : instance.EnvVars;

            var args = string.Join(" ", new[] { instanceGameArgs, gameArgs }
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(a => a!.Trim()));

            var extra = string.IsNullOrWhiteSpace(args) ? "" : $" · {args}";
            AppendLog($"launch: {version} · {instance.RamMb} MB" +
                (string.IsNullOrWhiteSpace(jvmArgs) ? "" : $" · JVM {jvmArgs}") + extra);

            session = await _launcher.LaunchAsync(
                version,
                Username.Trim(),
                gameDir,
                instance.RamMb,
                javaPath,
                jvmArgs,
                string.IsNullOrWhiteSpace(args) ? null : args,
                envVars,
                _cts.Token
            );

            instanceLock.Track(session.ProcessId);

            session.Log += line => Dispatcher.UIThread.Post(() =>
            {
                AppendLog(line);
                if (IsCrashLine(line))
                    HasCrash = true;
            });

            if (_cts.IsCancellationRequested)
            {
                session.Cancel();
                session.Dispose();
                session = null;
                Status = "Cancelled";
                return;
            }
        }
        catch (OperationCanceledException)
        {
            session?.Dispose();
            Status = "Cancelled";
            return;
        }
        catch (InvalidOperationException ex)
        {
            session?.Dispose();
            AppendLog(ex.Message);
            HasCrash = false;
            OpenInstanceSettings(ex.Message);
            return;
        }
        catch (Exception ex)
        {
            session?.Dispose();
            Status = "Could not start the game";
            AppendLog(ex.ToString());
            HasCrash = true;

            return;
        }
        finally
        {
            IsBusy = false;
            ProgressPercent = 0;
            _cts.Dispose();
            _cts = null;
        }

        _session = session;
        _runningInstanceId = instance.Id;
        IsRunning = true;
        Status = $"Running {instance.Name}";

        try
        {
            var exitCode = await session.WaitForExitAsync();
            Status = exitCode == 0
                ? "Game exited successfully."
                : $"Game exited with code {exitCode}";

            if (exitCode != 0)
                HasCrash = true;
        }
        finally
        {
            IsRunning = false;
            _runningInstanceId = null;
            _session?.Dispose();
            _session = null;

            if (SelectedInstance?.Id == instance.Id)
                RefreshWorlds();
        }
    }

    private void OpenInstanceSettings(string message)
    {
        Status = message;
        IsLogsTab = false;
        IsSettingsOpen = false;
        IsAccountsOpen = false;
        IsEditOpen = true;
    }

    [RelayCommand]
    private void Cancel()
    {
        if (!IsBusy)
            return;

        Status = "Cancelling...";
        _cts?.Cancel();
    }

    [RelayCommand]
    private void StopGame()
    {
        if (!IsRunning)
            return;

        Status = "Stopping game...";
        _session?.Cancel();
    }

    [RelayCommand]
    private void ViewCrash()
    {
        IsLogsTab = true;
        IsEditOpen = false;
        IsSettingsOpen = false;
        IsAccountsOpen = false;
    }

    [RelayCommand]
    private void New()
    {
        var defaultRam = int.TryParse(DefaultInstanceRamInput, out var ramMb) && RamOptions.Contains(DefaultInstanceRamInput)
            ? ramMb
            : 4096;

        var instance = new Instance
        {
            Loader = DefaultInstanceLoader,
            Name = NextName(),
            Version = DefaultInstanceVersion,
            RamMb = defaultRam,
            JvmArgs = SelectedInstance?.JvmArgs,
        };

        _store.Save(instance);
        Instances.Add(instance);
        RefreshRail();
        SelectedInstance = instance;
        IsLogsTab = false;
        IsSettingsOpen = false;
        IsAccountsOpen = false;
        IsEditOpen = true;
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (SelectedInstance is null) return;

        var source = SelectedInstance;
        var copy = _store.Clone(source, includeFiles: false);

        Instances.Add(copy);
        RefreshRail();
        SelectedInstance = copy;
        Status = $"duplicated {source.Name}";
    }

    [RelayCommand]
    private async Task CloneWithFiles()
    {
        if (SelectedInstance is null || IsBusy)
            return;

        var source = SelectedInstance;
        await RunBusyAsync(async ct =>
        {
            Status = $"Cloning {source.Name}...";

            var progress = new Progress<FileProgress>(file =>
            {
                ProgressPercent = file.Percent;
                Status = $"Cloning {source.Name} · {file.BytesDone / 1_000_000.0:0.0} / {file.BytesTotal / 1_000_000.0:0.0} MB";
            });

            var copy = await Task.Run(() => _store.Clone(source, includeFiles: true, progress, ct), ct);

            Instances.Add(copy);
            RefreshRail();
            SelectedInstance = copy;
            Status = $"Cloned {source.Name} with its files";
        }, _ => "Could not clone that instance, try again");
    }

    [RelayCommand]
    private void Delete()
    {
        if (SelectedInstance is null) return;

        if (IsRunning && _runningInstanceId == SelectedInstance.Id)
        {
            Status = "Stop the running game before deleting this instance.";
            ConfirmDelete = false;
            return;
        }

        if (!ConfirmDelete)
        {
            ConfirmDelete = true;
            return;
        }

        var instance = SelectedInstance;

        try
        {
            _store.Delete(instance);
        }
        catch (Exception ex)
        {
            Status = "could not delete: " + ex.Message;
            return;
        }
        Instances.Remove(instance);
        RefreshRail();
        SelectedInstance = RailInstances.FirstOrDefault() ?? Instances.FirstOrDefault();
        ConfirmDelete = false;
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (IsSettingsOpen || IsAccountsOpen)
            return;

        if (IsEditOpen)
        {
            Delete();
            return;
        }

        if (IsInstalledTab && SelectedFile is not null)
        {
            DeleteSelectedFile();
            return;
        }

        if (IsWorldsPanelVisible && SelectedWorld is not null)
        {
            DeleteSelectedWorld();
            return;
        }

        if (IsServersPanelVisible && SelectedServer is not null)
            DeleteSelectedServer();
    }

    private string NextName()
    {
        var number = 1;
        while (Instances.Any(i => i.Name == $"New instance {number}"))
            number++;
        
        return $"New instance {number}";
    }

    [RelayCommand]
    private void OpenFolder() =>
        OpenDirectory(SelectedInstance is null ? _paths.Root : _paths.InstanceGame(SelectedInstance.Id));

    [RelayCommand]
    private void OpenLogsFolder() => OpenDirectory(_paths.Logs);

    private static void OpenDirectory(string dir)
    {
        Directory.CreateDirectory(dir);

        Process.Start(new ProcessStartInfo{
            FileName = dir,
            UseShellExecute = true,
        });
    }

    private void AppendLog(string line)
    {
        _logFile?.WriteLine($"{DateTime.Now:HH:mm:ss} {line}");
        _log.AppendLine(line);

        if (_log.Length > 60_000)
        {
            _log.Remove(0, _log.Length - 40_000);
        }

        LogText = _log.ToString();
    }
    private static bool IsCrashLine(string line) =>
    line.Contains("Exception in thread", StringComparison.Ordinal) ||
    line.Contains("Unhandled exception", StringComparison.OrdinalIgnoreCase) ||
    line.Contains("Minecraft Crash Report", StringComparison.OrdinalIgnoreCase) ||
    line.Contains("FATAL ERROR", StringComparison.OrdinalIgnoreCase);

    public async Task<string?> UploadLogAsync()
    {
        if (IsBusy)
            return null;

        if (string.IsNullOrWhiteSpace(LogText))
        {
            Status = "Nothing to upload yet.";
            return null;
        }

        var content = LogText;
        string? url = null;

        Status = "Uploading log...";

        await RunBusyAsync(async ct =>
        {
            url = await _uploader.UploadAsync(content, ct);
            AppendLog($"log uploaded: {url}");
            Status = "Log uploaded";
        }, ex => ex switch
        {
            InvalidOperationException => ex.Message,
            HttpRequestException => "Could not reach mclo.gs, check your connection",
            _ => "Could not upload the log, try again"
        });

        return url;
    }


    public void SetIcon(string? sourcePath)
    {
        if (SelectedInstance is null || string.IsNullOrWhiteSpace(sourcePath))
            return;
        
        if (!File.Exists(sourcePath))
            return;
        
        var dir = _paths.InstanceDir(SelectedInstance.Id);
        Directory.CreateDirectory(dir);

        var dest = Path.Combine(dir, "icon" + Path.GetExtension(sourcePath).ToLowerInvariant());
        File.Copy(sourcePath, dest, overwrite: true);

        SelectedInstance.IconPath = null;
        SelectedInstance.IconPath = dest;
    }

    public void ImportFiles(IEnumerable<string?> paths)
    {
        var list = paths.Where(path => !string.IsNullOrWhiteSpace(path)).ToList();

        if (SelectedInstance is null || IsBusy || list.Count == 0)
            return;

        var count = 0;

        foreach (var path in list)
        {
            if (path is null || !File.Exists(path) || !SelectedType.Accepts(path))
                continue;

            _content.Import(SelectedInstance.Id, SelectedType, path);
            count++;
        }

        if (count == 0)
        {
            Status = SelectedType == ContentType.Mod
                ? "that isn't a .jar, mods must be .jar files"
                : "that isn't a .zip, packs and shaders must be .zip files";
            return;
        }

        Status = $"added {count} file{(count == 1 ? "" : "s")}";
        RefreshContent();
    }

    public async Task ExportPack(string path)
    {
        if (SelectedInstance is not { } instance || IsBusy || IsRunning)
            return;

        var dest = path.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase) ? path : path + ".mrpack";

        Status = $"Exporting {instance.Name}...";

        await RunBusyAsync(async ct =>
        {
            var count = await _exporter.ExportAsync(instance, dest, _modrinth, ct);
            Status = $"Exported {Path.GetFileName(dest)}";
            AppendLog($"exported {instance.Name} ({count} files) to {dest}");
        }, _ => $"Could not export {instance.Name}");
    }

    public async Task ImportInstanceOrPack(string? path)
    {
        if (path is null || IsBusy)
            return;

        Status = "Reading instance or pack...";
        _log.Clear();
        LogText = string.Empty;
        HasCrash = false;
        IsSettingsOpen = false;
        IsAccountsOpen = false;
        IsLogsTab = true;

        await RunBusyAsync(async ct =>
        {
            var instance = await _packs.ImportAsync(path, ct);
            Instances.Add(instance);
            RefreshRail();
            SelectedInstance = instance;
            Status = $"Imported {instance.Name}";
        }, ex => ex is InvalidOperationException ? ex.Message : "Could not import that instance or pack");
    }

    private void RefreshContent()
    {
        ContentFiles.Clear();
        SelectedFile = null;

        if (SelectedInstance is not null)
            foreach (var file in _content.List(SelectedInstance.Id, SelectedType))
                ContentFiles.Add(new ContentRow(file));

        HasFiles = ContentFiles.Count > 0;

        if (!IsBrowse && _opened)
            _ = LoadContentMetadataAsync();
    }

    private async Task LoadContentMetadataAsync()
    {
        _updatesCts?.Cancel();
        _updatesCts?.Dispose();
        _updatesCts = null;

        if (SelectedInstance is not { } instance || ContentFiles.Count == 0)
            return;
        
        var type = SelectedType;
        var loader = type == ContentType.Mod ? LoaderSlug(instance.Loader) : null;
        var rows = ContentFiles.ToList();
        var cts = new CancellationTokenSource();
        _updatesCts = cts;

        try
        {
            var byPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var row in rows)
            {
                var hash = await Sha1ForAsync(row.File, cts.Token);

                if (hash is not null)
                    byPath[row.File.FilePath] = hash;
            }

            try
            {
                await LoadIdentitiesAsync(rows, byPath, instance.Id, type, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                AppendLog("could not identify installed content: " + ex.Message);
            }

            try
            {
                var updates = await _modrinth.CheckUpdatesAsync(byPath.Values, loader, instance.Version, cts.Token);

                if (cts.IsCancellationRequested ||
                    SelectedInstance?.Id != instance.Id ||
                    SelectedType != type)
                {
                    return;
                }

                foreach (var row in rows)
                {
                    if (!byPath.TryGetValue(row.File.FilePath, out var hash))
                        continue;

                    if (!updates.TryGetValue(hash, out var version))
                        continue;

                    var current = version.Files.Any(file =>
                        string.Equals(file.Hashes.Sha1, hash, StringComparison.OrdinalIgnoreCase));

                    row.Update = current ? null : version;
                }
            }

            catch (OperationCanceledException)
            {
                
            }
            catch (Exception ex)
            {
                AppendLog("couldn't check updates: " + ex.Message);
            }
        } 
        catch (OperationCanceledException)
        {

        }
        catch (Exception ex)
        {
            AppendLog("couldn't refresh content: " + ex.Message);
        }
    }

    private async Task<string?> Sha1ForAsync(ContentFile file, CancellationToken ct)
    {
        var normalized = file.FilePath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase) ? file.FilePath[..^".disabled".Length] : file.FilePath;

        var info = new FileInfo(file.FilePath);

        if (!info.Exists)
            return null;
        
        if (_hashCache.TryGetValue(normalized, out var cached) && cached.Length == info.Length && cached.Modified == info.LastWriteTimeUtc)
            return cached.Sha1;
        
        var hash = await Task.Run(() => ModrinthClient.Sha1Async(file.FilePath, ct), ct);
        _hashCache[normalized] = (info.Length, info.LastWriteTimeUtc, hash);
        return hash;
    } 

    private async Task LoadIdentitiesAsync(IReadOnlyList<ContentRow> rows, IReadOnlyDictionary<string, string> byPath, string instanceId, ContentType type, CancellationToken ct)
    {
        var missing = new List<string>();

        foreach (var row in rows)
        {
            if (!byPath.TryGetValue(row.File.FilePath, out var hash))
                continue;
            
            if (_identities.TryGetValue(hash, out var identity))
            {
                row.Identity = identity;
                continue;
            }

            if (!_identityMisses.Contains(hash))
                missing.Add(hash);
        }

        missing = missing.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (missing.Count == 0)
            return;
        
        var versions = await _modrinth.GetVersionsByHashesAsync(missing, ct);

        var projectIds = versions.Values.Select(version => version.ProjectId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var projects = projectIds.Count == 0 ? new Dictionary<string, ModrinthProject>(StringComparer.OrdinalIgnoreCase) : await _modrinth.GetProjectsAsync(projectIds, ct);

        if (ct.IsCancellationRequested || SelectedInstance?.Id != instanceId || SelectedType != type)
            return;
        

        var added = false;

        foreach (var hash in missing)
        {
            if (!versions.TryGetValue(hash, out var version) || !projects.TryGetValue(version.ProjectId, out var project))
            {
                _identityMisses.Add(hash);
                continue;
            }

            _identities[hash] = new ContentIdentity(project.Id, project.Title, project.IconUrl ?? string.Empty, version.VersionNumber);

            added = true;
        }

        foreach (var row in rows)
        {
            if (!byPath.TryGetValue(row.File.FilePath, out var hash))
                continue;
            
            if (_identities.TryGetValue(hash, out var identity))
                row.Identity = identity;
        }

        if (added)
        {
            _identityStore.Save(_identities);
        }
    }

    public void Dispose()
    {
        _updatesCts?.Cancel();
        _updatesCts?.Dispose();
        _cts?.Cancel();
        _cts?.Dispose();
        _session?.Dispose();
        _modrinth.Dispose();
        _uploader.Dispose();
        _logFile?.Dispose();
    }
}
