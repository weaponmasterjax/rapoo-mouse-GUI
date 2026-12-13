using Avalonia.Controls;
using FluentAvalonia.UI.Controls;

namespace RapooConfig.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnNavSelectionChanged(object? sender, NavigationViewSelectionChangedEventArgs e)
    {
        if (ContentHost is null) return;
        if (e.SelectedItem is NavigationViewItem item && int.TryParse(item.Tag?.ToString(), out int idx))
        {
            for (int i = 0; i < ContentHost.Children.Count; i++)
            {
                ContentHost.Children[i].IsVisible = i == idx;
            }
        }
    }
}
