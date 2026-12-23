using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Workshop.Core;

namespace Workshop.Desktop;

/// <summary>编辑一条独立效果。筛选目录只改变候选项，确定新效果后才重置参数。</summary>
public partial class SkillCardEditor : UserControl
{
    private bool updating = true;
    private SkillMode mode;
    private string[] matches = [];

    public event EventHandler? Changed;
    public event EventHandler? RemoveRequested;
    public event EventHandler? CopyRequested;
    public event EventHandler? MoveUpRequested;
    public event EventHandler? MoveDownRequested;
    public event EventHandler? PickItemRequested;

    public int Number
    {
        get;
        set
        {
            field = value;
            Badge.Text = value.ToString("00");
            MoveUp.IsEnabled = value > 1;
        }
    }

    public bool Expanded
    {
        get => OpenCard.IsChecked == true;
        set => OpenCard.IsChecked = value;
    }

    public string ReferenceText
    {
        get => ReferenceBox.Text;
        set => ReferenceBox.Text = value;
    }

    public SkillCardEditor(SkillCard card)
    {
        mode = SkillCatalog.Mode(card.Effect);
        InitializeComponent();
        Number = 1;
        Category.ItemsSource = SkillCatalog.Modes.Select(m => m.Group).Distinct().Prepend("全部分类").ToArray();
        Category.SelectedIndex = 0;
        FilterEffects();
        ShowCard(card);
        updating = false;
    }

