using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using RapooConfig.App.ViewModels;
using RapooConfig.App.Views;

namespace RapooConfig.App;

public partial class App : Application
{
    private TrayIcon? _trayIcon;
    private MainWindowViewModel? _vm;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _vm = new MainWindowViewModel();
            var win = new MainWindow { DataContext = _vm };
            desktop.MainWindow = win;
            desktop.ShutdownRequested += (_, _) =>
            {
                _trayIcon?.Dispose();
                _vm.Dispose();
            };

            SetupTrayIcon(desktop, win, _vm);
            _ = _vm.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, MainWindow win, MainWindowViewModel vm)
    {
        try
        {
            var menu = new NativeMenu();
            var showItem = new NativeMenuItem(vm.L["ShowWindow"]);
            showItem.Click += (_, _) =>
            {
                win.Show();
                win.WindowState = WindowState.Normal;
                win.Activate();
            };
            var refreshItem = new NativeMenuItem(vm.L["Refresh"]);
            refreshItem.Click += async (_, _) => await vm.RefreshDeviceAsync();
            var quitItem = new NativeMenuItem(vm.L["Quit"]);
            quitItem.Click += (_, _) => desktop.Shutdown();

            menu.Items.Add(showItem);
            menu.Items.Add(refreshItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(quitItem);

            using var iconStream = AssetLoader.Open(new Uri("avares://RapooConfig/Assets/app-icon.png"));
            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(iconStream),
                ToolTipText = vm.TrayTooltip,
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) =>
            {
                win.Show();
                win.WindowState = WindowState.Normal;
                win.Activate();
            };

            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(MainWindowViewModel.TrayTooltip) or nameof(MainWindowViewModel.BatteryPercent) or nameof(MainWindowViewModel.IsConnected))
                {
                    if (_trayIcon is not null)
                        _trayIcon.ToolTipText = vm.TrayTooltip;
                }
            };
        }
        catch
        {
            // Tray icons are optional on minimal Linux desktop environments
        }
    }
}
