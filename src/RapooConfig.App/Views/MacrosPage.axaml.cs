using Avalonia.Controls;
using Avalonia.Input;
using RapooConfig.App.Services;
using RapooConfig.App.ViewModels;
using RapooConfig.Protocol.Models;

namespace RapooConfig.App.Views;

public partial class MacrosPage : UserControl
{
    public MacrosPage()
    {
        InitializeComponent();
    }

    private void OnMacroRecordKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsRecordingMacro) return;
        byte usage = AvaloniaKeyMapper.ToHidUsage(e.Key);
        if (usage != 0)
        {
            vm.RecordMacroEvent(MacroEventKind.KeyDown, usage);
            e.Handled = true;
        }
    }

    private void OnMacroRecordKeyUp(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsRecordingMacro) return;
        byte usage = AvaloniaKeyMapper.ToHidUsage(e.Key);
        if (usage != 0)
        {
            vm.RecordMacroEvent(MacroEventKind.KeyUp, usage);
            e.Handled = true;
        }
    }

    private void OnMacroRecordPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsRecordingMacro) return;
        var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        var btn = MapPointerKind(kind);
        if (btn.HasValue)
        {
            vm.RecordMacroEvent(MacroEventKind.MouseDown, (ushort)btn.Value);
            e.Handled = true;
        }
    }

    private void OnMacroRecordPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsRecordingMacro) return;
        var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        var btn = MapPointerKind(kind);
        if (btn.HasValue)
        {
            vm.RecordMacroEvent(MacroEventKind.MouseUp, (ushort)btn.Value);
            e.Handled = true;
        }
    }

    private static MacroMouseButton? MapPointerKind(PointerUpdateKind kind) => kind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => MacroMouseButton.Left,
        PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => MacroMouseButton.Right,
        PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => MacroMouseButton.Middle,
        PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton1Released => MacroMouseButton.Back,
        PointerUpdateKind.XButton2Pressed or PointerUpdateKind.XButton2Released => MacroMouseButton.Forward,
        _ => null
    };
}
