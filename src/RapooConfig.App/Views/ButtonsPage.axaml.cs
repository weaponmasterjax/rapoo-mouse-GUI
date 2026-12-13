using Avalonia.Controls;
using Avalonia.Input;
using RapooConfig.App.Services;
using RapooConfig.App.ViewModels;

namespace RapooConfig.App.Views;

public partial class ButtonsPage : UserControl
{
    public ButtonsPage()
    {
        InitializeComponent();
    }

    private void OnShortcutCaptureKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (AvaloniaKeyMapper.IsModifierOnly(e.Key))
            return;

        byte usage = AvaloniaKeyMapper.ToHidUsage(e.Key);
        if (usage != 0)
        {
            var mods = AvaloniaKeyMapper.ToRapooModifiers(e.KeyModifiers);
            vm.CaptureShortcutForSelectedButton(mods, usage);
            e.Handled = true;
        }
    }
}
