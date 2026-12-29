using System;
using System.Collections.Generic;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaiLauncher.Core;

namespace TaiLauncher.App.ViewModels;

public enum ShellPage
{
    Overview,
    Content,
    Worlds,
    Servers,
    Modpacks,
    Logs,
    InstanceSettings,
    Accounts,
    Settings,
}

/// <summary>
/// View-only navigation shell around the existing <see cref="MainViewModel"/>.
/// Keeps the backend flags and the visible drill-in page in sync without duplicating
/// any launcher, content, world, server or account logic.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly Stack<ShellPage> _history = new();
    private bool _syncing;

    public MainViewModel Vm { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverviewPage))]
    [NotifyPropertyChangedFor(nameof(IsContentPage))]
    [NotifyPropertyChangedFor(nameof(IsWorldsPage))]
    [NotifyPropertyChangedFor(nameof(IsServersPage))]
    [NotifyPropertyChangedFor(nameof(IsModpacksPage))]
    [NotifyPropertyChangedFor(nameof(IsLogsPage))]
    [NotifyPropertyChangedFor(nameof(IsInstanceSettingsPage))]
    [NotifyPropertyChangedFor(nameof(IsAccountsPage))]
    [NotifyPropertyChangedFor(nameof(IsSettingsPage))]
    [NotifyPropertyChangedFor(nameof(ShowBack))]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    [NotifyPropertyChangedFor(nameof(PageTitle))]
    [NotifyPropertyChangedFor(nameof(PageSubtitle))]
    [NotifyPropertyChangedFor(nameof(ShowPageHeader))]
    public partial ShellPage Page { get; set; }

    public bool IsOverviewPage => Page == ShellPage.Overview;
    public bool IsContentPage => Page == ShellPage.Content;
    public bool IsWorldsPage => Page == ShellPage.Worlds;
    public bool IsServersPage => Page == ShellPage.Servers;
    public bool IsModpacksPage => Page == ShellPage.Modpacks;
    public bool IsLogsPage => Page == ShellPage.Logs;
    public bool IsInstanceSettingsPage => Page == ShellPage.InstanceSettings;
    public bool IsAccountsPage => Page == ShellPage.Accounts;
    public bool IsSettingsPage => Page == ShellPage.Settings;

    public bool IsOnboarding => Vm.IsSettingUp && !Vm.HasAccount;
    public bool ShowPageHeader => !IsOnboarding && !IsOverviewPage;
    public bool ShowBack => Page != ShellPage.Overview && !IsOnboarding;
    public bool CanGoBack => ShowBack;
    public bool CanExportPack => Vm.HasInstance && !Vm.IsBusy && !Vm.IsRunning;
    public string AccountInitial => string.IsNullOrWhiteSpace(Vm.Username) ? "?" : Vm.Username[..1].ToUpperInvariant();
    public string InstanceInitial => string.IsNullOrWhiteSpace(Vm.SelectedInstance?.Name) ? "?" : Vm.SelectedInstance!.Name.Trim()[..1].ToUpperInvariant();
    public bool HasRailInstances => Vm.RailInstances.Count > 0;
    public bool HasNoRailInstances => Vm.RailInstances.Count == 0;

    public string PageTitle => Page switch
    {
        ShellPage.Overview => "Overview",
        ShellPage.Content => "Content",
        ShellPage.Worlds => "Worlds",
        ShellPage.Servers => "Servers",
        ShellPage.Modpacks => "Modpacks",
        ShellPage.Logs => "Logs",
        ShellPage.InstanceSettings => "Instance settings",
        ShellPage.Accounts => IsOnboarding ? "Welcome to Tai Launcher" : "Accounts",
        ShellPage.Settings => "Launcher settings",
        _ => "Tai Launcher",
    };

    public string PageSubtitle => Page switch
    {
        ShellPage.Overview => "Your instance at a glance.",
        ShellPage.Content => "Mods, resource packs, and shaders for this instance.",
        ShellPage.Worlds => "Back up, restore, and manage saved worlds.",
        ShellPage.Servers => "Save servers and join them in one click.",
        ShellPage.Modpacks => "Discover Modrinth modpacks, import a pack, or export this instance.",
        ShellPage.Logs => "Launcher and game output, crash details, and log sharing.",
        ShellPage.InstanceSettings => "Changes save automatically as you edit.",
        ShellPage.Accounts => IsOnboarding
            ? "Pick the offline player name you will use in game."
            : "Manage offline player names and choose who is playing.",
        ShellPage.Settings => "Defaults for new instances and launch arguments.",
        _ => "",
    };

    public ShellViewModel(MainViewModel vm)
    {
        Vm = vm;
        Vm.PropertyChanged += OnVmPropertyChanged;
        Vm.RailInstances.CollectionChanged += OnRailInstancesChanged;
        AttachSelectedInstance(Vm.SelectedInstance);

        if (Vm.IsSettingUp && !Vm.HasAccount)
            Page = ShellPage.Accounts;
        else
            Page = ShellPage.Overview;
    }

    private Instance? _watchedInstance;

    private void AttachSelectedInstance(Instance? instance)
    {
        if (_watchedInstance is not null)
            _watchedInstance.PropertyChanged -= OnSelectedInstancePropertyChanged;

        _watchedInstance = instance;

        if (_watchedInstance is not null)
            _watchedInstance.PropertyChanged += OnSelectedInstancePropertyChanged;
    }

    private void OnSelectedInstancePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Instance.Name))
            OnPropertyChanged(nameof(InstanceInitial));
    }

    private void OnRailInstancesChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(HasRailInstances));
        OnPropertyChanged(nameof(HasNoRailInstances));
    }

    [RelayCommand]
    private void CancelDelete() => Vm.ConfirmDelete = false;

    [RelayCommand]
    private void CancelFileDelete() => Vm.ConfirmFileDelete = false;

    [RelayCommand]
    private void CancelWorldDelete() => Vm.ConfirmWorldDelete = false;

    [RelayCommand]
    private void CancelServerDelete() => Vm.ConfirmServerDelete = false;

    [RelayCommand]
    private void NavigateOverview() => NavigateTo(ShellPage.Overview);

    [RelayCommand]
    private void NavigateContent() => NavigateTo(ShellPage.Content);

    [RelayCommand]
    private void NavigateWorlds() => NavigateTo(ShellPage.Worlds);

    [RelayCommand]
    private void NavigateServers() => NavigateTo(ShellPage.Servers);

    [RelayCommand]
    private void NavigateModpacks() => NavigateTo(ShellPage.Modpacks);

    [RelayCommand]
    private void NavigateLogs() => NavigateTo(ShellPage.Logs);

    [RelayCommand]
    private void NavigateInstanceSettings() => NavigateTo(ShellPage.InstanceSettings);

    [RelayCommand]
    private void NavigateAccounts() => NavigateTo(ShellPage.Accounts);

    [RelayCommand]
    private void NavigateSettings() => NavigateTo(ShellPage.Settings);

    [RelayCommand]
    private void Back()
    {
        if (!CanGoBack)
            return;

        var target = ShellPage.Overview;

        while (_history.Count > 0)
        {
            var candidate = _history.Pop();
            if (candidate != Page && !(candidate == ShellPage.Accounts && Vm.IsSettingUp && !Vm.HasAccount))
            {
                target = candidate;
                break;
            }
        }

        NavigateTo(target, addHistory: false);
    }

    [RelayCommand]
    private void ToggleFile(ContentRow? row) => Vm.ToggleFileCommand.Execute(row);

    private void NavigateTo(ShellPage page, bool addHistory = true)
    {
        if (Page == page)
            return;

        if (addHistory)
            _history.Push(Page);

        _syncing = true;

        try
        {
            PrepareBackend(page);
            Page = page;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ExternalNavigate(ShellPage page, bool addHistory = true)
    {
        if (Page == page)
            return;

        NavigateTo(page, addHistory);
    }

    private void PrepareBackend(ShellPage page)
    {
        if (page != ShellPage.InstanceSettings && Vm.IsEditOpen)
            Vm.ToggleEditCommand.Execute(null);

        if (page != ShellPage.Settings && Vm.IsSettingsOpen)
            Vm.ToggleSettingsCommand.Execute(null);

        if (page != ShellPage.Accounts && Vm.IsAccountsOpen)
            Vm.ToggleAccountsCommand.Execute(null);

        switch (page)
        {
            case ShellPage.Overview:
                Vm.IsLogsTab = false;
                Vm.IsModpacksTab = false;
                Vm.IsWorldsTab = false;
                Vm.IsServersTab = false;
                Vm.IsBrowse = false;
                break;

            case ShellPage.Content:
                Vm.IsWorldsTab = false;
                Vm.IsServersTab = false;

                if (Vm.IsBrowse && Vm.HasInstance)
                    Vm.ShowBrowseCommand.Execute(null);
                else
                    Vm.ShowInstalledCommand.Execute(null);
                break;

            case ShellPage.Worlds:
                Vm.ShowWorldsCommand.Execute(null);
                break;

            case ShellPage.Servers:
                Vm.ShowServersCommand.Execute(null);
                break;

            case ShellPage.Modpacks:
                Vm.ShowModpacksCommand.Execute(null);
                break;

            case ShellPage.Logs:
                Vm.IsModpacksTab = false;
                Vm.IsWorldsTab = false;
                Vm.IsServersTab = false;
                Vm.IsLogsTab = true;
                break;

            case ShellPage.InstanceSettings:
                if (!Vm.IsEditOpen)
                    Vm.ToggleEditCommand.Execute(null);
                break;

            case ShellPage.Settings:
                if (!Vm.IsSettingsOpen)
                    Vm.ToggleSettingsCommand.Execute(null);
                break;

            case ShellPage.Accounts:
                if (!Vm.IsAccountsOpen && !IsOnboarding)
                    Vm.ToggleAccountsCommand.Execute(null);
                break;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsSettingUp) or nameof(MainViewModel.Username) or nameof(MainViewModel.HasAccount))
        {
            OnPropertyChanged(nameof(AccountInitial));
            OnPropertyChanged(nameof(IsOnboarding));
            OnPropertyChanged(nameof(ShowPageHeader));
            OnPropertyChanged(nameof(ShowBack));
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(PageTitle));
            OnPropertyChanged(nameof(PageSubtitle));

            if (_syncing)
                return;

            if (Vm.IsSettingUp && !Vm.HasAccount)
            {
                if (Page != ShellPage.Accounts)
                    ExternalNavigate(ShellPage.Accounts);
                return;
            }

            if (!Vm.IsSettingUp && Page == ShellPage.Accounts && !Vm.IsAccountsOpen)
            {
                _history.Clear();
                NavigateTo(ShellPage.Overview, addHistory: false);
            }

            return;
        }

        if (e.PropertyName == nameof(MainViewModel.SelectedInstance))
        {
            AttachSelectedInstance(Vm.SelectedInstance);
            OnPropertyChanged(nameof(InstanceInitial));
        }

        if (e.PropertyName is nameof(MainViewModel.HasInstance) or nameof(MainViewModel.IsBusy) or nameof(MainViewModel.IsRunning))
            OnPropertyChanged(nameof(CanExportPack));

        if (_syncing)
            return;

        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsEditOpen):
                if (Vm.IsEditOpen && Page != ShellPage.InstanceSettings)
                {
                    ExternalNavigate(ShellPage.InstanceSettings);
                }
                else if (!Vm.IsEditOpen && Page == ShellPage.InstanceSettings)
                {
                    if (Vm.HasInstance)
                    {
                        // Keep the user on the settings page when switching instances
                        // in the sidebar; the backend closes edit mode on every selection.
                        _syncing = true;
                        try
                        {
                            Vm.ToggleEditCommand.Execute(null);
                        }
                        finally
                        {
                            _syncing = false;
                        }
                    }
                    else
                    {
                        ExternalNavigate(ShellPage.Overview, addHistory: false);
                    }
                }
                break;

            case nameof(MainViewModel.IsSettingsOpen):
                if (Vm.IsSettingsOpen && Page != ShellPage.Settings)
                    ExternalNavigate(ShellPage.Settings);
                else if (!Vm.IsSettingsOpen && Page == ShellPage.Settings)
                    ExternalNavigate(ShellPage.Overview, addHistory: false);
                break;

            case nameof(MainViewModel.IsAccountsOpen):
                if (Vm.IsAccountsOpen && Page != ShellPage.Accounts)
                    ExternalNavigate(ShellPage.Accounts);
                else if (!Vm.IsAccountsOpen && Page == ShellPage.Accounts && Vm.HasAccount && !Vm.IsSettingUp)
                    ExternalNavigate(ShellPage.Overview, addHistory: false);
                break;

            case nameof(MainViewModel.IsLogsTab):
                if (Vm.IsLogsTab && Page != ShellPage.Logs)
                    ExternalNavigate(ShellPage.Logs);
                break;

            case nameof(MainViewModel.IsModpacksTab):
                if (!Vm.IsModpacksTab && Page == ShellPage.Modpacks)
                    ExternalNavigate(ShellPage.Overview, addHistory: false);
                break;
        }
    }

    public void Dispose()
    {
        Vm.PropertyChanged -= OnVmPropertyChanged;
        Vm.RailInstances.CollectionChanged -= OnRailInstancesChanged;
        AttachSelectedInstance(null);
        Vm.Dispose();
    }
}
