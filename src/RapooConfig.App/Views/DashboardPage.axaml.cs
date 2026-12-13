using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FluentAvalonia.UI.Controls;
using RapooConfig.App.ViewModels;

namespace RapooConfig.App.Views;

public partial class DashboardPage : UserControl
{
    public DashboardPage()
    {
        InitializeComponent();
    }

    private async void OnFactoryResetClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        var dialog = new ContentDialog
        {
            Title = vm.L["FactoryResetConfirmTitle"],
            Content = vm.L["FactoryResetConfirmBody"],
            PrimaryButtonText = vm.L["Confirm"],
            CloseButtonText = vm.L["Cancel"],
            DefaultButton = ContentDialogButton.Close
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            await vm.RestoreFactoryDefaultsConfirmedAsync();
        }
    }

    private async void OnExportProfileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var json = vm.ExportSelectedProfile();
        if (json is null) return;

        var top = TopLevel.GetTopLevel(this);
        if (top is null) return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Rapoo Profile",
            SuggestedFileName = $"{vm.SelectedProfile?.Name ?? "profile"}.json",
            DefaultExtension = "json"
        });
        if (file is null) return;

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(json);
    }

    private async void OnImportProfileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top is null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Rapoo Profile",
            AllowMultiple = false
        });
        if (files.Count == 0) return;

        await using var stream = await files[0].OpenReadAsync();
        using var reader = new StreamReader(stream);
        var json = await reader.ReadToEndAsync();
        vm.ImportProfileFromJson(json);
    }
}
