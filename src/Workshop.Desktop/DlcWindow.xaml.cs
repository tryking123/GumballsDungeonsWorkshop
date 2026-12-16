using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

/// <summary>管理世界树与地图的导入、备份恢复以及已导入内容的编辑入口。</summary>
public partial class DlcWindow : Window
{
    private sealed class HeroRow(DlcHero hero, bool imported, string scope, bool legacy) : INotifyPropertyChanged
    {
        public DlcHero Hero { get; } = hero;
        public bool Imported { get; } = imported;
        public string EffectScope { get; } = scope;
        public bool Editable => Imported && !legacy;
        public bool Available => !Imported;
        public bool Picked
        {
            get;
            set
            {
                if (Imported || value == field) return;
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Picked)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private string Scope => session?.NeedsUpgrade == true
        ? "检测到旧版名单。点击“预览升级”补齐培养，保留手动改过的属性和技能。也可同时勾选新角色。"
        : "支持跨阵营勾选。导入后可在本地编辑调整队员。请核对每名角色的端游效果，战斗和续局需实测。";
    private readonly string root;
    private string? packagePath;
    private DlcSession? session;
    private DlcPreview? pending;
    private HeroRow[] rows = [];
    private HeroRow[] matches = [];
    private HeroRow[] page = [];

    public DlcWindow(string root)
    {
        this.root = root;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        foreach (string camp in DlcHero.Camps)
            CampTabs.Items.Add(new TabItem { Header = camp });
        CampTabs.SelectedIndex = 0;
    }

    private async void Start(object sender, RoutedEventArgs e) => await ReadCurrent();

    private Task ReadCurrent(string? result = null) => ShowingMaps ? ReadMaps(result) : ReadPackage(result);

    private void CheckClose(object? sender, CancelEventArgs e) => e.Cancel = !Surface.IsEnabled;

    private void SetBusy(string? message = null)
    {
        Surface.IsEnabled = message == null;
        Busy.Visibility = message == null ? Visibility.Hidden : Visibility.Visible;
        if (message != null) Status.Text = message;
    }

    private async void Choose(object sender, RoutedEventArgs e)
    {
        if (ShowingMaps)
        {
            var menu = new ContextMenu { PlacementTarget = ChoosePackage, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            var package = new MenuItem { Header = "选择地图.dlc" };
            package.Click += async (_, _) =>
            {
                var file = new OpenFileDialog { Title = "选择地图数据包", Filter = "地图数据包 (*.dlc)|*.dlc" };
                if (file.ShowDialog(this) == true) await ReadMaps(selected: file.FileName);
            };
            var folder = new MenuItem { Header = "选择 M143679 解包目录" };
            folder.Click += async (_, _) =>
            {
                var directory = new OpenFolderDialog { Title = "选择 M143679 解包目录（含 src/game）" };
                if (directory.ShowDialog(this) == true) await ReadMaps(selected: directory.FolderName);
            };
            menu.Items.Add(package);
            menu.Items.Add(folder);
            menu.IsOpen = true;
            return;
        }
        var dialog = new OpenFileDialog { Title = "选择世界树数据包", Filter = "世界树数据包 (*.dlc)|*.dlc" };
        if (dialog.ShowDialog(this) != true) return;
        packagePath = dialog.FileName;
        await ReadPackage();
    }

    private async void Reload(object sender, RoutedEventArgs e) => await ReadCurrent();

    private void OpenLogs(object sender, RoutedEventArgs e) =>
        new LogWindow { Owner = this }.ShowDialog();

    private async Task ReadPackage(string? result = null)
    {
        SetBusy("正在核对本地数据包和端游配置…");
        var focused = (Heroes.SelectedItem as HeroRow)?.Hero.Id;
        var picked = rows.Where(r => r.Picked).Select(r => r.Hero.Id).ToHashSet();
        try
        {
            var (current, backups, missing) = await Task.Run(() =>
            {
                var opened = DlcSession.Open(root, packagePath);
                return (opened, opened.Backups, opened.MissingImages);
            });
            if (session?.PackagePath != current.PackagePath) picked.Clear();
            session = current;
            packagePath = current.PackagePath;
            Package.Text = packagePath;
            Totals.Text = $"世界树  ·  共 {current.Heroes.Count} 名，已导入 {current.Imported.Count} 名";
            rows = current.Heroes.Select(h => new HeroRow(h, current.Imported.Contains(h.Id), current.EffectScope(h), current.NeedsUpgrade)
                { Picked = picked.Contains(h.Id) }).ToArray();
            NoPackage.Visibility = Visibility.Collapsed;
            Browser.Visibility = Visibility.Visible;
            Browser.IsEnabled = true;
            Backups.ItemsSource = backups;
            Backups.SelectedIndex = backups.Count > 0 ? 0 : -1;
            RestoreButton.IsEnabled = Backups.IsEnabled = backups.Count > 0;
            NoBackups.Visibility = backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RepairButton.Visibility = missing > 0 ? Visibility.Visible : Visibility.Collapsed;
            RepairButton.Content = $"修复图片 ({missing})";
            UpdateMatches(focused);
            Status.Text = result ?? Scope;
        }
        catch (Exception ex)
        {
            session = null;
            rows = matches = page = [];
            Heroes.ItemsSource = Backups.ItemsSource = null;
            RestoreButton.IsEnabled = Backups.IsEnabled = Browser.IsEnabled = false;
            Browser.Visibility = RepairButton.Visibility = Visibility.Collapsed;
            NoPackage.Visibility = NoBackups.Visibility = Visibility.Visible;
            Totals.Text = "";
            Package.Text = packagePath ?? "未载入世界树数据包";
            LoadError.Text = ex.Message;
            UpdatePicks();
            Status.Text = result ?? "读取失败，请检查上方提示。";
        }
        finally { SetBusy(); }
    }

    private void Filter(object sender, TextChangedEventArgs e)
    {
        if (session != null) UpdateMatches((Heroes.SelectedItem as HeroRow)?.Hero.Id);
    }

    private void ClearSearch(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Search.Focus();
    }

    private void UpdateMatches(int? focused)
    {
        matches = rows.Where(r => r.Hero.Matches(Search.Text)).ToArray();
        int first = -1;
        for (int i = 0; i < CampTabs.Items.Count; i++)
        {
            string camp = DlcHero.Camps[i];
            int count = matches.Count(r => r.Hero.Camp == camp);
            ((TabItem)CampTabs.Items[i]).Header = $"{camp}  {count}";
            if (count > 0 && first < 0) first = i;
        }
        // 跨阵营搜索时自动定位到有结果的页签，手动切换页签则保留用户的选择。
        if (first >= 0 && !matches.Any(r => r.Hero.Camp == DlcHero.Camps[CampTabs.SelectedIndex]))
            CampTabs.SelectedIndex = first;
        else
            ShowPage(focused);
    }

    private void SwitchCamp(object sender, SelectionChangedEventArgs e)
    {
        if (session != null && CampTabs.SelectedIndex >= 0) ShowPage(null);
    }

    private void ShowPage(int? focused)
    {
        string camp = DlcHero.Camps[CampTabs.SelectedIndex];
        page = matches.Where(r => r.Hero.Camp == camp).ToArray();
        Heroes.ItemsSource = page;
        Heroes.SelectedItem = page.FirstOrDefault(r => r.Hero.Id == focused) ?? page.FirstOrDefault();
        if (Heroes.SelectedItem != null) Heroes.ScrollIntoView(Heroes.SelectedItem);
        EmptyList.Visibility = page.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyList.Text = matches.Length == 0 ? "没有匹配结果，请更换关键词" : "当前阵营没有匹配结果";
        UpdatePicks();
    }

    private void SelectHero(object sender, SelectionChangedEventArgs e)
    {
        Details.DataContext = Heroes.SelectedItem;
        Details.Visibility = Heroes.SelectedItem != null ? Visibility.Visible : Visibility.Collapsed;
        Prompt.Visibility = Heroes.SelectedItem == null ? Visibility.Visible : Visibility.Collapsed;
        Details.ScrollToTop();
    }

    private void PickHero(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: HeroRow row }) Heroes.SelectedItem = row;
        UpdatePicks();
    }

