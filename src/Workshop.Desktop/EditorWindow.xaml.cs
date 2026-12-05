using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class EditorWindow : Window
{
    private enum View { All, Bosses, Monsters }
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
        // 在主窗口样式加载后给候选项整行挂上提示。列表回收控件时按当前选项重新读取。
        var optionStyle = new Style(typeof(ListBoxItem), TryFindResource(typeof(ListBoxItem)) as Style);
        optionStyle.Setters.Add(new Setter(ToolTipProperty, ""));
        optionStyle.Setters.Add(new Setter(ToolTipService.InitialShowDelayProperty, 250));
        optionStyle.Setters.Add(new Setter(ToolTipService.ShowDurationProperty, 60000));
        optionStyle.Setters.Add(new EventSetter(ToolTipOpeningEvent, new ToolTipEventHandler(ShowOptionHint)));
        Options.ItemContainerStyle = optionStyle;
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
            new("道具 · 装备属性", "equip"),
            new("装备 · 套装属性", "suit"),
            new("地图 Boss · 属性、技能与掉落", "monster", View.Bosses),
            new("地图怪物 · 成长、技能与掉落", "monster", View.Monsters)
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

    private void CheckClose(object? sender, CancelEventArgs e)
    {
        // 参数键平时在失焦后改名，直接关窗时也要计入未保存草稿。
        if (Keyboard.FocusedElement is TextBox { DataContext: TextParameter } input)
            input.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        e.Cancel = !Surface.IsEnabled || !CanDiscard();
    }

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
        var rows = visibleEntries.Where(e => (EditableOnly.IsChecked != true || e.Fields.Count > 0 || e.SkillText != null)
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
            Entries.SelectedItem is EditEntry { LevelGroup: not null } entry && (entry.Fields.Count > 0 || entry.SkillText != null)
                ? Visibility.Visible : Visibility.Collapsed;
        if (FieldGroups == null) return;
        UpdateRoleScope();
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
        field.Value = field.ResetValue;
        if (field.Label == "专属技能") UpdateRoleScope();
    }

    private void AddParameter(object sender, RoutedEventArgs e)
    {
        var description = (SkillText)GameDescription.DataContext;
        if (description.Parameters.Count >= 64)
        {
            Status.Text = "每条描述最多可添加 64 个参数。";
            return;
        }
        InsertToken(description.AddParameter().Token);
    }

    private void InsertParameter(object sender, RoutedEventArgs e) =>
        InsertToken(((TextParameter)((Button)sender).DataContext).Token);

    private void ShowReferences(object sender, RoutedEventArgs e)
    {
        if (GameDescription.DataContext is not SkillText draft) return;
        var menu = BuildReferenceMenu(draft);
        menu.PlacementTarget = (Button)sender;
        menu.IsOpen = true;
    }

    private ContextMenu BuildReferenceMenu(SkillText draft)
    {
        var menu = new ContextMenu { Placement = PlacementMode.Bottom };
        foreach (var reference in draft.GetReferences())
        {
            var item = new MenuItem { Header = $"{reference.Token}   {reference.Label}" };
            item.Click += (_, _) => InsertToken(reference.Token);
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0)
            menu.Items.Add(new MenuItem { Header = "当前没有可引用的效果", IsEnabled = false });
        return menu;
    }

    private void ConfirmKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        e.Handled = true;
    }

    private void InsertToken(string token)
    {
        int start = GameDescription.SelectionStart;
        GameDescription.Focus();
        GameDescription.SelectedText = token;
        GameDescription.Select(start + token.Length, 0);
    }

    private void RemoveParameter(object sender, RoutedEventArgs e) =>
        ((SkillText)GameDescription.DataContext).RemoveParameter((TextParameter)((Button)sender).DataContext);

    private void ResetSkillText(object sender, RoutedEventArgs e) =>
        ((SkillText)GameDescription.DataContext).Reset();

    private void EditNote(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        NotePopup.PlacementTarget = button;
        NotePopup.DataContext = button.DataContext;
        NotePopup.IsOpen = true;
    }

    private void FocusNote(object? sender, EventArgs e) => NoteInput.Focus();

    private void CloseNote(object sender, RoutedEventArgs e) => NotePopup.IsOpen = false;

    private void ClearNoteTarget(object? sender, EventArgs e)
    {
        NotePopup.DataContext = null;
        NotePopup.PlacementTarget = null;
    }

    private void NoteKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        NotePopup.IsOpen = false;
        e.Handled = true;
    }

    private bool PickingSkill => active?.Key == "pet" && picking?.Label == "专属技能";
    private string SlashLocation(bool installed) => installed && session!.NeedsRuntimeUpgrade
        ? "该版本的连斩可能延迟显示击杀结果。请在“自定义技能与道具”中点“预览修复旧版技能”。"
        : "连斩入口  ·  迷宫右上角或魔法书 → 特殊";

    private string SkillScope(EditField field, string option)
    {
        if (!session!.CustomSkills.Contains(option)) return "游戏技能";
        string scope = session.IsBoundSkill(field, option) ? "按冈布奥绑定" : "按技能编号全局挂载";
        return scope + (session.SkillIcons(option).Active.Length > 0 ? "  ·  含连斩" : "  ·  无连斩");
    }

    private void UpdateRoleScope()
    {
        RoleScope.Visibility = Visibility.Collapsed;
        if (active?.Key != "pet" || session == null || Entries.SelectedItem is not EditEntry role) return;
        var field = role.Fields.FirstOrDefault(f => f.Label == "专属技能");
        if (field == null || !session.CustomSkills.Contains(field.Value)) return;
        RoleScope.Visibility = Visibility.Visible;
        RoleScope.Text = $"专属技能  ·  {(field.Changed ? "未写入草稿" : "当前配置")}  ·  {SkillScope(field, field.Value)}\n"
            + "需由该冈布奥出战或加入灵魂链接。" + (session.SkillIcons(field.Value).Active.Length > 0 ? "\n" + SlashLocation(!field.Changed) : "");
    }

    private void Pick(object sender, RoutedEventArgs e)
    {
        picking = (EditField)((Button)sender).DataContext;
        PickTitle.Text = PickingSkill && Entries.SelectedItem is EditEntry owner
            ? owner.Title + "  ·  选择专属技能" : picking.Label + "  ·  按名称或编号筛选";
        SkillFilters.Visibility = PickingSkill ? Visibility.Visible : Visibility.Collapsed;
        if (PickingSkill)
        {
            try { RefreshLibrary(); }
            catch (Exception ex) { LibraryHint.Text = "未能刷新个人技能库。 " + ex.Message; }
            (session!.CustomSkills.Contains(picking.Value) ? CustomSkills : AllSkills).IsChecked = true;
        }
        PickHint.Visibility = picking.OptionHints is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        Editor.Visibility = Visibility.Collapsed;
        Picker.Visibility = Visibility.Visible;
        OptionQuery.Clear();
        ShowOptions(picking.Value);
        OptionQuery.Focus();
    }

    private void RefreshLibrary()
    {
        session!.RefreshCustomSkills();
        LibraryHint.Text = $"当前配置  ·  {picking!.Original}  ·  {SkillScope(picking, picking.Original)}\n"
            + "角色绑定优先于全局挂载。需由已装备的冈布奥出战或加入灵魂链接。选用后先改草稿，确认写入后重启游戏。";
        if (!string.IsNullOrWhiteSpace(session.LibraryNotice)) LibraryHint.Text += "\n" + session.LibraryNotice;
    }

    private void FilterOptions(object sender, RoutedEventArgs e)
    {
        if (picking != null) ShowOptions(Options.SelectedItem as string);
    }

    private void ShowOptions(string? previous)
    {
        if (picking == null) return;
        string search = OptionQuery.Text.Trim();
        var list = picking.Options!.Where(o => o.Contains(search, StringComparison.OrdinalIgnoreCase) &&
            (!PickingSkill || AllSkills.IsChecked == true ||
                session!.CustomSkills.Contains(o) == (CustomSkills.IsChecked == true))).ToArray();
        Options.ItemsSource = list;
        Options.SelectedItem = previous != null && list.Contains(previous) ? previous : list.FirstOrDefault();
        if (Options.SelectedItem != null) Options.ScrollIntoView(Options.SelectedItem);
        UpdateDetail();
        if (PickingSkill) Status.Text = $"找到 {list.Length} 项。按名称或编号搜索，选中后可查看说明。";
    }

    private void OptionChanged(object sender, SelectionChangedEventArgs e) => UpdateDetail();

    private void UpdateDetail()
    {
        ChooseOption.IsEnabled = Options.SelectedItem is string;
        if (!PickingSkill) return;
        OptionDetailScroll.ScrollToTop();
        if (Options.SelectedItem is not string selected)
        {
            PassiveIcon.Visibility = ActiveIcon.Visibility = Visibility.Collapsed;
            Assignment.Visibility = Visibility.Collapsed;
            OptionKind.Text = "没有匹配的技能";
            OptionDetail.Text = "可清空搜索或新建技能。缺图、需要外部 UI 的草稿请先完善再收录。";
            return;
        }
        OptionKind.Text = session!.CustomSkills.Contains(selected) ? "自定义技能" : "游戏技能";
        if (selected == picking!.Value) OptionKind.Text += picking.Changed ? "  ·  当前草稿" : "  ·  当前已选";
        else if (selected == picking.Original) OptionKind.Text += "  ·  修改前";
        var icons = session.SkillIcons(selected);
        Assignment.Visibility = session.CustomSkills.Contains(selected) ? Visibility.Visible : Visibility.Collapsed;
        if (Assignment.Visibility == Visibility.Visible)
        {
            string roles = session.AssignedRoles(selected);
            string caption = selected == picking.Original ? "当前配置" : "选用后";
            Assignment.Text = $"{caption}  ·  {SkillScope(picking, selected)}\n"
                + (roles.Length == 0 ? "尚无冈布奥装备此版本。" : $"已装备（不含草稿）  ·  {roles}")
                + (icons.Active.Length > 0 ? "\n" + SlashLocation(selected == picking.Original) : "");
        }
        PassiveIcon.Source = StackIcon.Preview(icons.Passive);
        ActiveIcon.Source = StackIcon.Preview(icons.Active);
        PassiveIcon.Visibility = PassiveIcon.Source == null ? Visibility.Collapsed : Visibility.Visible;
        ActiveIcon.Visibility = ActiveIcon.Source == null ? Visibility.Collapsed : Visibility.Visible;
        OptionDetail.Text = picking.OptionHints?.GetValueOrDefault(selected) ?? "暂无描述。";
    }

    private void CreateSkill(object sender, RoutedEventArgs e)
    {
        if (!PickingSkill) return;
        var dialog = new CreationWindow(root) { Owner = this, ForSkillPicker = true };
        bool use = dialog.ShowDialog() == true;
        try
        {
            // 即使返回时未选用，玩家也可能已单独保存作品。只刷新候选，保留各角色的草稿。
            RefreshLibrary();
            ShowOptions(Options.SelectedItem as string);
            if (!use || dialog.SelectedSkill == null) return;
            string option = session!.SkillOption(dialog.SelectedSkill);
            if (!picking!.Options!.Contains(option))
                throw new InvalidOperationException("未能在专属技能中找到新作品，请重新打开选择器。");
            ChooseValue(option);
        }
        catch (Exception ex) { Status.Text = "角色草稿未变。 " + ex.Message; }
    }

    private void ShowOptionHint(object sender, ToolTipEventArgs e)
    {
        var owner = (FrameworkElement)sender;
        string? hint = owner.DataContext switch
        {
            EditField field => field.SelectedHint,
            string option => picking?.OptionHints?.GetValueOrDefault(option),
            _ => null
        };
        if (string.IsNullOrWhiteSpace(hint)) { e.Handled = true; return; }
        owner.ToolTip = new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, MaxWidth = 400, Margin = new Thickness(6) };
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        if (Options.SelectedItem is string selected) ChooseValue(selected);
    }

    private void ChooseValue(string selected)
    {
        bool custom = PickingSkill && session!.CustomSkills.Contains(selected);
        picking!.Value = selected;
        if (PickingSkill) UpdateRoleScope();
        Back(this, new());
        if (custom) Status.Text = "已选用自定义专属技能。写入前核对角色和文件，重启游戏后在迷宫中查看效果。";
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
        ReviewTarget.Text = active?.Key == "pet" && backup == null
            ? "本次写入的配置文件见下方明细。自定义专属技能按冈布奥绑定，请重启后在迷宫内核对。"
            : Target.Text;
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
