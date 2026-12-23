using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class CreationWindow
{
    private bool stackMode;
    private bool activeMode;
    private string icon = "";
    private SkillFx? castFx, hitFx;
    private int descended, kills, bosses;
    private int paidFloors, paidKills, paidBosses, balance, remaining;
    private StackSkill? simulated;
    private bool implicitChance;
    private TextBox[] StackInputs => activeMode
        ? [Initial, Interval, FloorGain, MonsterGain, BossGain, StackCap, Cost, StateName, Turns, Power]
        : [Initial, Interval, FloorGain, MonsterGain, BossGain, StackCap, Attack, CritChance, CritBase, CritGain, .. SlashInputs];

    private void NewPassive(object sender, RoutedEventArgs e)
    {
        if (CanDiscard()) ShowDraft(Creation.NewPassive());
    }

    private void NewActive(object sender, RoutedEventArgs e)
    {
        if (CanDiscard()) ShowDraft(Creation.NewActive());
    }

    private void NewStackSkill(object sender, RoutedEventArgs e) => Example(false);

    private void NewLinkedSkill(object sender, RoutedEventArgs e) => Example(true);

    private void Example(bool linked)
    {
        if (!CanDiscard()) return;
        Creation example;
        try { example = CreationSession.Example(linked); }
        catch (Exception ex)
        {
            ShowDraft(linked ? Creation.NewLinkedSkill() : Creation.NewStackSkill());
            Status.Text = $"未能读取个人模板中的图标，可手动选择。{ex.Message}";
            return;
        }
        ShowDraft(example);
    }

    private void ShowStack(StackSkill? stack)
    {
        stackMode = stack != null;
        activeMode = stack?.Active != null;
        simulated = null;
        castFx = stack?.Cast;
        hitFx = stack?.Hit;
        ShowSlash(stack?.Slash);
        SetIcon(stack?.Icon ?? "");
        StackFields.Visibility = stackMode ? Visibility.Visible : Visibility.Collapsed;
        EffectHeader.Visibility = EffectColumns.Visibility = EffectList.Visibility =
            OrdinaryOptions.Visibility = stackMode ? Visibility.Collapsed : Visibility.Visible;
        ParameterHint.Text = stackMode
            ? "技能 1–5 级使用同一规则。插入参数可联动数值，停用效果后请核对文案。"
            : "用 {1} 引用第一项的数值，用 {效果1} 引用整项说明。修改说明不会改变结算。";
        Save.Content = stackMode ? "保存模板…" : "保存草稿…";
        if (stack == null) return;
        KindTitle.Text = activeMode ? "主动专属技能" : "叠层专属技能";
        RuleLabel.Text = activeMode ? "点数规则" : "叠层规则";
        SimulationLabel.Text = activeMode ? "施放模拟" : "Buff 栏模拟";
        IconLabel.Text = activeMode ? "主动技能图标" : "被动图标";
        PassiveHeader.Visibility = PassiveFields.Visibility = activeMode ? Visibility.Collapsed : Visibility.Visible;
        ActiveFields.Visibility = CastArea.Visibility = activeMode ? Visibility.Visible : Visibility.Collapsed;
        StackHint.Text = activeMode
            ? "奖励填 0 可停用该项。更改规则后重置模拟，原卷轴的状态名不变。"
            : "暴击率填 0–100。普攻命中后按此概率触发，暴击伤害倍率每层增加指定的百分点。关闭普攻暴击后保留设置。";
        Initial.Text = stack.Initial.ToString();
        Interval.Text = stack.Interval.ToString();
        FloorGain.Text = stack.FloorGain.ToString();
        MonsterGain.Text = stack.MonsterGain.ToString();
        BossGain.Text = stack.BossGain.ToString();
        StackCap.Text = stack.Cap.ToString();
        Attack.Text = stack.Attack.ToString();
        Critical.IsChecked = stack.Critical;
        implicitChance = stack.CritChance == null;
        CritChance.Text = (stack.CritChance ?? 100).ToString();
        CritBase.Text = stack.CritBase.ToString();
        CritGain.Text = stack.CritGain.ToString();
        if (stack.Active is { } state)
        {
            State.ItemsSource = ActiveState.Options;
            State.SelectedItem = ActiveState.Options.First(o => o.Id == state.StateId);
            StateName.Text = state.Name;
            Cost.Text = state.Cost.ToString();
            Turns.Text = state.Turns.ToString();
            Power.Text = state.Power.ToString();
        }
    }

    private static int Read(TextBox box) => int.TryParse(box.Text, out int value) ? value :
        throw new InvalidDataException($"“{AutomationProperties.GetName(box)}”需要填写整数。");

    private StackSkill ReadStack()
    {
        ActiveState? active = null;
        if (activeMode)
        {
            if (State.SelectedItem is not StateOption option) throw new InvalidDataException("请选择原卷轴状态。");
            active = new(Read(Cost), option.Id, StateName.Text, Read(Turns), Read(Power));
        }
        int chance = Read(CritChance);
        return new(Read(Initial), Read(Interval), Read(FloorGain), Read(MonsterGain), Read(BossGain),
            Read(Attack), Read(CritBase), Read(CritGain), icon)
        {
            // 未填写概率的旧模板仍按 100% 展示，保持作品编号和原始格式。
            CritChance = implicitChance && chance == 100 ? null : chance,
            Cap = Read(StackCap), Critical = Critical.IsChecked == true, Active = active, Slash = ReadSlash(),
            Cast = activeMode || Linked ? castFx : null, Hit = hitFx
        };
    }

    private void SelectIcon(object sender, RoutedEventArgs e) => ChooseImage(IconLabel.Text, SetIcon);

    private void ChooseImage(string label, Action<string> set)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择" + label,
            Filter = "PNG 或 JPG 图片 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
        };
        if (dialog.ShowDialog(this) != true) return;
        try { set(StackIcon.Load(dialog.FileName)); }
        catch (Exception ex) { Report(ex); }
    }

    private void ClearIcon(object sender, RoutedEventArgs e) => SetIcon("");

    private void EditAssets(object sender, RoutedEventArgs e) => ConfigureAssets(icon, SetIcon);

    private void ConfigureAssets(string current, Action<string> set)
    {
        bool hasAction = CardMode || activeMode || Linked;
        var window = new SkillAssetsWindow(current, hasAction ? castFx : null, hitFx, hasAction) { Owner = this };
        if (window.ShowDialog() != true) return;
        if (hasAction) castFx = window.Cast;
        hitFx = window.Hit;
        set(window.IconData);
    }

    private void SetIcon(string data)
    {
        IconPreview.Source = StackIcon.Preview(data);
        icon = data;
        NoIcon.Visibility = data.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveIcon.IsEnabled = data.Length != 0;
        RefreshPreview();
    }

    private void Simulate(object sender, RoutedEventArgs e)
    {
        if (valid?.Stack is not { } stack) return;
        switch ((string)((Button)sender).Tag)
        {
            case "floor": descended++; break;
            case "interval" when stack.Interval > 0: descended += stack.Interval - descended % stack.Interval; break;
            case "monster": kills++; break;
            case "boss": bosses++; break;
            case "cast" when stack.Active is { } state && Cast.IsEnabled:
                // 从上次施放后的余额继续累积，已溢出上限的点数不会在施放后归还。
                UpdateBalance(stack, Points(stack) - state.Cost);
                remaining = state.Turns;
                break;
            case "turn" when remaining > 0: remaining--; break;
            case "reset": simulated = null; break;
        }
        ShowSimulation(stack);
    }

    private void UpdateBalance(StackSkill stack, int points)
    {
        balance = points;
        paidFloors = stack.Interval == 0 ? descended : descended - descended % stack.Interval;
        paidKills = kills;
        paidBosses = bosses;
    }

    private int Points(StackSkill stack) => (stack with { Initial = balance, Cap = stack.Slash == null ? stack.Cap : 100 })
        .Stacks(descended - paidFloors, kills - paidKills, bosses - paidBosses);

    private void ShowSimulation(StackSkill stack)
    {
        if (simulated == null || (activeMode && (simulated with { Icon = stack.Icon, Cast = stack.Cast, Hit = stack.Hit }) != stack))
        {
            descended = kills = bosses = paidFloors = paidKills = paidBosses = remaining = 0;
            balance = activeMode ? stack.Initial : 0;
            lastSlashFloor = -1;
        }
        else if (stack.Slash != null && (simulated.Slash == null || simulated.Interval != stack.Interval ||
            simulated.FloorGain != stack.FloorGain || simulated.MonsterGain != stack.MonsterGain ||
            simulated.BossGain != stack.BossGain))
            paidFloors = paidKills = paidBosses = balance = 0;
        simulated = stack;
        int count = activeMode ? Points(stack) : stack.Stacks(descended, kills, bosses);
        Badge.Text = count.ToString();
        NextReward.IsEnabled = stack.FloorGain > 0 && stack.Interval > 0;
        if (stack.Active is { } state)
        {
            Cast.IsEnabled = remaining == 0 && count >= state.Cost;
            Turn.IsEnabled = remaining > 0;
            Bonuses.Text = $"当前 {count} 点  ·  每次消耗 {state.Cost} 点";
            ActivePreview.Text = remaining == 0 ? "当前无状态" :
                $"{state.Name}  ·  剩余 {remaining} 回合";
            if (count < state.Cost) ActivePreview.Text += $"  ·  还差 {state.Cost - count} 点";
            else if (remaining > 0) ActivePreview.Text += "  ·  状态结束后可再次施放";
            ActivePreview.Text += "\n" + state.Effect;
        }
        else
        {
            string crit = stack.Critical ? $"普攻暴击率 {stack.CritChance ?? 100}%  ·  暴击伤害 {stack.CritAt(count)}%" : "普攻暴击未开启";
            Bonuses.Text = $"{count} 层  ·  攻击 +{stack.AttackAt(count)}\n{crit}";
        }
        Events.Text = $"已下 {descended} 层   /   小怪 {kills}   /   Boss {bosses}";
        AssetSummary.Text = "PNG 或 JPG 居中裁成 64 × 64 圆图，原图不变。"
            + (stack.Cast == null ? "" : " 已绑定施放特效。") + (stack.Hit == null ? "" : " 已绑定普攻击中特效。");
        EstimateSlash(stack, count);
    }
}
