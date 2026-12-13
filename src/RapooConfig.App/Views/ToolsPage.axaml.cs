using Avalonia.Controls;
using Avalonia.Interactivity;
using RapooConfig.App.ViewModels;

namespace RapooConfig.App.Views;

public partial class ToolsPage : UserControl
{
    public ToolsPage()
    {
        InitializeComponent();
    }

    private async void OnCopyUdevClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top?.Clipboard is not null)
        {
            await top.Clipboard.SetTextAsync(vm.UdevRulesText);
            vm.StatusBanner = vm.L.IsChinese ? "udev 规则已复制到剪贴板。" : "udev rules copied to clipboard.";
        }
    }
}
