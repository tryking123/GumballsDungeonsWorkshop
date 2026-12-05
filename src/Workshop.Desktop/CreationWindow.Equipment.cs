using System.Windows;
using Microsoft.Win32;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class CreationWindow
{
    private string equipmentIcon = "";

    private void NewHeartsteel(object sender, RoutedEventArgs e)
    {
        if (ForSkillPicker || !CanDiscard()) return;
        try { ShowDraft(ItemLibrary.Heartsteel()); }
        catch (Exception ex) { Report(ex); }
    }

    private void SelectEquipmentIcon(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "装备图标 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            ShowEquipmentIcon(StackIcon.Load(dialog.FileName, round: false));
            RefreshPreview();
        }
        catch (Exception ex) { Report(ex); }
    }

    private void ClearEquipmentIcon(object sender, RoutedEventArgs e)
    {
        ShowEquipmentIcon("");
        RefreshPreview();
    }

    private void ShowEquipmentIcon(string icon)
    {
        equipmentIcon = icon;
        EquipmentIconPreview.Source = StackIcon.Preview(icon);
        EquipmentIconPreview.Visibility = icon.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
