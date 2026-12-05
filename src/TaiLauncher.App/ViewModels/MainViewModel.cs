using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaiLauncher.Core;

namespace TaiLauncher.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly LauncherPaths _paths;
    private readonly InstanceStore _store;
    private readonly GameLauncher _launcher;
    private readonly StringBuilder _log = new();
    private readonly SettingsStore _settingsStore;
    private readonly LauncherSettings _settings;
    private readonly ModStore _mods;
    private readonly StreamWriter? _logFile;
    private readonly ModpackImporter _packs;
    private Instance? _attached;
    private CancellationTokenSource? _cts;
    private LaunchSession? _session;

    private static readonly bool UpdatesEnabled = false;

    public ObservableCollection<Instance> Instances { get; } = new();
    public ObservableCollection<string> Versions { get; } = new();
    public ObservableCollection<ModFile> Mods { get; } = new();

    public int[] RamOptions { get; } = [1024, 2048, 4096, 6144, 8192, 12288, 16384];

    public string[] LoaderOptions { get; } = ["Vanilla", "Fabric", "Quilt", "Forge", "NeoForge"];
    
    [ObservableProperty]
    public partial Instance? SelectedInstance { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccount))]
    [NotifyPropertyChangedFor(nameof(SetupButtonText))]
    public partial string Username { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNameValid))]
    public partial string NameInput { get; set; } = "";

    [ObservableProperty]
    public partial bool IsSettingUp { get; set; }

    public bool HasAccount => !string.IsNullOrEmpty(Username);
    public bool IsNameValid => Regex.IsMatch(NameInput, "^[A-Za-z0-9_]{3,16}$");
    public string SetupButtonText => HasAccount ? "Save" : "Start playing";

    [ObservableProperty]
    public partial string Status { get; set; } = "Ready";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial double ProgressPercent { get; set; }

    [ObservableProperty]
    public partial string LogText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLogVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModToggleText))]
    [NotifyPropertyChangedFor(nameof(HasSelectedMod))]
    public partial ModFile? SelectedMod { get; set; }

    [ObservableProperty]
    public partial bool ConfirmModDelete { get; set; }

    [ObservableProperty]
    public partial bool IsEditOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContentTab))]
    public partial bool IsLogsTab { get; set; }

    public bool IsContentTab => !IsLogsTab;

    [ObservableProperty]
    public partial bool HasMods { get; set; }

    public bool HasSelectedMod => SelectedMod is not null;
    public string ModToggleText => SelectedMod?.IsEnabled == true ? "Disable" : "Enable";

    [ObservableProperty]
    public partial bool ConfirmDelete { get; set; }

    [RelayCommand]
    private void ToggleLog() => IsLogVisible = !IsLogVisible;

    [RelayCommand]
    private void ShowContent()
    {
        IsLogsTab = false;
        RefreshMods();
    }

    [RelayCommand]
    private void ShowLogs() => IsLogsTab = true;

    [RelayCommand]
    private void ToggleEdit()
    {
        ConfirmDelete = false;
        IsEditOpen = !IsEditOpen;
    }

    [RelayCommand]
    private void ToggleSelectedMod()
    {
        if (SelectedMod is null)
            return;

        var name = SelectedMod.Name;
        _mods.SetEnabled(SelectedMod, !SelectedMod.IsEnabled);
        RefreshMods();
        SelectedMod = Mods.FirstOrDefault(mod => mod.Name == name);
    }

    [RelayCommand]
    private void DeleteSelectedMod()
    {
        if (SelectedMod is null)
            return;

        if (!ConfirmModDelete)
        {
            ConfirmModDelete = true;
            return;
        }

        _mods.Delete(SelectedMod);
        RefreshMods();
    }

    [RelayCommand]
    private void OpenModsFolder()
    {
        if (SelectedInstance is null)
            return;

        var dir = _paths.InstanceMods(SelectedInstance.Id);
        Directory.CreateDirectory(dir);

        Process.Start(new ProcessStartInfo
        {
            FileName = dir,
            UseShellExecute = true,
        });
    }

    [RelayCommand]
    private void FinishSetup()
    {
        if (!IsNameValid)
            return;
        
        Username = NameInput.Trim();
        _settings.Username = Username;
        _settingsStore.Save(_settings);
        IsSettingUp = false;
    }

    [RelayCommand]
    private void ChangeName()
    {
        NameInput = Username;
        IsSettingUp = true;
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
        Username = _settings.Username ?? "";
        NameInput = Username;
        IsSettingUp = !HasAccount;

        _store = new InstanceStore(paths);
        _mods = new ModStore(paths);
        _launcher = new GameLauncher(paths);

        _packs = new ModpackImporter(paths, _store);
        _packs.Log += line => Dispatcher.UIThread.Post(() => AppendLog(line));
        _packs.Progress += (done, total) => Dispatcher.UIThread.Post(() =>
        {
            ProgressPercent = total > 0 ? done * 100.0 / total : 0;
            Status = $"downloading pack: {done}/{total}";
        });

        foreach (var instance in _store.LoadAll())
        {
            Instances.Add(instance);
        }

        SelectedInstance = Instances.FirstOrDefault();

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
        
        _ = LoadVersionsAsync();
        if (UpdatesEnabled)
            _ = CheckUpdatesAsync();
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
        try
        {
            var versions = await _launcher.GetReleaseVersionsAsync();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Versions.Clear();

                foreach (var version in versions)
                    Versions.Add(version);
            });
        }
        catch (Exception ex)
        {
            AppendLog("Could not load the version list: " + ex.Message);
        }
    }

    partial void OnSelectedInstanceChanged(Instance? value)
    {
        if (_attached is not null)
            _attached.PropertyChanged -= OnInstanceEdited;
        
        _attached = value;

        if (_attached is not null)
            _attached.PropertyChanged += OnInstanceEdited;
        
        ConfirmDelete = false;
        IsEditOpen = false;
        RefreshMods();
    }
    
    partial void OnSelectedModChanged(ModFile? value) => ConfirmModDelete = false;

    private void OnInstanceEdited(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is Instance instance)
            _store.Save(instance);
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
    private async Task Play()
    {
        if (SelectedInstance is null || IsBusy)
            return;
        
        if (!Regex.IsMatch(Username, "^[A-Za-z0-9_]{3,16}$"))
        {
            Status = "Name must be 3-16 characters long and contain only letters, numbers, and underscores.";
            return;
        }

        var javaPath = SelectedInstance.JavaPath?.Trim();

        if (!string.IsNullOrEmpty(javaPath))
        {
            if (Directory.Exists(javaPath))
            {
                javaPath = Path.Combine(javaPath, "bin", "java.exe");
            }

            if (!File.Exists(javaPath))
            {
                Status = "That Java path doesn't exist.";
                return;
            }
        }

        IsLogsTab = true;
        IsBusy = true;
        ProgressPercent = 0;
        _log.Clear();
        LogText = string.Empty;
        _cts = new CancellationTokenSource();

        try
        {
            Status = SelectedInstance.Loader == "Vanilla"
                ? "Checking files..."
                : $"Preparing {SelectedInstance.Loader}...";

            var gameDir = _paths.InstanceGame(SelectedInstance.Id);
            var version = await _launcher.PrepareAsync(SelectedInstance, _cts.Token);

            _session = await _launcher.LaunchAsync(
                version,
                Username.Trim(),
                gameDir,
                SelectedInstance.RamMb,
                javaPath,
                _cts.Token
            );

            _session.Log += line => Dispatcher.UIThread.Post(() => AppendLog(line));

            if (_cts.IsCancellationRequested)
                _session.Cancel();

            var exitCode = await _session.WaitForExitAsync();

            Status = _cts.IsCancellationRequested ? "Cancelled" : exitCode == 0 ? "Game exited successfully." : $"Game exited with code {exitCode}";
        }
        catch (OperationCanceledException)
        {
            Status = "Cancelled";
        }
        catch (Exception ex)
        {
            Status = "Could not start the game";
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            ProgressPercent = 0;
            _session?.Dispose();
            _session = null;
            _cts.Dispose();
            _cts = null;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        _cts?.Cancel();
        _session?.Cancel();
    }

    [RelayCommand]
    private void New()
    {
        var instance = new Instance
        {
            Loader = SelectedInstance?.Loader ?? "Vanilla",
            Name = NextName(),
            Version = SelectedInstance?.Version ?? "1.21.4",
            RamMb = SelectedInstance?.RamMb ?? 4096,
        };

        _store.Save(instance);
        Instances.Add(instance);
        SelectedInstance = instance;
        IsEditOpen = true;
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (SelectedInstance is null) return;

        var source = SelectedInstance;
        var copy = new Instance
        {
            Loader = source.Loader,
            Name = source.Name + " copy",
            Version = source.Version,
            RamMb = source.RamMb,
            JavaPath = source.JavaPath,
        };

        _store.Save(copy);
        Instances.Add(copy);
        SelectedInstance = copy;
    }

    [RelayCommand]
    private void Delete()
    {
        if (SelectedInstance is null) return;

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
        SelectedInstance = Instances.FirstOrDefault();
        ConfirmDelete = false;
    }

    private string NextName()
    {
        var number = 1;
        while (Instances.Any(i => i.Name == $"New instance {number}"))
            number++;
        
        return $"New instance {number}";
    }

    [RelayCommand]
    private void OpenFolder()
    {
        var dir = SelectedInstance is null ? _paths.Root : _paths.InstanceGame(SelectedInstance.Id);

        Directory.CreateDirectory(dir);

        Process.Start(new ProcessStartInfo
        {
            FileName = dir,
            UseShellExecute = true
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

        SelectedInstance.IconPath = dest;
    }

    public void ImportMods(IEnumerable<string?> paths)
    {
        if (SelectedInstance is null || IsBusy)
            return;

        var count = 0;

        foreach (var path in paths)
        {
            if (path is null || !path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                continue;

            _mods.Import(SelectedInstance.Id, path);
            count++;
        }

        if (count == 0)
            return;

        RefreshMods();
    }

    public async Task ImportPack(string? path)
    {
        if (path is null || IsBusy)
            return;

        IsBusy = true;
        ProgressPercent = 0;
        Status = "reading pack...";
        _log.Clear();
        LogText = string.Empty;
        _cts = new CancellationTokenSource();
        IsLogsTab = true;

        try
        {
            var instance = await _packs.ImportAsync(path, _cts.Token);
            Instances.Add(instance);
            SelectedInstance = instance;
            Status = $"Imported {instance.Name}";
        }    
        catch (OperationCanceledException)
        {
            Status = "Cancelled";
        }
        catch (Exception ex)
        {
            Status = "Could not import that pack";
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

    private void RefreshMods()
    {
        Mods.Clear();
        SelectedMod = null;

        if (SelectedInstance is not null)
            foreach (var mod in _mods.List(SelectedInstance.Id))
                Mods.Add(mod);

        HasMods = Mods.Count > 0;
    }
}
