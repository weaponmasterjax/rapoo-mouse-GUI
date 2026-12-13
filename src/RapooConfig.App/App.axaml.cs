using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using RapooConfig.App.Services;
using RapooConfig.App.ViewModels;
using RapooConfig.App.Views;

namespace RapooConfig.App;

public partial class App : Application
{
    public static bool StartMinimized { get; set; }

    private TrayIcon? _trayIcon;
    private MainWindowViewModel? _vm;
    private MainWindow? _mainWindow;
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private NativeMenuItem? _statusMenuItem;
    private NativeMenuItem? _toggleWindowItem;
    private NativeMenuItem? _notifyBatteryItem;
    private NativeMenuItem? _refreshItem;
    private NativeMenuItem? _quitItem;
    private bool _isExplicitExit;
    private bool _isMinimizedToTray;
    private bool _hasShownMinimizedHint;
    private bool _trayRefreshQueued;
    private (bool Connected, bool Wireless, int Battery, bool ShowBadge, bool Charging)? _lastTrayIconState;
    private string? _lastTrayTooltip;
    private string? _lastTrayStatusLine;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _vm = new MainWindowViewModel();
            var win = new MainWindow { DataContext = _vm };
            _mainWindow = win;
            desktop.MainWindow = win;

            desktop.ShutdownRequested += (_, _) =>
            {
                _isExplicitExit = true;
                _trayIcon?.Dispose();
                _vm.Dispose();
            };

            WireWindowTrayLifecycle(desktop, win, _vm);
            SetupTrayIcon(desktop, win, _vm);

            if (StartMinimized)
            {
                _isMinimizedToTray = true;
                win.ShowInTaskbar = false;
                win.WindowState = WindowState.Minimized;
                win.Opened += OnStartMinimizedOpened;
            }

            _ = _vm.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnStartMinimizedOpened(object? sender, EventArgs e)
    {
        if (_mainWindow is null) return;
        _mainWindow.Opened -= OnStartMinimizedOpened;
        Dispatcher.UIThread.Post(() =>
        {
            if (_mainWindow is not null && _isMinimizedToTray)
            {
                _mainWindow.ShowInTaskbar = false;
                _mainWindow.Hide();
                UpdateTrayToggleText();
            }
        });
    }

    public void MinimizeToTray()
    {
        if (_mainWindow is null || _vm is null || _isExplicitExit) return;

        _isMinimizedToTray = true;
        _mainWindow.ShowInTaskbar = false;
        _mainWindow.Hide();
        UpdateTrayToggleText();

        if (!_hasShownMinimizedHint)
        {
            _hasShownMinimizedHint = true;
            _ = DesktopNotificationService.SendAsync(
                _vm.L["TrayMinimizedTitle"],
                _vm.L["TrayMinimizedBody"],
                critical: false,
                replaceId: 1000);
        }
    }

    public void RestoreFromTray()
    {
        if (_mainWindow is null) return;

        _isMinimizedToTray = false;
        _mainWindow.ShowInTaskbar = true;
        if (!_mainWindow.IsVisible)
            _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
        UpdateTrayToggleText();
    }

    private void ToggleWindowVisibility()
    {
        if (_mainWindow is null) return;
        if (_isMinimizedToTray || !_mainWindow.IsVisible || _mainWindow.WindowState == WindowState.Minimized)
            RestoreFromTray();
        else
            MinimizeToTray();
    }

    private void RequestExit()
    {
        _isExplicitExit = true;
        _desktop?.Shutdown();
    }

