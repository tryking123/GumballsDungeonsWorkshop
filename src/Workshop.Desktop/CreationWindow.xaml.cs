using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class CreationWindow : Window
{
    // 文本框保留输入中的空值或非法数字，避免绑定失败时仍按上一次的数值写入。
    private sealed class EffectRow(CreationKind kind, CreationEffect source) : INotifyPropertyChanged
    {
        public int Number { get; set; }
        public bool Skill => kind == CreationKind.Skill;
        public IReadOnlyList<EffectRule> Rules => Creation.Rules(kind);
        public EffectRule Rule { get; set { field = value; Notify(); } } =
            Creation.Rules(kind).First(r => r.Code == source.Code);
        public string Amount { get; set { field = value; Notify(); } } = source.Amount.ToString();
        public string Growth { get; set { field = value; Notify(); } } = source.Growth.ToString();
        public string ItemId { get; set { field = value; Notify(); } } =
            source.ItemId > 0 ? source.ItemId.ToString() : "7258";

        public event PropertyChangedEventHandler? PropertyChanged;
        private void Notify([CallerMemberName] string? property = null) =>
            PropertyChanged?.Invoke(this, new(property));

        private int Read(string input, string label) => int.TryParse(input, out int n) ? n :
            throw new InvalidDataException($"效果 {Number} 的{label}需要填写整数。");

        public CreationEffect Effect() => new(Rule.Code, Read(Amount, "基础值"), Read(Growth, "每级增量"),
            Rule.RequiresItem ? Read(ItemId, "道具编号") : 0);
    }

    private const string FileFilter = "工坊作品 (*.json)|*.json";
    private sealed record PickerOption(CreationTarget? Target, Creation? Draft = null)
    {
        public string Label { get; } = Target?.Label ?? $"{ItemLibrary.Label(Draft!)} · 待安装";
    }

    private readonly string root;
    private readonly Creation? initial;
    private readonly List<EffectRow> rows = [];
    private CreationKind kind;
    private string? path;
    private string? baseline;
    private Creation? valid;
    private bool editing;
    private CreationTarget? target;
    private CreationSession? session;
    private CreationSession? choices;
    private IReadOnlyList<PickerOption> choiceTargets = [];
    private EffectRow? itemRow;
    private PendingEdit? pending;
    private int? pendingInstallId;
    private bool? needsUpgrade;
    private bool upgrading;
    internal bool ForSkillPicker { get; init; }
    internal Creation? SelectedSkill { get; private set; }
    internal int? InstalledItemId { get; private set; }

    public CreationWindow(string root, Creation? initial = null)
    {
        this.root = root;
        this.initial = initial;
        InitializeComponent();
        GearSlot.ItemsSource = Enum.GetValues<EquipmentSlot>().ToDictionary(slot => slot, EquipmentDesign.SlotName);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        if (ForSkillPicker)
        {
            Title = "新建专属技能 · 不思议迷宫工坊";
            ItemButton.Visibility = EquipmentButton.Visibility = HeartsteelButton.Visibility = MountCard.Visibility = Visibility.Collapsed;
            AddToLibrary.Content = "加入技能库并选用";
        }
        ShowDraft(initial ?? Creation.New(CreationKind.Skill));
        if (ForSkillPicker || root.Length == 0) return;
        if (initial?.Kind is CreationKind.Item or CreationKind.Equipment)
        {
            await PreviewInstall();
            return;
        }
        try
        {
            bool old = await Task.Run(() => new CreationSession(root, CreationKind.Skill).NeedsRuntimeUpgrade);
            // 打开目标选择器可能已读到较新的配置，不能用后台检查覆盖。
            if (IsVisible && needsUpgrade == null) ShowUpgradeNotice(old);
        }
        catch (Exception ex)
        {
            if (IsVisible && needsUpgrade == null && Editor.IsVisible && Surface.IsEnabled)
                Status.Text = "暂时无法检查已挂载技能。仍可离线编辑。 " + ex.Message;
        }
    }

    private void ShowUpgradeNotice(bool? needed)
    {
        needsUpgrade = needed;
        UpgradeNotice.Visibility = !ForSkillPicker && needed == true && kind == CreationKind.Skill ? Visibility.Visible : Visibility.Collapsed;
    }

    private string? CurrentJson() => validPlan?.ToJson() ?? valid?.ToJson();

    private bool CanDiscard() => baseline != null && baseline == CurrentJson() ||
        MessageBox.Show(this, "放弃尚未保存到草稿的改动？", "自定义技能与道具",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void CheckClose(object? sender, CancelEventArgs e) =>
        e.Cancel = !Surface.IsEnabled || !CanDiscard();

    private void ShowDraft(Creation draft, string? file = null, bool mounted = false,
        SkillPlan? plan = null, bool quick = false)
    {
        editing = false;
        SyncSlash.IsChecked = false;
        if (!mounted) { target = null; session = null; }
        kind = draft.Kind;
        ShowUpgradeNotice(needsUpgrade);
        path = file;
        planPath = plan != null && file != null;
        bool skill = kind == CreationKind.Skill;
        bool equipment = kind == CreationKind.Equipment;
        KindTitle.Text = skill ? "自定义专属技能" : equipment ? "自定义迷宫装备" : "自定义迷宫道具";
        SourceName.Text = file ?? (mounted ? "来自已挂载作品" : "新草稿");
        SourceName.ToolTip = file;
        AmountLabel.Text = skill ? "1 级数值" : equipment ? "基础数值" : "每次数值";
        NoticeHeading.Text = skill ? "入场附加说明" : "使用成功提示";
        NoticeHint.Text = skill ? "选填，需携带道具效果。使用原生入场说明，不单独弹窗。" : "选填，沿用游戏的提示界面。";
        MountHeading.Text = skill ? "全局技能挂载" : "安装到游戏";
        InstallItem.Visibility = skill ? Visibility.Collapsed : Visibility.Visible;
        Pick.Content = skill ? "选择挂载目标…" : equipment ? "选择已安装装备…" : "选择已安装物品或替换目标…";
        Impact.Text = skill
            ? "替换此编号的 1–5 级。角色单独绑定的技能优先。只给某个冈布奥装备时，请加入技能库，再在该角色的专属技能中选用。"
            : "新增物品会分配独立编号。写入后可在支持的入场携带和掉落页面按名称选用。";
        Level.Visibility = GrowthLabel.Visibility = skill ? Visibility.Visible : Visibility.Collapsed;
        Level.ItemsSource = Enumerable.Range(1, draft.Levels).Select(n => $"{n} 级");
        Level.SelectedIndex = 0;
        ShowStack(draft.Stack);
        EquipmentFields.Visibility = equipment ? Visibility.Visible : Visibility.Collapsed;
        if (equipment) OrdinaryOptions.Visibility = Visibility.Collapsed;
        GearSlot.SelectedValue = draft.Equipment?.Slot ?? EquipmentSlot.Chest;
        GearKillHealth.Text = (draft.Equipment?.KillHealth ?? 0).ToString();
        GearBossHealth.Text = (draft.Equipment?.BossHealth ?? 0).ToString();
        GearGrowthRank.IsChecked = draft.Equipment?.GrowthRank == true;
        ShowEquipmentIcon(draft.Equipment?.Icon ?? "");
        DraftName.Text = plan?.Name ?? draft.Name;
        Body.Text = plan?.Description ?? draft.Description;
        Notice.Text = plan?.Notice ?? draft.Notice;
        ShowEffects.IsChecked = plan?.ShowEffects ?? draft.ShowEffects;
        Highlight.IsChecked = plan?.Highlight ?? draft.Highlight;
        SpecialUi.IsChecked = plan?.NeedsSpecialUi ?? draft.NeedsSpecialUi;
        SetCardView(skill && !quick ? plan ?? SkillPlan.FromCreation(draft) : null);
        rows.Clear();
        if (!CardMode) foreach (var effect in draft.Effects) Append(effect);
        RefreshRows();
        editing = true;
        RefreshPreview();
        baseline = CurrentJson();
        FormScroll.ScrollToTop();
        PreviewScroll.ScrollToTop();
        Status.Text = ForSkillPicker ? "选用后只更新当前冈布奥的草稿。也可单独保存技能，稍后再选用。" :
            skill ? "保存技能可加入个人技能库。保存方案保留所有效果和素材，可继续编辑，不会写入游戏。" :
            "保存草稿时会同时加入个人物品库，可在携带和掉落页面选择。";
    }

    private void NewSkill(object sender, RoutedEventArgs e)
    {
        if (CanDiscard()) ShowDraft(Creation.New(CreationKind.Skill));
    }

    private void NewItem(object sender, RoutedEventArgs e)
    {
        if (!ForSkillPicker && CanDiscard()) ShowDraft(Creation.New(CreationKind.Item));
    }

    private void NewEquipment(object sender, RoutedEventArgs e)
    {
        if (!ForSkillPicker && CanDiscard()) ShowDraft(Creation.New(CreationKind.Equipment));
    }

    private void Design(object sender, RoutedEventArgs e)
    {
        var window = SkillDesignWindow.ForCards(validPlan ?? (valid == null ? null : SkillPlan.FromCreation(valid)));
        window.Owner = this;
        window.ConfirmReplace = CanDiscard;
        if (window.ShowDialog() != true || window.Plan is not { } plan) return;
        ShowDraft(Creation.New(CreationKind.Skill), plan: plan);
        baseline = null;
        SourceName.Text = "AI 草稿 · 尚未保存";
        Status.Text = "请核对名称、说明和结算配置，再决定是否保存或选用。";
    }

    private void OpenDraft(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = FileFilter };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var (plan, content) = CreationSession.OpenDocument(dialog.FileName);
            if (ForSkillPicker && content is { Kind: not CreationKind.Skill })
                throw new InvalidDataException("当前正在选择冈布奥的专属技能，请打开技能作品。");
            if (CanDiscard()) ShowDraft(content ?? Creation.New(CreationKind.Skill), dialog.FileName, plan: plan);
        }
        catch (Exception ex) { Report(ex); }
    }

    private void SaveDraft(object sender, RoutedEventArgs e)
    {
        if (CardMode && !canRoundTrip) { SavePlanFile(sender, e); return; }
        if (valid is not { } content) return;
        string name = string.Concat(content.Name.Split(Path.GetInvalidFileNameChars()));
        var dialog = new SaveFileDialog { Filter = FileFilter, DefaultExt = ".json", FileName = !planPath && path != null ? path : $"工坊-{name}.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            CreationSession.SaveDraft(dialog.FileName, content);
            baseline = CurrentJson();
            planPath = false;
            path = dialog.FileName;
            SourceName.Text = path;
            SourceName.ToolTip = path;
            Status.Text = "已保存个人草稿，游戏文件未变。";
            if (content.Kind == CreationKind.Skill)
            {
                try { SkillLibrary.Save(content); }
                catch (Exception ex) { throw new IOException("文件已保存，但未能加入个人技能库。 " + ex.Message, ex); }
                Status.Text = SkillLibrary.CanEquip(content) ? "文件已保存并加入个人技能库。游戏文件未变。" :
                    "草稿已保存并收录。请先解决预览中的提示，再保存为可选用的专属技能。";
            }
            else
            {
                try { ItemLibrary.Save(content); }
                catch (Exception ex) { throw new IOException("文件已保存，但未能加入个人物品库。 " + ex.Message, ex); }
                Status.Text = "文件已保存并加入个人物品库。";
            }
        }
        catch (Exception ex) { Report(ex); }
    }

    private void CollectSkill(object sender, RoutedEventArgs e)
    {
        if (valid is not { Kind: CreationKind.Skill } work || !SkillLibrary.CanEquip(work)) return;
        try
        {
            SkillLibrary.Save(work);
            if (!CardMode || canRoundTrip) baseline = CurrentJson();
            if (ForSkillPicker)
            {
                SelectedSkill = work;
                DialogResult = true;
                return;
            }
            SourceName.Text = "已加入个人技能库";
            SourceName.ToolTip = path;
            Status.Text = "已收录，可在“冈布奥 · 属性与技能”的专属技能中选择。游戏配置和原草稿文件未变。";
        }
        catch (Exception ex) { Report(ex); }
    }

    private void Append(CreationEffect effect)
    {
        var row = new EffectRow(kind, effect);
        row.PropertyChanged += (_, _) => RefreshPreview();
        rows.Add(row);
    }

    private void RefreshRows()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].Number = i + 1;
        EffectList.ItemsSource = rows.ToArray();
        Add.IsEnabled = rows.Count < 4;
        RefreshPreview();
    }

    private void AddEffect(object sender, RoutedEventArgs e)
    {
        var rule = Creation.Rules(kind).First(r => rows.All(row => row.Rule.Code != r.Code));
        Append(new(rule.Code, 1, 0));
        RefreshRows();
    }

    private void RemoveEffect(object sender, RoutedEventArgs e)
    {
        var row = (EffectRow)((Button)sender).DataContext;
        TextBox[] fields = [Body, Notice];
        if (fields.Any(b => b.Text.Contains($"{{{row.Number}}}") || b.Text.Contains($"{{效果{row.Number}}}")))
        {
            MessageBox.Show(this, $"请先去掉说明或提示中对效果 {row.Number} 的引用。");
            return;
        }
        foreach (var field in fields)
            for (int n = row.Number + 1; n <= rows.Count; n++)
                field.Text = field.Text.Replace($"{{{n}}}", $"{{{n - 1}}}").Replace($"{{效果{n}}}", $"{{效果{n - 1}}}");
        rows.Remove(row);
        RefreshRows();
    }

    private void Parameters(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var box = (TextBox)button.Tag;
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        void Include(string token, string label)
        {
            var option = new MenuItem { Header = $"{token}   {label}" };
            option.Click += (_, _) =>
            {
                int at = box.SelectionStart;
                box.Focus();
                box.SelectedText = token;
                box.Select(at + token.Length, 0);
            };
            menu.Items.Add(option);
        }
        if (kind == CreationKind.Skill) Include("{等级}", "当前等级");
        if (stackMode)
            foreach (var input in StackInputs)
                Include("{" + input.Tag + "}", System.Windows.Automation.AutomationProperties.GetName(input));
        if (CardMode && !stackMode)
            for (int i = 0; i < cardItems.Count; i++)
            {
                Include($"{{{i + 1}}}", cardItems[i].Effect + " · 数值");
                Include($"{{效果{i + 1}}}", cardItems[i].Effect + " · 整项说明");
            }
        foreach (var row in rows)
        {
            Include($"{{{row.Number}}}", row.Rule.Label + " · 数值");
            Include($"{{效果{row.Number}}}", row.Rule.Label + " · 整项说明");
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "请先添加效果", IsEnabled = false });
        menu.IsOpen = true;
    }

    private void UpdatePreview(object sender, RoutedEventArgs e) => RefreshPreview();

    private void RefreshPreview()
    {
        if (!editing) return;
        SwapIcons.IsEnabled = SwapCardIcons.IsEnabled = (CardMode || Linked) && icon.Length > 0 && slashIcon.Length > 0;
        valid = null;
        validPlan = null;
        canRoundTrip = false;
        try
        {
            var draft = CardMode ? ReadCardSkill() : new Creation(Linked ? 3 : stackMode ? 2 : 1, kind, DraftName.Text, Body.Text.ReplaceLineEndings("\n"),
                ShowEffects.IsChecked == true, Highlight.IsChecked == true, SpecialUi.IsChecked == true,
                rows.Select(r => r.Effect()).ToArray(), Notice.Text.ReplaceLineEndings("\n"))
            {
                Stack = stackMode ? ReadStack() : null,
                Equipment = kind == CreationKind.Equipment ? ReadEquipment() : null
            };
            draft.Validate();
            int level = Level.SelectedIndex + 1;
            PreviewBody.Inlines.Clear();
            bool blue = false;
            foreach (string part in Regex.Split(draft.Display(level), @"(\[blue\]|\[-\])"))
            {
                if (part == "[blue]") blue = true;
                else if (part == "[-]") blue = false;
                else if (part.Length > 0) PreviewBody.Inlines.Add(new Run(part) { Foreground = blue ? Brushes.RoyalBlue : Foreground });
            }
            Amounts.Text = draft.EffectsAt(level);
            NoticeBody.Text = draft.NoticeAt(level);
            Extra.Visibility = NoticeBody.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Validation.Text = draft.NeedsSpecialUi ? "特殊 UI 尚未挂载。作品只能保存为草稿。" : "";
            if (draft.Stack is { } stack)
            {
                ShowSimulation(stack);
                if (stack.Icon.Length == 0) Validation.Text = "请选择图标再挂载。现在可模拟和保存模板。";
                if (Linked && (stack.Icon.Length == 0 || stack.Slash!.Icon.Length == 0))
                    Validation.Text = "挂载前需同时选择被动和连斩图标。现在可模拟和保存模板。";
            }
            valid = draft;
        }
        catch (InvalidDataException ex)
        {
            Validation.Text = validPlan == null ? ex.Message : "仅可保存方案 · " + ex.Message;
        }
        UpdateCardPreview();
        PreviewCard.Visibility = valid == null && validPlan == null ? Visibility.Collapsed : Visibility.Visible;
        Calculation.Visibility = valid is { Stack: null } ? Visibility.Visible : Visibility.Collapsed;
        Simulation.Visibility = valid?.Stack != null ? Visibility.Visible : Visibility.Collapsed;
        bool equip = valid is { Kind: CreationKind.Skill } skill && SkillLibrary.CanEquip(skill);
        if (valid?.Kind == CreationKind.Skill && !equip && Validation.Text.Length == 0)
            Validation.Text = "此技能暂不可选用，请核对携带道具编号。";
        Validation.Visibility = Validation.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        AddToLibrary.IsEnabled = equip;
        Pick.IsEnabled = root.Length > 0;
        TargetLabel.Text = target?.Label ?? (root.Length > 0 ? "尚未选择挂载目标" : "请先在主窗口选择游戏目录。");
        if (target?.Mounted?.Stack is { } current)
            TargetLabel.Text += current.Slash is { } slash ? $"\n当前全局作品含连斩「{slash.Name}」。" : "\n当前全局作品未绑定连斩。";
        MountedActions.Visibility = target?.Mounted == null ? Visibility.Collapsed : Visibility.Visible;
        bool canSync = !ForSkillPicker && valid?.Stack is { Slash: not null } combo
            && (combo.CritChance.HasValue || combo.Slash.LifeSteal > 0)
            && target?.Mounted?.Name == valid.Name;
        SyncSlashOptions.Visibility = canSync ? Visibility.Visible : Visibility.Collapsed;
        SyncSlashOptions.IsEnabled = canSync;
        if (!canSync) SyncSlash.IsChecked = false;
        Save.IsEnabled = valid != null || validPlan != null;
        bool validItem = valid is { Kind: CreationKind.Item or CreationKind.Equipment, NeedsSpecialUi: false };
        InstallItem.IsEnabled = !ForSkillPicker && root.Length > 0 && validItem;
        Apply.IsEnabled = !ForSkillPicker && target != null && (equip || validItem);
    }

    private EquipmentDesign ReadEquipment()
    {
        if (GearSlot.SelectedValue is not EquipmentSlot slot || !int.TryParse(GearKillHealth.Text, out int killHealth) ||
            !int.TryParse(GearBossHealth.Text, out int bossHealth))
            throw new InvalidDataException("请选择装备槽位，填写击杀增加的生命上限（整数）。");
        return new(slot, killHealth, bossHealth, equipmentIcon) { GrowthRank = GearGrowthRank.IsChecked == true };
    }

    private async void PickTarget(object sender, RoutedEventArgs e) => await OpenPicker(null);

    private async void PickItem(object sender, RoutedEventArgs e)
    {
        if (root.Length == 0) { MessageBox.Show(this, "请先在主窗口选择游戏目录，或直接填入道具编号。"); return; }
        await OpenPicker((EffectRow)((Button)sender).DataContext);
    }

    private Task OpenPicker(EffectRow? row) => Busy("正在读取游戏配置…", async () =>
    {
        if (row == null)
        {
            choices = await Task.Run(() => new CreationSession(root, kind));
            choiceTargets = choices.Targets.Select(t => new PickerOption(t)).ToArray();
            if (kind == CreationKind.Skill) ShowUpgradeNotice(choices.NeedsRuntimeUpgrade);
        }
        else choiceTargets = await Task.Run(() =>
        {
            var installed = CreationSession.ItemChoices(root);
            var installedJson = installed.Where(t => t.Mounted != null).Select(t => t.Mounted!.ToJson()).ToHashSet();
            return installed.Select(t => new PickerOption(t)).Concat(ItemLibrary.Read()
                .Where(w => !installedJson.Contains(w.ToJson())).Select(w => new PickerOption(null, w))).ToArray();
        });
        itemRow = row;
        PickHeading.Text = row != null ? "选择入场携带的道具或装备" :
            kind == CreationKind.Skill ? "全局替换专属技能 · 按编号选择" : "选择要编辑的迷宫物品";
        Editor.Visibility = Visibility.Collapsed;
        Picker.Visibility = Visibility.Visible;
        MountedOnly.IsChecked = false;
        Query.Clear();
        Filter(this, new());
        string? previous = row?.ItemId ?? target?.Id.ToString();
        Targets.SelectedItem = choiceTargets.FirstOrDefault(t => t.Target?.Id.ToString() == previous);
        if (Targets.SelectedItem != null) Targets.ScrollIntoView(Targets.SelectedItem);
    });

    private void Filter(object sender, RoutedEventArgs e)
    {
        if (Targets == null || Picker.Visibility != Visibility.Visible) return;
        string query = Query.Text.Trim();
        Targets.ItemsSource = choiceTargets.Where(t => (MountedOnly.IsChecked != true || t.Target?.Mounted != null)
            && t.Label.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        Status.Text = $"{Targets.Items.Count} / {choiceTargets.Count} 项  ·  仅列出本版支持的目标。";
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        if (Targets.SelectedItem is not PickerOption option) return;
        if (itemRow != null)
        {
            int? id = option.Target?.Id;
            if (option.Draft is { } work)
            {
                var install = new CreationWindow(root, initial: work) { Owner = this };
                install.ShowDialog();
                id = install.InstalledItemId;
            }
            if (!id.HasValue) return;
            itemRow.ItemId = id.Value.ToString();
        }
        else
        {
            SyncSlash.IsChecked = false;
            session = choices;
            target = option.Target;
        }
        Back(sender, e);
    }

    private void LoadMounted(object sender, RoutedEventArgs e)
    {
        if (target?.Mounted is { } content && CanDiscard()) ShowDraft(content, mounted: true);
    }

    private async void Prepare(object sender, RoutedEventArgs e)
    {
        if (Apply.IsEnabled && valid != null) await Preview(valid);
    }

    private async void PrepareRemoval(object sender, RoutedEventArgs e) => await Preview(null);

    private async void PrepareInstall(object sender, RoutedEventArgs e) => await PreviewInstall();

    private Task PreviewInstall()
    {
        if (valid is not { } content || !InstallItem.IsEnabled) return Task.CompletedTask;
        return Busy("正在核对物品配置…", async () =>
        {
            var (current, edit, id, updating) = await Task.Run(() =>
            {
                var current = new CreationSession(root, content.Kind);
                var edit = current.PreviewInstall(content, out int id);
                bool updating = current.Targets.Any(target => target.Id == id && target.Mounted != null);
                return (current, edit, id, updating);
            });
            pendingInstallId = id;
            ReviewEdit(edit, current.TargetPath, updating ? "更新物品预览" : "新增物品预览");
        });
    }

    private Task Preview(Creation? content) => Busy("正在校验配置并生成变更明细…", async () =>
    {
        bool sync = SyncSlash.IsChecked == true;
        var edit = await Task.Run(() => sync && content != null
            ? session!.PreviewSkillMerge(target!.Id, content)
            : session!.Preview(target!.Id, content));
        ReviewEdit(edit, session!.TargetPath, content == null ? "卸载预览" : "挂载预览");
    });

    private async void PrepareUpgrade(object sender, RoutedEventArgs e)
    {
        if (needsUpgrade != true || kind != CreationKind.Skill) return;
        await Busy("正在核对已挂载技能…", async () =>
        {
            var current = await Task.Run(() => new CreationSession(root, CreationKind.Skill));
            ShowUpgradeNotice(current.NeedsRuntimeUpgrade);
            if (!current.NeedsRuntimeUpgrade)
            {
                Status.Text = "未发现需要修复的旧版技能，游戏配置未变。";
                return;
            }
            var edit = await Task.Run(current.PreviewRuntimeUpgrade);
            ReviewEdit(edit, current.TargetPath, "旧版技能修复预览", upgrade: true);
        });
    }

    private void ReviewEdit(PendingEdit edit, string targetPath, string title, bool upgrade = false)
    {
        pending = edit;
        upgrading = upgrade;
        ReviewTitle.Text = title;
        ReviewPath.Text = targetPath;
        Diff.Text = edit.Summary;
        Diff.ScrollToHome();
        Consent.IsChecked = false;
        Editor.Visibility = Visibility.Collapsed;
        Review.Visibility = Visibility.Visible;
        Status.Text = upgrade ? "先备份技能表，再更新已挂载技能的加载和特殊页入口。不会给未绑定连斩的角色新增招式。" :
            "写入前会备份当前配置。卸载和恢复配置都无法撤销已结算的角色进度。";
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        choices = null;
        choiceTargets = [];
        itemRow = null;
        pending = null;
        pendingInstallId = null;
        upgrading = false;
        Targets.ItemsSource = null;
        Picker.Visibility = Review.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        RefreshPreview();
        Status.Text = ForSkillPicker ? "选用后只更新当前冈布奥的草稿。" : "挂载和卸载前，请退出游戏和 Steam。";
    }

    private async void Commit(object sender, RoutedEventArgs e)
    {
        if (ForSkillPicker || Consent.IsChecked != true || pending == null) return;
        Consent.IsChecked = false;
        int? installed = pendingInstallId;
        await Busy("正在备份并核对写入结果…", async () =>
        {
            int? id = installed ?? target?.Id;
            bool upgrade = upgrading;
            string backup;
            try
            {
                backup = await Task.Run(pending.Apply);
                if (installed.HasValue) InstalledItemId = installed;
            }
            finally
            {
                // 无论成功或冲突，都不再使用旧文件的快照。保留当前表单供另存。
                session = null;
                target = null;
                Back(sender, e);
            }
            try
            {
                session = await Task.Run(() => new CreationSession(root, kind));
                if (kind == CreationKind.Skill) ShowUpgradeNotice(session.NeedsRuntimeUpgrade);
                target = session.Targets.FirstOrDefault(t => t.Id == id);
                RefreshPreview();
            }
            catch (Exception ex) { throw new IOException($"写入已完成，重新读取失败。备份在 {backup}\n{ex.Message}", ex); }
            Status.Text = upgrade ? $"已修复并复读核对。请重启游戏，在迷宫内核对图标和效果。备份在 {backup}" :
                $"已写入并复读核对。备份在 {backup}";
        });
        if (initial != null && installed.HasValue && InstalledItemId == installed)
        {
            baseline = valid?.ToJson();
            DialogResult = true;
        }
    }

    private async Task Busy(string message, Func<Task> work)
    {
        Surface.IsEnabled = false;
        Status.Text = message;
        try { await work(); }
        catch (Exception ex) { Report(ex); }
        finally
        {
            Surface.IsEnabled = true;
            if (Picker.IsVisible) Query.Focus();
        }
    }

    private void Report(Exception ex)
    {
        Status.Text = ex.Message;
        MessageBox.Show(this, ex.Message, "自定义技能与道具", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