    private void PickPage(object sender, RoutedEventArgs e)
    {
        bool pick = page.Any(r => r.Available && !r.Picked);
        foreach (var row in page) row.Picked = pick;
        UpdatePicks();
    }

    private void ClearPicks(object sender, RoutedEventArgs e)
    {
        if (ShowingMaps)
        {
            foreach (var row in mapRows) row.Picked = false;
            UpdateMapPicks();
            return;
        }
        foreach (var row in rows) row.Picked = false;
        UpdatePicks();
    }

    private void UpdatePicks()
    {
        int selected = rows.Count(r => r.Picked);
        PageCount.Text = $"当前 {page.Length} 名  ·  已勾选 {page.Count(r => r.Picked)} 名";
        SelectPage.IsEnabled = page.Any(r => r.Available);
        SelectPage.Content = SelectPage.IsEnabled && !page.Any(r => r.Available && !r.Picked)
            ? "取消当前全选" : "全选当前结果";
        var upgrade = session?.NeedsUpgrade == true;
        ImportButton.Content = upgrade ? (selected > 0 ? $"升级并导入 ({selected})" : "预览升级") : $"预览导入 ({selected})";
        ImportButton.IsEnabled = selected > 0 || upgrade;
        ClearSelected.IsEnabled = selected > 0;
    }

