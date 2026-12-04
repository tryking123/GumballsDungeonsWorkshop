using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class EditorWindow : Window
{
    private enum View { All, Sales, Bosses, Monsters }
    private sealed record Source(string Name, string Key, View Scope = View.All);

    private readonly string root;
    private readonly string initial;
    private Source? active;
    private EditSession? session;
    private IReadOnlyList<EditEntry> visibleEntries = [];
    private EditField? picking;
    private PendingEdit? pending;

    public EditorWindow(string root, string initial)
    {
        this.root = root;
        this.initial = initial;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }

    private void Start(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        ListSources(initial == "save");
    }

    private void ListSources(bool save)
    {
        var sources = new List<Source>
        {
            new("冈布奥 · 属性与技能", "pet"),
            new("技能 · 天赋与效果", "skill"),
            new("阵营 · 调整归属", "camp"),
            new("道具 · 使用效果", "property"),
            new("道具 · 物品买卖价格", "item"),
            new("道具 · 装备属性", "equip"),
            new("道具 · 证书累计加成", "pet_certificate"),
            new("道具 · 喂食效果", "pet_food"),
            new("地图 Boss · 属性、技能与掉落", "monster", View.Bosses),
            new("地图怪物 · 成长、技能与掉落", "monster", View.Monsters),
            new("出售收益 · 金币与钻石", "item", View.Sales)
        };
        int saveIndex = sources.Count;
        try
        {
            sources.AddRange(LocalFiles.Saves().Select(id =>
                new Source("本地存档 · 尾号 " + id[^Math.Min(id.Length, 4)..], id)));
        }
        catch (Exception ex) { MessageBox.Show(this, "无法列出角色存档。\n" + ex.Message); }
        if (sources.Count == saveIndex) sources.Add(new("本地存档 · 未找到", ""));
        Sources.ItemsSource = sources;
        Sources.SelectedIndex = save ? saveIndex : 0;
    }

    private bool CanDiscard() => session?.Table?.Changed != true ||
        MessageBox.Show(this, "放弃当前表所有未写入的修改？", "未保存的草稿",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void CheckClose(object? sender, CancelEventArgs e) =>
        e.Cancel = !Surface.IsEnabled || !CanDiscard();

    private async void Switch(object sender, SelectionChangedEventArgs e)
    {
        if (Sources.SelectedItem is not Source next || active == next) return;
        if (!CanDiscard()) { Sources.SelectedItem = active; return; }
        active = next;
        await Run("正在读取…", () => LoadFile());
    }

    private async void Reload(object sender, RoutedEventArgs e)
    {
        if (!CanDiscard()) return;
        if (active?.Key == "")
        {
            active = null;
            ListSources(true);
            return;
        }
        await Run("正在重新读取…", () => LoadFile(true));
    }

    private async Task LoadFile(bool keepSelection = false)
    {
        var previous = keepSelection ? (Entries.SelectedItem as EditEntry)?.Title : null;
        session = null;
        visibleEntries = [];
        Entries.ItemsSource = null;
        History.Visibility = SaveCard.Visibility = TableCard.Visibility = Visibility.Collapsed;
        Target.Text = "";
        if (!keepSelection) Search.Clear();
        string key = active!.Key;
        if (key == "")
        {
            Status.Text = "未发现本账号的本地角色档。请先在游戏中保存进度，退出后重新读取。";
            return;
        }
        var current = await Task.Run(() => new EditSession(root, key));
        Target.Text = current.Files.Target;
        session = current;
        History.Visibility = Visibility.Visible;
        RefreshBackups();
        if (current.ParseError != null)
        {
            Status.Text = $"停止编辑  ·  {current.ParseError} 可尝试恢复已验证的备份。";
            return;
        }
        if (current.IsSave)
        {
            SaveCard.Visibility = Visibility.Visible;
            LabelBox.Text = "进度快照";
            Info.Text = current.Fingerprint + "\n" + current.Files.HistoryNotice();
        }
        else
        {
            var entries = current.Table!.Entries;
            visibleEntries = active.Scope switch
            {
                View.Sales => entries
                    .Select(e => e with { Fields = e.Fields.Where(f => f.Label is "单件金币" or "单件钻石").ToArray() })
                    .Where(e => e.Fields.Count > 0).ToArray(),
                View.Bosses => entries.Where(e => e.IsBoss).ToArray(),
                View.Monsters => entries.Where(e => !e.IsBoss).ToArray(),
                _ => entries
            };
            TableCard.Visibility = Visibility.Visible;
            ShowMatches(previous);
        }
        Status.Text = "构建 25202915  ·  写入前请退出游戏和 Steam。配置效果需在游戏中确认。";
    }

    private void RefreshBackups()
    {
        Restore.IsEnabled = false;
        Backups.ItemsSource = null;
        var list = session!.Files.Backups();
        Backups.ItemsSource = list;
        Restore.IsEnabled = list.Count > 0;
        Backups.SelectedIndex = list.Count > 0 ? 0 : -1;
    }

    private void ShowMatches(string? previous)
    {
        if (session?.Table == null) return;
        string query = Search.Text.Trim();
        var rows = visibleEntries.Where(e => (EditableOnly.IsChecked != true || e.Fields.Count > 0)
            && e.Matches(query)).ToArray();
        Count.Text = $"{rows.Length:N0} / {visibleEntries.Count:N0} 项";
        Entries.ItemsSource = rows;
        Entries.SelectedItem = rows.FirstOrDefault(e => e.Title == previous) ?? rows.FirstOrDefault();
        if (Entries.SelectedItem != null) Entries.ScrollIntoView(Entries.SelectedItem);
    }

    private void Filter(object sender, RoutedEventArgs e) => ShowMatches(null);
    private void SelectEntry(object sender, SelectionChangedEventArgs e)
    {
        Details?.ScrollToTop();
        if (CopyLevels != null) CopyLevels.Visibility =
            Entries.SelectedItem is EditEntry { LevelGroup: not null, Fields.Count: > 0 }
                ? Visibility.Visible : Visibility.Collapsed;
        if (FieldGroups == null) return;
        var previous = FieldGroups.SelectedItem as string;
        var groups = (Entries.SelectedItem as EditEntry)?.Fields.Select(f => f.Group)
            .Where(g => g.Length != 0).Distinct().ToList() ?? [];
        FieldGroups.Visibility = groups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        groups.Insert(0, "全部字段");
        FieldGroups.ItemsSource = groups;
        FieldGroups.SelectedItem = previous != null && groups.Contains(previous) ? previous : groups[0];
        SelectGroup(sender, e);
    }

    private void SelectGroup(object sender, SelectionChangedEventArgs e)
    {
        if (FieldList == null) return;
        var fields = (Entries.SelectedItem as EditEntry)?.Fields;
        FieldList.ItemsSource = FieldGroups.SelectedIndex > 0
            ? fields?.Where(f => f.Group == (string)FieldGroups.SelectedItem).ToArray() : fields;
        Details.ScrollToTop();
    }

    private void CopyDraft(object sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is not EditEntry entry || session?.Table == null) return;
        try
        {
            int count = session.Table.CopyToOtherLevels(entry);
            Status.Text = $"已将修改的字段复制到另外 {count} 个等级的草稿。请在预览中核对。";
        }
        catch (InvalidOperationException ex) { Status.Text = ex.Message; }
    }

    private void ResetField(object sender, RoutedEventArgs e)
    {
        var field = (EditField)((Button)sender).DataContext;
        field.Value = field.Original;
    }

    private void Pick(object sender, RoutedEventArgs e)
    {
        picking = (EditField)((Button)sender).DataContext;
        PickTitle.Text = picking.Label + "  ·  按名称或编号筛选";
        Editor.Visibility = Visibility.Collapsed;
        Picker.Visibility = Visibility.Visible;
        OptionQuery.Clear();
        Options.ItemsSource = picking.Options;
        Options.SelectedItem = picking.Value;
        if (Options.SelectedItem != null) Options.ScrollIntoView(Options.SelectedItem);
        OptionQuery.Focus();
    }

    private void FilterOptions(object sender, TextChangedEventArgs e)
    {
        if (picking == null) return;
        Options.ItemsSource = picking.Options!.Where(o =>
            o.Contains(OptionQuery.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        Options.SelectedIndex = Options.Items.Count > 0 ? 0 : -1;
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        if (Options.SelectedItem is not string selected) return;
        picking!.Value = selected;
        Back(sender, e);
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        pending = null;
        picking = null;
        Options.ItemsSource = null;
        Picker.Visibility = Review.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        Status.Text = "写入前请退出游戏和 Steam。";
    }

    private async void TakeSnapshot(object sender, RoutedEventArgs e)
    {
        string label = LabelBox.Text.Trim();
        await Run("正在校验快照…", async () =>
        {
            var path = await Task.Run(() => session!.Snapshot(label));
            RefreshBackups();
            Status.Text = "快照已保存到 " + path;
        });
    }

    private async void Prepare(object sender, RoutedEventArgs e) => await Preview(null);

    private async void RestoreBackup(object sender, RoutedEventArgs e)
    {
        if (Backups.SelectedItem is LocalBackup b) await Preview(b);
    }

    private Task Preview(LocalBackup? backup) => Run("正在核对改动…", async () =>
    {
        var current = session!;
        if (backup != null && current.Table?.Changed == true)
            throw new InvalidOperationException("请先写入草稿，或重新读取以放弃修改，再恢复备份。");
        pending = await Task.Run(() => current.Preview(backup));
        Diff.Text = pending.Summary;
        Diff.ScrollToHome();
        Consent.IsChecked = false;
        Consent.Content = current.IsSave
            ? "我确认这是自己的账号，已关闭本游戏云同步并退出 Steam，同意替换当前角色档。"
            : "我已退出游戏和 Steam，确认修改此安装目录内所有角色共用的配置。";
        Editor.Visibility = Visibility.Collapsed;
        Review.Visibility = Visibility.Visible;
        Status.Text = "写入前会备份当前文件。恢复配置不会撤销已经结算的交易或角色进度。";
    });

    private async void Commit(object sender, RoutedEventArgs e)
    {
        if (Consent.IsChecked != true || pending == null) return;
        await Run("正在备份并校验写入结果…", async () =>
        {
            Consent.IsChecked = false;
            string path;
            try { path = await Task.Run(pending.Apply); }
            catch
            {
                Back(sender, e);
                // 保留草稿及原始异常。若原件已变化，必须重新读取才能再次写入。
                try { RefreshBackups(); }
                catch { Restore.IsEnabled = false; }
                throw;
            }
            Back(sender, e);
            try { await LoadFile(true); }
            catch (Exception ex) { throw new InvalidOperationException($"写入已完成，重新读取失败。备份在 {path}\n{ex.Message}", ex); }
            Status.Text = $"已写入并复读核对。原件备份在 {path}\n{session?.ParseError}".TrimEnd();
        });
    }

    private async Task Run(string message, Func<Task> work)
    {
        Surface.IsEnabled = false;
        Status.Text = message;
        try { await work(); }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "本地编辑", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { Surface.IsEnabled = true; }
    }
}
