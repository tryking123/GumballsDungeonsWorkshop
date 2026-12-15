using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class DlcWindow
{
    private const string MapScope = "只开放无尽。后五图需本机 M143679 数据，使用端游场景和改编机制，未移植剧情及全部专用建筑。通关第 100 层须走出该层，每局计一次。";
    private bool ShowingMaps => DlcKind.SelectedIndex == 1;
    private DlcMapSession? mapSession;
    private string? mobileDirectory;
    private MapRow[] mapRows = [];

    private sealed class MapRow(DlcMapInfo info) : INotifyPropertyChanged
    {
        public DlcMapInfo Info => info;
        public bool Picked
        {
            get;
            set
            {
                if (!info.Selectable || field == value) return;
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Picked)));
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private async void SwitchKind(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        MapBrowser.Visibility = ShowingMaps ? Visibility.Visible : Visibility.Collapsed;
        ChoosePackage.Content = ShowingMaps ? "选择地图数据 ▾" : "选择数据包";
        Browser.Visibility = RepairButton.Visibility = NoPackage.Visibility = Visibility.Collapsed;
        await ReadCurrent();
    }

    private async Task ReadMaps(string? result = null, string? selected = null)
    {
        SetBusy("正在核对地图、怪物、首领与 DP…");
        int? focus = (MapList.SelectedItem as MapRow)?.Info.Id;
        var picked = mapRows.Where(row => row.Picked).Select(row => row.Info.Id).ToHashSet();
        try
        {
            var (current, backups) = await Task.Run(() =>
            {
                var opened = DlcMapSession.Open(root, selected ?? mobileDirectory);
                return (opened, opened.Backups);
            });
            RepairButton.Visibility = Visibility.Collapsed;
            mobileDirectory = selected ?? mobileDirectory;
            mapSession = current;
            mapRows = current.Maps.Select(m => new MapRow(m) { Picked = picked.Contains(m.Id) }).ToArray();
            Totals.Text = $"地图  ·  共 {mapRows.Length} 张，已导入 {current.Imported.Count} 张";
            Package.Text = mobileDirectory ?? (mapRows.Any(m => !m.Info.Available)
                ? "端游内置 4 张。其余地图请选择地图.dlc 或 M143679 解包目录。" : "已核对当前安装和地图数据，选择地图查看适配说明。");
            Backups.ItemsSource = backups;
            Backups.SelectedIndex = backups.Count > 0 ? 0 : -1;
            RestoreButton.IsEnabled = Backups.IsEnabled = backups.Count > 0;
            NoBackups.Visibility = backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowMaps(focus);
            Status.Text = result ?? MapScope;
        }
        catch (Exception error)
        {
            if (selected != null && mapSession != null)
            {
                Status.Text = error.Message;
                return;
            }
            mobileDirectory = null;
            mapSession = null;
            mapRows = [];
            Backups.ItemsSource = null;
            Backups.IsEnabled = RestoreButton.IsEnabled = false;
            NoBackups.Visibility = Visibility.Visible;
            RepairButton.Content = "预览恢复原表";
            RepairButton.Visibility = Visibility.Visible;
            Totals.Text = "地图";
            Package.Text = "";
            ShowMaps(null);
            MapPrompt.Text = error.Message;
            Status.Text = result ?? "读取失败，请核对游戏版本或重新选择手游目录。";
        }
        finally { SetBusy(); }
    }

    private void FilterMaps(object sender, TextChangedEventArgs e) => ShowMaps(null);

    private void ShowMaps(int? focus)
    {
        var rows = mapRows.Where(r => r.Info.Matches(MapSearch.Text)).ToArray();
        MapPrompt.Text = rows.Length == 0 ? "没有匹配的地图" : "";
        MapList.ItemsSource = rows;
        MapList.SelectedItem = rows.FirstOrDefault(r => r.Info.Id == focus) ?? rows.FirstOrDefault();
        UpdateMapPicks();
    }

    private void SelectMap(object sender, SelectionChangedEventArgs e)
    {
        MapDetails.DataContext = (MapList.SelectedItem as MapRow)?.Info;
        MapDetails.Visibility = MapDetails.DataContext == null ? Visibility.Collapsed : Visibility.Visible;
        MapDetails.ScrollToTop();
    }

    private void PickMap(object sender, RoutedEventArgs e)
    {
        MapList.SelectedItem = ((CheckBox)sender).DataContext;
        UpdateMapPicks();
    }

    private void PickMapPage(object sender, RoutedEventArgs e)
    {
        var available = MapList.Items.Cast<MapRow>().Where(m => m.Info.Selectable).ToArray();
        bool selected = available.Any(m => !m.Picked);
        foreach (var row in available) row.Picked = selected;
        UpdateMapPicks();
    }

    private void UpdateMapPicks()
    {
        var available = MapList.Items.Cast<MapRow>().Where(m => m.Info.Selectable).ToArray();
        PickMaps.IsEnabled = available.Length > 0;
        PickMaps.Content = available.Length > 0 && available.All(m => m.Picked) ? "取消当前全选" : "全选当前可导入地图";
        int count = mapRows.Count(m => m.Picked);
        ImportButton.Content = $"预览导入 ({count})";
        ClearSelected.IsEnabled = ImportButton.IsEnabled = count > 0;
    }

    private async void EditMap(object sender, RoutedEventArgs e)
    {
        if (MapList.SelectedItem is not MapRow { Info.Imported: true } row) return;
        new EditorWindow(root, "dungeon", null, row.Info.Title) { Owner = this }.ShowDialog();
        await ReadMaps();
    }
}