    private async void PreviewImport(object sender, RoutedEventArgs e)
    {
        if (ShowingMaps)
        {
            if (mapSession == null) return;
            var selected = mapRows.Where(r => r.Picked).Select(r => r.Info.Id).ToArray();
            await ReviewChange($"导入 {selected.Length} 张地图", () => mapSession.Preview(selected));
            return;
        }
        int[] ids = rows.Where(r => r.Picked).Select(r => r.Hero.Id).ToArray();
        if (session?.NeedsUpgrade == true) await Preview("升级世界树名单", s => s.Preview(ids));
        else if (ids.Length > 0) await Preview($"导入 {ids.Length} 名冈布奥", s => s.Preview(ids));
    }

    private async void EditHero(object sender, RoutedEventArgs e)
    {
        if (Heroes.SelectedItem is not HeroRow { Editable: true } row || session == null) return;
        new EditorWindow(root, "talent_pos", session.PackagePath, $"{row.Hero.Name}  ·  DLC {row.Hero.Id}")
            { Owner = this }.ShowDialog();
        await ReadPackage();
    }

    private async void PreviewRestore(object sender, RoutedEventArgs e)
    {
        if (Backups.SelectedItem is not LocalBackup backup) return;
        if (ShowingMaps && mapSession != null)
            await ReviewChange("恢复地图备份", () => mapSession.PreviewRestore(backup));
        else await Preview("恢复世界树备份", s => s.PreviewRestore(backup));
    }

    private async void PreviewRepair(object sender, RoutedEventArgs e)
    {
        if (ShowingMaps) await ReviewChange("恢复迷宫原表", () => DlcMapSession.PreviewReset(root));
        else await Preview("修复图片", s => s.PreviewRepair());
    }

    private async void PreviewReset(object sender, RoutedEventArgs e) =>
        await ReviewChange("恢复端游原表", () => DlcSession.PreviewReset(root));

    private Task Preview(string operation, Func<DlcSession, DlcPreview> prepare) =>
        session is { } current ? ReviewChange(operation, () => prepare(current)) : Task.CompletedTask;

    private async Task ReviewChange(string operation, Func<DlcPreview> prepare)
    {
        SetBusy("正在生成变更预览…");
        try
        {
            pending = await Task.Run(prepare);
            Summary.Text = pending.Summary;
            Summary.ScrollToHome();
            ReviewTitle.Text = operation;
            ConfirmButton.Content = "确认" + operation;
            Consent.IsChecked = false;
            Catalog.Visibility = Visibility.Collapsed;
            Review.Visibility = Visibility.Visible;
            Status.Text = "请在写入前核对目标和变更范围。";
        }
        catch (Exception ex) { Status.Text = $"无法预览。{ex.Message}"; }
        finally { SetBusy(); }
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        pending = null;
        Summary.Clear();
        Review.Visibility = Visibility.Collapsed;
        Catalog.Visibility = Visibility.Visible;
        Status.Text = ShowingMaps ? MapScope : Scope;
    }

    private async void Commit(object sender, RoutedEventArgs e)
    {
        if (pending is not { } preview || Consent.IsChecked != true) return;
        SetBusy("正在写入并复核变更…");
        string result;
        try
        {
            string backup = await Task.Run(preview.Apply);
            result = $"{ReviewTitle.Text}完成。写入前备份位于 {backup}";
        }
        catch (Exception ex) { result = $"操作未完成。{ex.Message}"; }
        Back(sender, e);
        await ReadCurrent(result);
    }
}
