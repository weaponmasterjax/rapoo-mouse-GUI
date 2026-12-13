using Avalonia.Controls;
using Avalonia.Interactivity;
using RapooConfig.App.ViewModels;

namespace RapooConfig.App.Controls;

public partial class MouseDiagramControl : UserControl
{
    public MouseDiagramControl()
    {
        InitializeComponent();
    }

    private void OnTopViewClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.IsBottomView = false;
    }

    private void OnBottomViewClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.IsBottomView = true;
    }
}