    private void FilterEffects()
    {
        string filter = SearchBox.Text.Trim();
        matches = SkillCatalog.Modes.Where(m => Category.SelectedIndex == 0 || m.Group == Category.SelectedItem as string)
            .Where(m => filter.Length == 0 ||
                $"{m.Name} {m.First} {m.Second} {m.Example}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Name).ToArray();
        // 收窄分类时仍显示原选择，避免在搜索过程中丢掉已填写的参数。
        bool keep = !matches.Contains(mode.Name);
        EffectBox.ItemsSource = keep ? matches.Prepend(mode.Name).ToArray() : matches;
        EffectBox.SelectedItem = mode.Name;
        ResultCount.Text = matches.Length == 0 ? "无匹配，保留原项" :
            keep ? $"原项及 {matches.Length} 项匹配" : $"效果单选 · {matches.Length} 项";
    }

    private void SearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) SearchBox.Clear();
        else if (e.Key == Key.Enter && matches.Length == 1) EffectBox.SelectedItem = matches[0];
        else return;
        e.Handled = true;
    }

    private static void Choose(ComboBox box, string key, string? selection = null)
    {
        var choices = SkillCatalog.Options(key);
        box.ItemsSource = choices;
        box.SelectedItem = selection ?? choices[0];
        if (box.SelectedIndex < 0) throw new InvalidDataException($"“{selection}”不在“{key}”选项内。");
    }

    private void ShowCard(SkillCard card)
    {
        mode = SkillCatalog.Mode(card.Effect);
        Title.Text = mode.Name;
        Choose(TriggerBox, "触发时点", card.Trigger);
        Choose(TargetBox, "对象", card.Target);
        Choose(ScopeBox, card.Target, card.Scope);
        Choose(FirstBox, mode.First, card.First);
        Choose(SecondBox, mode.Second, card.Second);
        FirstLabel.Text = mode.First;
        SecondLabel.Text = mode.Second;
        Value1.Text = card.Value1.ToString();
        Value2.Text = card.Value2.ToString();
        Value3.Text = card.Value3.ToString();
        ReferenceText = card.Reference;
        CountBox.Text = card.Count.ToString();
        Chance.Text = card.Chance.ToString();
        Rounds.Text = card.Rounds.ToString();
        TurnCost.Text = card.TurnCost.ToString();
        Interval.Text = card.Interval.ToString();
        ConditionBox.Text = card.Condition;
        Hint.Text = mode.Hint;
        Example.Text = "示例　" + mode.Example;
        Support.Text = "挂载示例　" + SkillCatalog.Usage(mode.Name);
        UpdateFields();
        UpdateTrigger(card.Trigger);
        Advanced.IsExpanded = card.Interval != 1 || card.Condition.Length != 0 || card.Rounds != 1 ||
            card.Chance != 100 || card.TurnCost != 0 || card.Count != 1;
        UpdateSummary();
    }

    private void UpdateFields()
    {
        string first = (string)FirstBox.SelectedItem;
        string second = (string)SecondBox.SelectedItem;
        bool Show(int index) => SkillCatalog.Visible(mode.Name, first, second, index);

        void ShowValue(int index, StackPanel field, TextBlock label, TextBox input)
        {
            bool show = Show(index);
            field.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            label.Text = SkillCatalog.Label(mode, first, second, index);
            if (!show) input.Clear();
        }

        ShowValue(1, Field1, Label1, Value1);
        ShowValue(2, Field2, Label2, Value2);
        ShowValue(3, Field3, Label3, Value3);
        ReferenceField.Visibility = Show(4) ? Visibility.Visible : Visibility.Collapsed;
        if (!Show(4)) ReferenceBox.Clear();
        bool carry = mode.Name == "入场携带" && second == "指定道具";
        ReferenceLabel.Text = carry ? "道具编号" : mode.Reference;
        PickItem.Visibility = carry ? Visibility.Visible : Visibility.Collapsed;
        bool native = mode.Name == "施加状态" && first == "原生状态";
        NativeState.Visibility = native ? Visibility.Visible : Visibility.Collapsed;
        if (native)
        {
            NativeState.ItemsSource = ActiveState.Options.Select(o => o.Name);
            NativeState.SelectedItem = ReferenceText;
        }
    }

    private void UpdateTrigger(string trigger)
    {
        IntervalLabel.Text = trigger switch
        {
            "入层" => "触发间隔（层）",
            "回合" => "触发间隔（轮）",
            _ => "触发间隔（次）"
        };
        TurnCost.IsEnabled = trigger == "主动";
        TriggerNote.Text = "触发条件（选填）　" + SkillCatalog.TriggerHint(trigger);
        bool kill = trigger == "击杀" && mode.Name is "层数变化" or "能量收支";
        KillChoice.Visibility = kill ? Visibility.Visible : Visibility.Collapsed;
        if (kill)
        {
            KillChoice.ItemsSource = new[] { "普通怪", "首领" };
            KillChoice.SelectedItem = ConditionBox.Text;
        }
        TriggerBox.ToolTip = TriggerNote.Text;
    }

    private void UpdateSummary()
    {
        string scope = ConditionBox.Text.Length > 0 ? ConditionBox.Text : (string)ScopeBox.SelectedItem;
        Summary.Text = $"{TriggerBox.SelectedItem} · {scope}";
        string targets = CountBox.Text == "0" ? "全部目标" : $"{CountBox.Text} 个目标";
        ParameterSummary.Text = $"{Chance.Text}% · {targets} · {Rounds.Text} 轮";
    }

    private void OnSelection(object sender, SelectionChangedEventArgs e)
    {
        if (updating || e.Source is not ComboBox box || box.SelectedItem is not string value) return;
        updating = true;
        try
        {
            if (box == Category)
            {
                FilterEffects();
                return;
            }
            if (box == EffectBox)
            {
                if (mode.Name == value) return;
                ShowCard(SkillCatalog.Default(value));
                FilterEffects();
            }
            else if (box == TargetBox)
            {
                Choose(ScopeBox, value);
                CountBox.Text = "1";
            }
            else if (box == TriggerBox)
            {
                ConditionBox.Clear();
                Interval.Text = "1";
                if (value != "主动") TurnCost.Text = "0";
                UpdateTrigger(value);
                Advanced.IsExpanded = true;
            }
            else if (box == KillChoice) ConditionBox.Text = value;
            else if (box == NativeState) ReferenceText = value;
            else if (box == FirstBox || box == SecondBox)
            {
                if (box == SecondBox && mode.Name == "入场携带") ReferenceBox.Clear();
                UpdateFields();
            }
        }
        finally { updating = false; }
        Notify();
    }

    private void OnText(object sender, TextChangedEventArgs e)
    {
        if (updating) return;
        if (e.Source == ConditionBox && KillChoice.SelectedItem as string != ConditionBox.Text)
            KillChoice.SelectedIndex = -1;
        if (e.Source == ReferenceBox && NativeState.SelectedItem as string != ReferenceText)
            NativeState.SelectedIndex = -1;
        if (e.Source == SearchBox)
        {
            updating = true;
            try { FilterEffects(); }
            finally { updating = false; }
            return;
        }
        Notify();
    }

    private void Notify()
    {
        UpdateSummary();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>从文本读取当前输入，避免将空值或录入错误替换为上次有效值。</summary>
    public SkillCard Read()
    {
        int ReadInt(TextBox input, string label) => int.TryParse(input.Text, out int n) ? n :
            throw new InvalidDataException($"效果 {Number} 的“{label}”需要填写整数。");
        int? Optional(TextBox input, int index) => string.IsNullOrWhiteSpace(input.Text) ? null :
            ReadInt(input, mode.Labels[index]);
        return new SkillCard(mode.Name, (string)TriggerBox.SelectedItem, (string)TargetBox.SelectedItem,
            (string)ScopeBox.SelectedItem, (string)FirstBox.SelectedItem, (string)SecondBox.SelectedItem,
            Optional(Value1, 0), Optional(Value2, 1), Optional(Value3, 2), ReferenceText,
            ReadInt(CountBox, "目标数量"), ReadInt(Chance, "触发概率"), ReadInt(Rounds, "执行轮数"),
            ReadInt(TurnCost, "消耗回合数"), ReadInt(Interval, "触发间隔"), ConditionBox.Text);
    }

    // 纵向浏览多张卡片时，滚轮不应误改刚选中的效果。
    private void ScrollPastChoice(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ComboBox { IsDropDownOpen: false, IsKeyboardFocusWithin: true }) return;
        e.Handled = true;
        RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    private void OnMoveUp(object sender, RoutedEventArgs e) => MoveUpRequested?.Invoke(this, EventArgs.Empty);
    private void OnMoveDown(object sender, RoutedEventArgs e) => MoveDownRequested?.Invoke(this, EventArgs.Empty);
    private void OnCopy(object sender, RoutedEventArgs e) => CopyRequested?.Invoke(this, EventArgs.Empty);
    private void OnRemove(object sender, RoutedEventArgs e) => RemoveRequested?.Invoke(this, EventArgs.Empty);
    private void OnPickItem(object sender, RoutedEventArgs e) => PickItemRequested?.Invoke(this, EventArgs.Empty);
}
