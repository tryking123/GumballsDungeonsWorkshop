using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class EditorWindow : Window
{
    private enum View { All, Bosses, Monsters, Areas, Dp }
    private sealed record Source(string Name, string Key, View Scope = View.All);
    private static readonly Source[] DlcSources =
    [
        new("冈布奥", "pet"),
        new("地图与机制", "dungeon", View.Areas),
        new("怪物", "monster", View.Monsters),
        new("Boss", "monster", View.Bosses),
        new("DP", "dungeon", View.Dp)
    ];

    private readonly string root;
    private readonly string initial;
    private readonly string? dlcPath;
    private string? focusHero;
    private Source? active;
    private EditSession? session;
    private EditSession? primary;
    private EditSession? extra;
    private bool navigating = true;
    private bool dlcOnly;
    private IReadOnlyList<EditEntry> visibleEntries = [];
    private EditField? picking;
    private IReadOnlyDictionary<string, Creation> itemDrafts = new Dictionary<string, Creation>();
    private PendingEdit? pending;

    public EditorWindow(string root, string initial) : this(root, initial, null, null) { }

    public EditorWindow(string root, string initial, string? dlcPath, string? focusHero)
    {
        this.root = root;
        this.initial = initial;
        this.dlcPath = dlcPath;
        this.focusHero = focusHero;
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
        dlcOnly = initial is "dungeon" or "talent_pos";
        DlcTabs.SelectedIndex = initial == "dungeon" ? 1 : 0;
        SyncNavigation();
        navigating = false;
        SwitchSource();
    }

    private void ListSources(bool save)
    {
        var sources = new List<Source>
        {
            new("冈布奥 · 属性与技能", "pet"),
            new("DLC 冈布奥 · 属性与技能", "talent_pos"),
            new("技能 · 天赋与效果", "skill"),
            new("阵营 · 调整归属", "camp"),
            new("道具 · 使用效果", "property"),
            new("道具 · 装备属性", "equip"),
            new("装备 · 套装属性", "suit"),
            new("地图 Boss · 属性、技能与掉落", "monster", View.Bosses),
            new("地图怪物 · 成长、技能与掉落", "monster", View.Monsters),
            new("地图 · 位置与特殊机制", "dungeon", View.Areas),
            new("地图 · DP 目标与次数", "dungeon", View.Dp)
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
        Sources.SelectedIndex = save ? saveIndex : Math.Max(0, sources.FindIndex(s => s.Key == initial));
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

    private void SyncNavigation()
    {
        Kind.SelectedIndex = dlcOnly ? 1 : 0;
        Sources.Visibility = dlcOnly ? Visibility.Collapsed : Visibility.Visible;
        DlcTabs.Visibility = dlcOnly ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SwitchKind(object sender, SelectionChangedEventArgs e)
    {
        if (navigating || Kind.SelectedIndex < 0 || dlcOnly == (Kind.SelectedIndex == 1)) return;
        navigating = true;
        int i = Array.FindIndex(DlcSources, s => s.Key == active?.Key && s.Scope == active.Scope);
        bool change = i >= 0 || CanDiscard();
        if (change)
        {
            dlcOnly = !dlcOnly;
            if (dlcOnly)
            {
                DlcTabs.SelectedIndex = i < 0 ? 0 : i;
            }
            else Sources.SelectedItem = Sources.Items.Cast<Source>().First(s => s.Key == active!.Key && s.Scope == active.Scope);
        }
        SyncNavigation();
        navigating = false;
        if (change) SwitchSource(confirmed: true);
    }

    private void Switch(object sender, SelectionChangedEventArgs e)
    {
        if (!dlcOnly && !navigating) SwitchSource();
    }

    private void SwitchDlc(object sender, SelectionChangedEventArgs e)
    {
        if (dlcOnly && !navigating) SwitchSource();
    }

    private async void SwitchSource(bool confirmed = false)
    {
        var next = dlcOnly ? DlcSources[DlcTabs.SelectedIndex] : Sources.SelectedItem as Source;
        if (next == null || (!confirmed && next == active)) return;
        if (primary?.Table != null && primary.Key == next.Key)
        {
            var previous = (Entries.SelectedItem as EditEntry)?.Title;
            if (next.Scope != active?.Scope) Search.Clear();
            active = next;
            ShowEntries(primary, previous);
            Status.Text = session?.Table?.Changed == true ? "已保留当前文件的草稿。预览包含该文件所有条目。" : ScopeNotice;
            return;
        }
        if (!confirmed && !CanDiscard())
        {
            if (dlcOnly) DlcTabs.SelectedIndex = Array.IndexOf(DlcSources, active);
            else Sources.SelectedItem = active;
            return;
        }
        Back(this, new());
        active = next;
        await Run("正在读取…", () => LoadFile());
    }

    private async void Reload(object sender, RoutedEventArgs e)
    {
        if (!CanDiscard()) return;
        Back(sender, e);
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
        session = primary = extra = null;
        Details.IsEnabled = true;
        EntryNotice.Visibility = Visibility.Collapsed;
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
        var current = await Task.Run(() => new EditSession(root, key, dlcPath));
        string? warning = null;
        if (key is "monster" or "pet" && current.Table != null)
        {
            // 搜索结果合并展示，提交与恢复始终对应选中条目所属的原表。
            string companion = key == "monster" ? "dungeon" : "talent_pos";
            try
            {
                extra = await Task.Run(() =>
                {
                    if (companion == "talent_pos" && !DlcSession.HasRoster(root)) return null;
                    return new EditSession(root, companion, dlcPath);
                });
                warning = extra?.ParseError;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                warning = ex.Message;
            }
        }
        Target.Text = current.Files.Target;
        primary = session = current;
        History.Visibility = Visibility.Visible;
        RefreshBackups();
        if (current.ParseError != null)
        {
            Status.Text = key == "talent_pos" ? current.ParseError :
                $"停止编辑  ·  {current.ParseError} 可尝试恢复已验证的备份。";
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
            TableCard.Visibility = Visibility.Visible;
            ShowEntries(current, previous ?? focusHero);
            focusHero = null;
        }
        Status.Text = warning != null ? $"未能合并 DLC 条目  ·  {warning}" : ScopeNotice;
    }

    private string ScopeNotice => dlcOnly ? "DLC 仅筛选已导入条目，与全部页面共用配置。恢复会还原当前文件的所有条目。" :
        "构建 25202915  ·  写入前请退出游戏和 Steam。配置效果需在游戏中确认。";

    private void ShowEntries(EditSession current, string? previous)
    {
        var entries = current.Table!.Entries.Concat(extra?.Table?.Entries ?? []);
        if (dlcOnly && current.Key == "pet") entries = extra?.Table?.Entries ?? [];
        if (dlcOnly && current.Key == "monster")
        {
            var imported = extra?.Table?.Entries.SelectMany(e => e.MapIds).ToHashSet() ?? [];
            entries = entries.Where(e => e.MapIds.Any(imported.Contains));
        }
        visibleEntries = active!.Scope switch
        {
            View.Bosses => entries.Where(e => e.Section == MapSection.Enemy && e.IsBoss).ToArray(),
            View.Monsters => entries.Where(e => e.Section == MapSection.Enemy && !e.IsBoss).ToArray(),
            View.Areas => entries.Where(e => e.Section == MapSection.Area).ToArray(),
            View.Dp => entries.Where(e => e.Section == MapSection.Dp).ToArray(),
            _ => entries.ToArray()
        };
        History.Visibility = dlcOnly && visibleEntries.Count == 0 && current.Key != "dungeon"
            ? Visibility.Collapsed : Visibility.Visible;
        ShowMatches(previous);
    }

    private void RefreshBackups()
    {
        Restore.IsEnabled = false;
        Backups.ItemsSource = null;
        try
        {
            var list = session!.Files.Backups();
            Backups.ItemsSource = list;
            Restore.IsEnabled = list.Count > 0;
            Backups.SelectedIndex = list.Count > 0 ? 0 : -1;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status.Text = $"无法读取该配置的备份。{error.Message}";
        }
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
        else
        {
            EntryNotice.Text = visibleEntries.Count == 0 ? "当前没有已导入的条目。请先在「DLC 导入」中选择内容。" : "没有匹配的条目。";
            EntryNotice.Visibility = Visibility.Visible;
        }
    }

    private void Filter(object sender, RoutedEventArgs e) => ShowMatches(null);
    private void SelectEntry(object sender, SelectionChangedEventArgs e)
    {
        if (Entries.SelectedItem is EditEntry selected && primary != null)
        {
            var owner = extra?.Table?.Entries.Any(e => ReferenceEquals(e, selected)) == true ? extra : primary;
            bool locked = owner != session && session?.Table?.Changed == true;
            Details.IsEnabled = !locked;
            EntryNotice.Text = locked ? "该条目属于另一份配置。请先预览写入当前草稿，或重新读取以放弃修改。" :
                selected.Section is MapSection.Area or MapSection.Dp ? selected.Description : "";
            EntryNotice.Visibility = EntryNotice.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!locked && owner != session)
            {
                session = owner;
                Target.Text = owner.Files.Target;
                RefreshBackups();
            }
        }
        Details?.ScrollToTop();
        if (CopyLevels != null) CopyLevels.Visibility =
            Entries.SelectedItem is EditEntry { LevelGroup: not null } entry && (entry.Fields.Count > 0 || entry.SkillText != null)
                ? Visibility.Visible : Visibility.Collapsed;
        if (FieldGroups == null) return;
        UpdateRoleScope();
        UpdateBattleItems();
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

    private bool PickingSkill => session?.Key == "pet" && picking?.Label == "专属技能";
    private bool PickingItem => picking?.ItemOptions != null;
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
        if (session?.Key != "pet" || Entries.SelectedItem is not EditEntry role) return;
        var field = role.Fields.FirstOrDefault(f => f.Label == "专属技能");
        if (field == null || !session.CustomSkills.Contains(field.Value)) return;
        RoleScope.Visibility = Visibility.Visible;
        RoleScope.Text = $"专属技能  ·  {(field.Changed ? "未写入草稿" : "当前配置")}  ·  {SkillScope(field, field.Value)}\n"
            + "需由该冈布奥出战或加入灵魂链接。" + (session.SkillIcons(field.Value).Active.Length > 0 ? "\n" + SlashLocation(!field.Changed) : "");
    }

    private IReadOnlyList<BattleItemSlot> CurrentBattleItems =>
        session?.Key == "pet" && Entries.SelectedItem is EditEntry role ? role.BattleItems : [];

    private bool IsBattleItem(EditField? field) => CurrentBattleItems.Any(slot => ReferenceEquals(slot.Item, field));

    private static bool CanAddBattleItem(BattleItemSlot slot) =>
        slot.Item.Value == BattleItemSlot.Empty && slot.Item.Options is { Count: > 1 };

    private void UpdateBattleItems()
    {
        if (BattleItemsPanel == null) return;
        var slots = CurrentBattleItems;
        var selected = slots.Where(slot => slot.Item.Value != BattleItemSlot.Empty).ToArray();
        BattleItemsPanel.Visibility = slots.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        BattleItemList.ItemsSource = selected;
        AddBattleItemButton.IsEnabled = slots.Any(CanAddBattleItem);
    }

    private void AddBattleItem(object sender, RoutedEventArgs e)
    {
        if (CurrentBattleItems.FirstOrDefault(CanAddBattleItem) is { } slot)
            OpenPicker(slot.Item);
    }

    private void RemoveBattleItem(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is not BattleItemSlot slot) return;
        slot.Item.Value = BattleItemSlot.Empty;
        UpdateBattleItems();
    }

    private void ResetBattleItems(object sender, RoutedEventArgs e)
    {
        foreach (var slot in CurrentBattleItems)
        {
            slot.Item.Value = slot.Item.Original;
            slot.Amount.Value = slot.Amount.Original;
        }
        UpdateBattleItems();
    }

    private void Pick(object sender, RoutedEventArgs e) => OpenPicker((EditField)((Button)sender).DataContext);

    private void OpenPicker(EditField field)
    {
        picking = field;
        var owner = Entries.SelectedItem as EditEntry;
        if (owner != null && PickingSkill) PickTitle.Text = owner.Title + "  ·  选择专属技能";
        else if (owner != null && IsBattleItem(field)) PickTitle.Text = owner.Title + "  ·  选择出战携带道具";
        else PickTitle.Text = picking.Label + "  ·  按名称或编号筛选";
        SkillFilters.Visibility = PickingSkill ? Visibility.Visible : Visibility.Collapsed;
        ItemFilters.Visibility = PickingItem ? Visibility.Visible : Visibility.Collapsed;
        OptionDetails.Visibility = PickingSkill || PickingItem ? Visibility.Visible : Visibility.Collapsed;
        if (PickingSkill)
        {
            try { RefreshLibrary(); }
            catch (Exception ex) { LibraryHint.Text = "未能刷新个人技能库。 " + ex.Message; }
            (session!.CustomSkills.Contains(picking.Value) ? CustomSkills : AllSkills).IsChecked = true;
        }
        if (PickingItem)
        {
            try
            {
                var installed = picking.Options!.Select(o => picking.ItemOptions!.GetValueOrDefault(o)?.Work?.ToJson())
                    .ToHashSet(StringComparer.Ordinal);
                itemDrafts = ItemLibrary.Read().Where(work => !installed.Contains(work.ToJson()))
                    .ToDictionary(work => ItemLibrary.Label(work) + " · 待挂载", StringComparer.Ordinal);
            }
            catch (Exception ex)
            {
                itemDrafts = new Dictionary<string, Creation>();
                Status.Text = "未能读取个人道具与装备。 " + ex.Message;
            }
            (IsCustomItem(picking.Value) ? CustomItems : AllItems).IsChecked = true;
        }
        PickHint.Visibility = PickingItem || picking.OptionHints is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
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
        var choices = PickingItem ? picking.Options!.Concat(itemDrafts.Keys) : picking.Options!;
        if (IsBattleItem(picking))
        {
            var carried = CurrentBattleItems.Where(slot => slot.Item != picking)
                .Select(slot => slot.Item.ItemOptions?.GetValueOrDefault(slot.Item.Value)?.Id).ToHashSet();
            choices = choices.Where(option => option != BattleItemSlot.Empty &&
                (picking.ItemOptions?.GetValueOrDefault(option) is not { } item || !carried.Contains(item.Id)));
        }
        var matches = choices.Where(o => o.Contains(search, StringComparison.OrdinalIgnoreCase) &&
            (!PickingSkill || AllSkills.IsChecked == true ||
                session!.CustomSkills.Contains(o) == (CustomSkills.IsChecked == true)) &&
            (!PickingItem || AllItems.IsChecked == true || IsCustomItem(o) == (CustomItems.IsChecked == true)));
        if (PickingItem) matches = matches.OrderByDescending(IsCustomItem);
        var list = matches.ToArray();
        Options.ItemsSource = list;
        Options.SelectedItem = previous != null && list.Contains(previous) ? previous : list.FirstOrDefault();
        if (Options.SelectedItem != null) Options.ScrollIntoView(Options.SelectedItem);
        UpdateDetail();
        if (PickingSkill) Status.Text = $"找到 {list.Length} 项。按名称或编号搜索，选中后可查看说明。";
    }

    private bool IsCustomItem(string option) =>
        itemDrafts.ContainsKey(option) || picking?.ItemOptions?.GetValueOrDefault(option) is { } item &&
        (item.Work != null || Creation.IsCustomItemId(item.Id));

    private void OptionChanged(object sender, SelectionChangedEventArgs e) => UpdateDetail();

    private void UpdateDetail()
    {
        ChooseOption.IsEnabled = Options.SelectedItem is string;
        ChooseOption.Content = "选用";
        if (PickingItem)
        {
            UpdateItemDetail(Options.SelectedItem as string);
            return;
        }
        if (!PickingSkill) return;
        PassiveIcon.ToolTip = "专属技能图标";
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

    private void UpdateItemDetail(string? selected)
    {
        OptionDetailScroll.ScrollToTop();
        Assignment.Visibility = ActiveIcon.Visibility = Visibility.Collapsed;
        var draft = selected == null ? null : itemDrafts.GetValueOrDefault(selected);
        var installed = selected == null ? null : picking!.ItemOptions!.GetValueOrDefault(selected)?.Work;
        var work = draft ?? installed;
        PassiveIcon.Source = StackIcon.Preview(work?.Equipment?.Icon ?? "");
        PassiveIcon.Visibility = PassiveIcon.Source == null ? Visibility.Collapsed : Visibility.Visible;
        PassiveIcon.ToolTip = "装备图标";
        if (draft != null) ChooseOption.Content = "预览挂载";
        if (selected == null) OptionKind.Text = "没有匹配的选项";
        else if (work == null) OptionKind.Text = IsCustomItem(selected) ? "自定义物品  ·  未安装" : "游戏选项";
        else
        {
            string kind = work.Kind == CreationKind.Equipment ? "自定义装备" : "自定义道具";
            OptionKind.Text = kind + (draft == null ? "  ·  已挂载" : "  ·  待挂载");
        }
        if (selected != null && selected == picking!.Value)
            OptionKind.Text += picking.Changed ? "  ·  当前草稿" : "  ·  当前已选";
        OptionDetail.Text = selected == null ? "" :
            draft != null ? draft.Display(1) + "\n" + draft.EffectsAt(1) :
            picking!.OptionHints?.GetValueOrDefault(selected) ?? "";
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
            string option when PickingItem && itemDrafts.TryGetValue(option, out var draft) => draft.Display(1),
            string option => picking?.OptionHints?.GetValueOrDefault(option),
            _ => null
        };
        if (string.IsNullOrWhiteSpace(hint)) { e.Handled = true; return; }
        owner.ToolTip = new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, MaxWidth = 400, Margin = new Thickness(6) };
    }

    private async void Choose(object sender, RoutedEventArgs e)
    {
        if (Options.SelectedItem is not string selected) return;
        if (PickingItem && itemDrafts.TryGetValue(selected, out var work))
        {
            await InstallItem(work);
            return;
        }
        ChooseValue(selected);
    }

    private Task InstallItem(Creation work)
    {
        if (Entries.SelectedItem is not EditEntry entry || picking == null) return Task.CompletedTask;
        var field = picking;
        var old = session!;
        var dialog = new CreationWindow(root, initial: work) { Owner = this };
        dialog.ShowDialog();
        if (dialog.InstalledItemId is not int id) return Task.CompletedTask;
        return Run("正在刷新挂载选项…", async () =>
        {
            var current = await Task.Run(() => new EditSession(root, active!.Key));
            if (current.ParseError != null) throw new InvalidOperationException(current.ParseError);
            if (old.Fingerprint != current.Fingerprint)
                throw new InvalidOperationException("作品已挂载，当前编辑表也在外部发生变化。可先核对现有草稿，再重新读取。");
            var original = old.Table!.Entries;
            var updated = current.Table!.Entries;
            if (original.Count != updated.Count)
                throw new InvalidOperationException("编辑条目不匹配，原草稿仍保留。");
            EditEntry? currentEntry = null;
            EditField? currentField = null;
            foreach (var (before, after) in original.Zip(updated))
            {
                if (before.Changed || ReferenceEquals(before, entry))
                {
                    var oldFields = before.AllFields.ToArray();
                    var newFields = after.AllFields.ToArray();
                    if (before.Title != after.Title || oldFields.Length != newFields.Length)
                        throw new InvalidOperationException("编辑字段不匹配，原草稿仍保留。");
                    foreach (var (a, b) in oldFields.Zip(newFields))
                    {
                        if (a.Label != b.Label)
                            throw new InvalidOperationException("编辑字段不匹配，原草稿仍保留。");
                        if (a.Changed) b.Value = UpdatedOption(a, b);
                        if (ReferenceEquals(a, field)) currentField = b;
                    }
                    if (before.SkillText is { Changed: true } skillText) after.SkillText!.CopyFrom(skillText);
                }
                if (ReferenceEquals(before, entry)) currentEntry = after;
            }
            if (currentField == null || currentEntry == null)
                throw new InvalidOperationException("作品已挂载，找不到原编辑字段。重新读取后即可选择。");
            primary = session = current;
            ShowEntries(current, currentEntry.Title);
            if (!Entries.Items.Contains(currentEntry))
            {
                Search.Clear();
                Entries.SelectedItem = currentEntry;
            }
            var choices = currentField.Options!.Where(option =>
                currentField.ItemOptions?.GetValueOrDefault(option)?.Id == id).ToArray();
            if (choices.Length == 1)
            {
                picking = currentField;
                ChooseValue(choices[0]);
            }
            else
            {
                OpenPicker(currentField);
                CustomItems.IsChecked = true;
                OptionQuery.Text = id.ToString();
            }
            Status.Text = choices.Length switch
            {
                0 => "作品已挂载，当前字段没有可用的引用选项。",
                1 => "已选用自定义道具或装备。请预览编辑表改动并确认写入。",
                _ => "作品已挂载。请选择要用的技能效果。"
            };
        });

        static string UpdatedOption(EditField before, EditField after)
        {
            if (before.ItemOptions?.GetValueOrDefault(before.Value) is not { } reference) return before.Value;
            return after.Options!.FirstOrDefault(option =>
                after.ItemOptions?.GetValueOrDefault(option) is { } candidate &&
                candidate.Id == reference.Id && candidate.Action == reference.Action)
                ?? throw new InvalidOperationException("原草稿中的道具或装备已不可选。原草稿仍保留。");
        }
    }

    private void ChooseValue(string selected)
    {
        bool custom = PickingSkill && session!.CustomSkills.Contains(selected);
        bool customItem = PickingItem && IsCustomItem(selected);
        var battle = CurrentBattleItems.FirstOrDefault(slot => ReferenceEquals(slot.Item, picking));
        bool adding = battle?.Item.Value == BattleItemSlot.Empty;
        picking!.Value = selected;
        if (PickingSkill) UpdateRoleScope();
        if (battle != null)
        {
            if (adding) battle.Amount.Value = "1";
            UpdateBattleItems();
        }
        Back(this, new());
        if (battle != null) Status.Text = "已更新当前冈布奥的出战携带草稿。请在预览中核对。";
        else if (custom) Status.Text = "已选用自定义专属技能。写入前核对角色和文件，重启游戏后在迷宫中查看效果。";
        else if (customItem) Status.Text = "已选用自定义道具或装备。请预览编辑表改动并确认写入。";
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        pending = null;
        picking = null;
        itemDrafts = new Dictionary<string, Creation>();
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
        ReviewTarget.Text = current.Key == "pet" && backup == null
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
