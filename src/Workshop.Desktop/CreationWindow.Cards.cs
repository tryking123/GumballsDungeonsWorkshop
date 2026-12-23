using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class CreationWindow
{
    // 每页只创建可见的编辑控件。跨页排序、保存和预览始终使用完整列表。
    private const int PerPage = 12;
    private readonly List<SkillCard> cardItems = [];
    private int firstCard;
    private SkillPlan? cardSource;
    private SkillPlan? validPlan;
    private bool CardMode => cardSource != null;
    private bool planPath, canRoundTrip;

    private void SetCardView(SkillPlan? plan)
    {
        cardSource = plan;
        firstCard = 0;
        cardItems.Clear();
        CardHost.Children.Clear();
        CardsPanel.Visibility = CardMode ? Visibility.Visible : Visibility.Collapsed;
        if (plan == null) return;

        StackFields.Visibility = EffectList.Visibility = EffectHeader.Visibility = EffectColumns.Visibility = Visibility.Collapsed;
        KindTitle.Text = "自定义专属技能";
        SetIcon(plan.Icon);
        SetSlashIcon(plan.SlashIcon);
        hitFx = plan.Hit;
        castFx = plan.Cast;
        cardItems.AddRange(plan.Cards);
        ShowCardPage(0);
    }

    private IEnumerable<SkillCardEditor> Editors => CardHost.Children.Cast<SkillCardEditor>();

    private void ShowCardPage(int index, bool scroll = false, HashSet<int>? expanded = null)
    {
        firstCard = Math.Clamp(index, 0, Math.Max(0, cardItems.Count - 1)) / PerPage * PerPage;
        int end = Math.Min(firstCard + PerPage, cardItems.Count);
        CardHost.Children.Clear();
        for (int i = firstCard; i < end; i++)
        {
            var editor = new SkillCardEditor(cardItems[i])
            {
                Number = i + 1, Expanded = expanded?.Contains(i) ?? i == index
            };
            editor.Changed += (_, _) => RefreshPreview();
            editor.RemoveRequested += (_, _) => EditCardList(editor, "remove");
            editor.CopyRequested += (_, _) => EditCardList(editor, "copy");
            editor.MoveUpRequested += (_, _) => EditCardList(editor, "up");
            editor.MoveDownRequested += (_, _) => EditCardList(editor, "down");
            editor.PickItemRequested += async (_, _) => await PickCardItem(editor);
            CardHost.Children.Add(editor);
        }
        CardCount.Text = $"效果  ·  {cardItems.Count}";
        Pager.Visibility = cardItems.Count > PerPage ? Visibility.Visible : Visibility.Collapsed;
        PageLabel.Text = $"第 {firstCard + 1}–{end} 项，共 {cardItems.Count} 项";
        PreviousPage.IsEnabled = firstCard > 0;
        NextPage.IsEnabled = end < cardItems.Count;
        RefreshPreview();
        if (scroll && CardHost.Children.Count > 0)
        {
            var focus = Editors.FirstOrDefault(e => e.Number == index + 1) ?? Editors.Last();
            Dispatcher.InvokeAsync(() => focus.BringIntoView());
        }
    }

    private void CapturePage()
    {
        foreach (var editor in Editors) cardItems[editor.Number - 1] = editor.Read();
    }

    private void ChangeCardPage(object sender, RoutedEventArgs e)
    {
        try
        {
            CapturePage();
            ShowCardPage(firstCard + (sender == NextPage ? PerPage : -PerPage));
            Pager.BringIntoView();
        }
        catch (InvalidDataException ex) { Report(ex); }
    }

    private void AppendCard(object sender, RoutedEventArgs e)
    {
        try
        {
            CapturePage();
            var card = SkillCatalog.Default("属性增减");
            string? unused = Creation.Rules(CreationKind.Skill).Take(5).Select(r => r.Label)
                .FirstOrDefault(label => !cardItems.Any(c => c.Effect == card.Effect && c.First == label));
            cardItems.Add(card with { First = unused ?? card.First });
            ShowCardPage(cardItems.Count - 1, true);
        }
        catch (InvalidDataException ex) { Report(ex); }
    }

    private void EditCardList(SkillCardEditor editor, string action)
    {
        int from = editor.Number - 1;
        int to = action switch { "up" => from - 1, "down" or "copy" => from + 1, _ => from };
        if (to < 0 || to >= cardItems.Count && action != "copy") return;
        if (action == "remove" && new[] { Body, Notice }.Any(box =>
            box.Text.Contains($"{{{from + 1}}}") || box.Text.Contains($"{{效果{from + 1}}}")))
        {
            MessageBox.Show(this, $"请先去掉说明或提示中对效果 {from + 1} 的引用。");
            return;
        }
        try
        {
            foreach (var view in Editors)
                if (action != "remove" || view != editor) cardItems[view.Number - 1] = view.Read();
        }
        catch (InvalidDataException ex) { Report(ex); return; }

        int oldCount = cardItems.Count;
        int Map(int n) => action switch
        {
            "remove" => n > from ? n - 1 : n,
            "copy" => n > from ? n + 1 : n,
            _ => n == from ? to : n == to ? from : n
        };
        var expanded = Editors.Where(e => e.Expanded && (action != "remove" || e != editor))
            .Select(e => Map(e.Number - 1)).ToHashSet();
        if (action == "remove") cardItems.RemoveAt(from);
        else if (action == "copy")
        {
            cardItems.Insert(to, cardItems[from]);
            expanded.Add(to);
        }
        else (cardItems[from], cardItems[to]) = (cardItems[to], cardItems[from]);
        // 一次替换，交换两项时不会把新编号再次当成旧编号。
        editing = false;
        try
        {
            foreach (TextBox field in new[] { Body, Notice })
                field.Text = Regex.Replace(field.Text, @"\{(效果)?([1-9]\d*)\}", m =>
                    int.TryParse(m.Groups[2].Value, out int n) && n <= oldCount
                        ? $"{{{m.Groups[1].Value}{Map(n - 1) + 1}}}" : m.Value);
        }
        finally { editing = true; }
        ShowCardPage(to, true, expanded);
    }

    private async Task PickCardItem(SkillCardEditor editor)
    {
        if (root.Length == 0) { MessageBox.Show(this, "请先在主窗口选择游戏目录，或直接填写道具编号。"); return; }
        var row = new EffectRow(CreationKind.Skill, new("carry", 1, 0)) { ItemId = editor.ReferenceText };
        row.PropertyChanged += (_, _) => editor.ReferenceText = row.ItemId;
        await OpenPicker(row);
    }

    private void ImportCards(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "追加本地技能效果 · 不更改当前素材", Filter = FileFilter };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            CapturePage();
            var effects = CreationSession.ImportEffects(dialog.FileName);
            int start = cardItems.Count;
            cardItems.AddRange(effects);
            ShowCardPage(start, true);
            Status.Text = $"已从 {dialog.SafeFileName} 追加 {effects.Length} 项效果，名称、说明和素材保持不变。";
        }
        catch (Exception ex) { Report(ex); }
    }

    private void SavePlanFile(object sender, RoutedEventArgs e)
    {
        if (validPlan is not { } plan) return;
        string name = string.Concat(plan.Name.Split(Path.GetInvalidFileNameChars()));
        var dialog = new SaveFileDialog
        {
            Title = "保存完整技能方案", Filter = FileFilter, DefaultExt = ".json",
            FileName = planPath && path != null ? path : $"技能方案-{name}.json"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            CreationSession.SavePlan(dialog.FileName, plan);
            baseline = plan.ToJson();
            planPath = true;
            path = dialog.FileName;
            SourceName.Text = path;
            SourceName.ToolTip = path;
            Status.Text = $"已保存全部 {plan.Cards.Length} 项效果及素材。技能库和游戏文件未变。";
        }
        catch (Exception ex) { Report(ex); }
    }

    private Creation ReadCardSkill()
    {
        CapturePage();
        var plan = cardSource! with
        {
            Name = DraftName.Text, Description = Body.Text.ReplaceLineEndings("\n"), Notice = Notice.Text.ReplaceLineEndings("\n"),
            Cards = cardItems.ToArray(), Icon = icon, SlashIcon = slashIcon, Cast = castFx, Hit = hitFx,
            ShowEffects = ShowEffects.IsChecked == true, Highlight = Highlight.IsChecked == true,
            NeedsSpecialUi = SpecialUi.IsChecked == true
        };
        plan.Validate();
        validPlan = plan;
        var work = plan.ToCreation();
        var reopened = SkillPlan.FromCreation(work);
        canRoundTrip = reopened.Cards.SequenceEqual(plan.Cards) && reopened.InactiveCritical == plan.InactiveCritical;
        var stack = work.Stack;
        bool active = stack?.Active != null;
        if (activeMode != active || stackMode != (stack != null) || Linked != (stack?.Slash != null))
            simulated = null;
        stackMode = stack != null;
        activeMode = active;
        editing = false;
        try
        {
            BindSlash.IsChecked = stack?.Slash != null;
            SlashName.Text = stack?.Slash?.Name ?? "";
            SimulationLabel.Text = active ? "施放模拟" : "Buff 栏模拟";
            CastArea.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { editing = true; }
        return work;
    }

    private void SwitchSkillForm(object sender, RoutedEventArgs e)
    {
        if (valid is not { Stack: not null } work || CardMode && !canRoundTrip) return;
        bool unchanged = baseline != null && baseline == CurrentJson();
        bool savedAsPlan = planPath;
        bool sync = SyncSlash.IsChecked == true;
        string title = SourceName.Text;
        ShowDraft(work, path, mounted: true, quick: CardMode);
        SourceName.Text = title;
        planPath = savedAsPlan;
        if (!unchanged) baseline = null;
        if (sync && SyncSlashOptions.IsEnabled) SyncSlash.IsChecked = true;
    }

    private void UpdateCardPreview()
    {
        SwitchForm.Visibility = valid?.Stack != null && (!CardMode || canRoundTrip)
            ? Visibility.Visible : Visibility.Collapsed;
        SwitchForm.Content = CardMode ? "切换到快捷表单 · 调整叠层、状态或绑定连斩" : "返回效果卡 · 继续添加效果";
        PlanPreview.Visibility = Visibility.Collapsed;
        if (!CardMode) return;
        Save.Content = canRoundTrip ? "保存技能…" : "保存方案…";
        SaveAsPlan.Visibility = canRoundTrip ? Visibility.Visible : Visibility.Collapsed;
        CardAssetHint.Text = "AI 生成或本地导入图标与特效。两个图标独立，施放和命中特效共用。"
            + (castFx == null ? "" : " 已设置施放。") + (hitFx == null ? "" : " 已设置命中。");
        if (valid == null) stackMode = activeMode = false;
        if (valid == null && validPlan is { } plan)
        {
            PreviewBody.Text = plan.Description;
            PlanText.Text = plan.Summary();
            PlanPreview.Visibility = plan.Cards.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        OrdinaryOptions.Visibility = stackMode && Notice.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ParameterHint.Text = stackMode ? "通过插入参数引用叠层或招式数值。停用效果后请核对说明。"
            : "普通技能可用 {1} 引用数值，用 {效果1} 引用整项说明。排序时引用会自动更新。";
    }
}
