using System.ComponentModel;

using System.Windows;

using Microsoft.Extensions.DependencyInjection;
using Serilog;
using XIVLauncher.Accounts;
using XIVLauncher.Core;
using XIVLauncher.Login.WeGame;
using XIVLauncher.Settings;
using XIVLauncher.Windows.ViewModel.Main;
using XIVLauncher.Windows.ViewModel.Main.Services;
using XIVLauncher.Xaml;

namespace XIVLauncher.Windows.Main;

/// <summary>
///     Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow
{
    private readonly IServiceProvider services;
    private readonly ISettingsStore   settingsStore;

    private bool everShown;

    internal MainWindow
    (
        MainWindowViewModel viewModel,
        ISettingsStore      settingsStore,
        IAccountService     accountService,
        IServiceProvider    services
    )
    {
        InitializeComponent();

        this.settingsStore = settingsStore;
        this.services      = services;

        DataContext = viewModel;
        PinkHome.Initialize(services.GetRequiredService<AppPaths>(), () => settingsStore.Settings.Game.GamePath);

        LoginCard.AccountListView.ContextMenu!.DataContext = viewModel.AccountSwitcher;

        viewModel.WorkflowInteractionFactory = () => new MainWindowLoginUIService(this, viewModel.LoginPage, settingsStore, accountService);
        viewModel.IsWindowActive             = () => Dispatcher.Invoke(() => IsVisible);

        viewModel.LoginPasswordDisplayRequested += password => LoginCard.LoginPassword.Password = password;
        viewModel.ActivateRequested += () => Dispatcher.Invoke
        (() =>
            {
                viewModel.GameUpdateMonitor.QueueCheck();

                Show();
                Activate();

                if (WindowState != WindowState.Normal)
                    WindowState = WindowState.Normal;

                Focus();
            }
        );
        viewModel.HideRequested     += () => Dispatcher.Invoke(Hide);
        viewModel.SnackbarRequested += message => Dispatcher.Invoke(() => CopySnackbar.MessageQueue?.Enqueue(message));

        LoginCard.SettingsRequested            += OnSettingsRequested;
        LoginCard.AccountSwitchRequested       += OnAccountSwitchRequested;
        LoginCard.AccountFieldCopyRequested    += OnAccountFieldCopyRequested;
        LoginCard.ClearCurrentAccountRequested += OnClearCurrentAccountRequested;

        Closed       += viewModel.OnWindowClosed;
        Closing      += viewModel.OnWindowClosing;


        Title += " v" + AppUtil.GetAssemblyVersion();
    }


    private void PinkComponents_OnClick(object sender, RoutedEventArgs e) => PinkHome.ShowComponents();

    private void PinkServices_OnClick(object sender, RoutedEventArgs e) => PinkHome.ShowServices();
    private MainWindowViewModel Model => (MainWindowViewModel)DataContext;

    public async Task InitializeAsync()
    {
        Model.ApplyStartupDefaults();

        if (!HasPlayableGamePath())
        {
            var setup = ActivatorUtilities.CreateInstance<FirstTimeSetup>(services);
            setup.ShowDialog();

            if (!setup.WasCompleted)
            {
                Environment.Exit(0);
                return;
            }

            Model.Settings.ReloadFromSettings();
        }

        Model.GameUpdateMonitor.Start();

        var shouldRestoreSavedSession = Model.CanRestoreSavedSession;
        var startupTask               = Task.Run(Model.RunStartupTasksAsync);

        if (shouldRestoreSavedSession)
            await startupTask;

        Log.Information("MainWindow initialized");

        Show();
        Activate();

        Model.ShowCredTypeRecoveryMessage();

        everShown =  true;
        Activated += (_, _) => Model.GameUpdateMonitor.QueueCheck();
    }

    protected override void OnSourceInitialized
    (
        EventArgs e
    )
    {
        base.OnSourceInitialized(e);

        try
        {
            PreserveWindowPosition.RestorePosition(this);

        }
        catch (Exception ex)
        {
            Log.Error(ex, "Couldn't restore window position");
        }
    }

    private bool HasPlayableGamePath()
    {
        if (settingsStore.Settings.Game.GamePath?.Exists == true)
            return true;

        var weGamePath = settingsStore.Settings.Game.WeGamePath;
        if (weGamePath == null)
            return false;

        return WeGamePathValidator.IsValidGameRoot(weGamePath.FullName) &&
               WeGamePathValidator.IsValidSdologinDir(WeGamePathValidator.DeriveSdologinDir(weGamePath.FullName));
    }

    private void OnAccountSwitchRequested
    (
        object?   sender,
        EventArgs e
    ) =>
        SuppressAccountSelectionTracking(Model.SwitchAccountFromSwitcher);

    private void SuppressAccountSelectionTracking
    (
        Action switchAction
    )
    {
        LoginCard.SuppressAccountSelectionTracking = true;

        try
        {
            switchAction();
        }
        finally
        {
            LoginCard.SuppressAccountSelectionTracking = false;
        }
    }

    private void OnAccountFieldCopyRequested
    (
        object? sender,
        string  text
    ) =>
        Model.CopyAccountField(text);

    private void OnClearCurrentAccountRequested
    (
        object?   sender,
        EventArgs e
    ) =>
        Model.ClearCurrentAccount();

    private void OnSettingsRequested
    (
        object?   sender,
        EventArgs e
    )
    {
        var window = new SettingsWindow(Model.Settings)
        {
            Owner = this
        };

        window.ShowDialog();
    }

    private void MainWindow_OnClosing
    (
        object          sender,
        CancelEventArgs e
    )
    {
        if (!everShown)
            return;

        try
        {
            PreserveWindowPosition.SaveWindowPosition(this);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Couldn't save window position");
        }
    }

}