    private void WireWindowTrayLifecycle(IClassicDesktopStyleApplicationLifetime desktop, MainWindow win, MainWindowViewModel vm)
    {
        win.Closing += (_, e) =>
        {
            if (!_isExplicitExit && vm.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                MinimizeToTray();
                return;
            }

            _isExplicitExit = true;
            desktop.Shutdown();
        };

        win.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty &&
                win.WindowState == WindowState.Minimized &&
                vm.MinimizeToTrayOnMinimize &&
                !_isExplicitExit &&
                !_isMinimizedToTray)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (win.WindowState == WindowState.Minimized && vm.MinimizeToTrayOnMinimize && !_isExplicitExit)
                        MinimizeToTray();
                });
            }
        };
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, MainWindow win, MainWindowViewModel vm)
    {
        try
        {
            var menu = new NativeMenu();

            _statusMenuItem = new NativeMenuItem(vm.TrayBatteryLine) { IsEnabled = false };
            _toggleWindowItem = new NativeMenuItem(vm.L[StartMinimized ? "ShowWindow" : "HideToTray"]);
            _toggleWindowItem.Click += (_, _) => ToggleWindowVisibility();

            _notifyBatteryItem = new NativeMenuItem(vm.L["TrayBatteryNotify"]);
            _notifyBatteryItem.Click += async (_, _) => await vm.NotifyCurrentBatteryStatusAsync();

            _refreshItem = new NativeMenuItem(vm.L["Refresh"]);
            _refreshItem.Click += async (_, _) => await vm.RefreshDeviceAsync();

            _quitItem = new NativeMenuItem(vm.L["Quit"]);
            _quitItem.Click += (_, _) => RequestExit();

            menu.Items.Add(_statusMenuItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(_toggleWindowItem);
            menu.Items.Add(_notifyBatteryItem);
            menu.Items.Add(_refreshItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(_quitItem);

            _trayIcon = new TrayIcon
            {
                Icon = TrayBatteryIconRenderer.CreateIcon(vm.IsConnected, vm.IsWireless, vm.BatteryPercent, vm.ShowTrayBatteryBadge, vm.IsCharging),
                ToolTipText = vm.TrayTooltip,
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => ToggleWindowVisibility();

            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(MainWindowViewModel.TrayTooltip)
                    or nameof(MainWindowViewModel.TrayBatteryLine)
                    or nameof(MainWindowViewModel.BatteryPercent)
                    or nameof(MainWindowViewModel.IsCharging)
                    or nameof(MainWindowViewModel.IsConnected)
                    or nameof(MainWindowViewModel.IsWireless)
                    or nameof(MainWindowViewModel.IsPreviewMode)
                    or nameof(MainWindowViewModel.ShowTrayBatteryBadge))
                {
                    QueueTrayPresentationRefresh();
                }
            };

            vm.L.PropertyChanged += (_, _) => Dispatcher.UIThread.Post(RefreshTrayMenuLabels);
        }
        catch
        {
            // Tray icons are optional on minimal Linux desktop environments
        }
    }

    private void QueueTrayPresentationRefresh()
    {
        if (_trayRefreshQueued) return;
        _trayRefreshQueued = true;
        Dispatcher.UIThread.Post(async () =>
        {
            await Task.Delay(80);
            _trayRefreshQueued = false;
            RefreshTrayPresentation();
        }, DispatcherPriority.Background);
    }

    private void RefreshTrayPresentation()
    {
        if (_trayIcon is null || _vm is null) return;

        var tooltip = _vm.TrayTooltip;
        if (_lastTrayTooltip != tooltip)
        {
            _lastTrayTooltip = tooltip;
            _trayIcon.ToolTipText = tooltip;
        }

        var iconState = (_vm.IsConnected, _vm.IsWireless, _vm.BatteryPercent, _vm.ShowTrayBatteryBadge, _vm.IsCharging);
        if (_lastTrayIconState != iconState)
        {
            _lastTrayIconState = iconState;
            _trayIcon.Icon = TrayBatteryIconRenderer.CreateIcon(
                _vm.IsConnected,
                _vm.IsWireless,
                _vm.BatteryPercent,
                _vm.ShowTrayBatteryBadge,
                _vm.IsCharging);
        }

        var statusLine = _vm.TrayBatteryLine;
        if (_statusMenuItem is not null && _lastTrayStatusLine != statusLine)
        {
            _lastTrayStatusLine = statusLine;
            _statusMenuItem.Header = statusLine;
        }
    }

    private void RefreshTrayMenuLabels()
    {
        if (_vm is null) return;
        if (_statusMenuItem is not null)
            _statusMenuItem.Header = _vm.TrayBatteryLine;
        if (_notifyBatteryItem is not null)
            _notifyBatteryItem.Header = _vm.L["TrayBatteryNotify"];
        if (_refreshItem is not null)
            _refreshItem.Header = _vm.L["Refresh"];
        if (_quitItem is not null)
            _quitItem.Header = _vm.L["Quit"];
        UpdateTrayToggleText();
    }

    private void UpdateTrayToggleText()
    {
        if (_toggleWindowItem is null || _vm is null || _mainWindow is null) return;
        bool hidden = _isMinimizedToTray || !_mainWindow.IsVisible || _mainWindow.WindowState == WindowState.Minimized;
        _toggleWindowItem.Header = _vm.L[hidden ? "ShowWindow" : "HideToTray"];
    }
}
