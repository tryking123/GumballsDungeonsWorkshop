using System.Windows;
using System.Windows.Controls;
using Workshop.Core;

namespace Workshop.Desktop;

public partial class CreationWindow
{
    private string slashIcon = "";
    private int lastSlashFloor = -1;
    private bool Linked => stackMode && !activeMode && BindSlash.IsChecked == true;
    private TextBox[] SlashInputs => Linked ? [SlashName, SlashHits, SlashBase, SlashGain, SlashCost, SlashLifeSteal] : [];

    private void ShowSlash(LinkedSlash? value)
    {
        BindSlash.IsChecked = value != null;
        var slash = value ?? new LinkedSlash();
        SlashName.Text = slash.Name;
        SlashHits.Text = slash.Hits.ToString();
        SlashBase.Text = slash.BasePercent.ToString();
        SlashGain.Text = slash.PerStack.ToString();
        SlashCost.Text = slash.Cost.ToString();
        SlashLifeSteal.Text = slash.LifeSteal.ToString();
        SlashHint.Text = "装备组合的冈布奥出战或灵魂链接后，在迷宫右上角或“魔法书 → 特殊”施放，每层一次。剑气从 0 独立累积至 100，不受被动上限影响。两处素材入口分别编辑图标，共用施放和普攻击中特效。";
        SetSlashIcon(slash.Icon);
    }

    private LinkedSlash? ReadSlash() => !Linked ? null :
        new(SlashName.Text, Read(SlashHits), Read(SlashBase), Read(SlashGain), Read(SlashCost), slashIcon)
        {
            LifeSteal = Read(SlashLifeSteal)
        };

    private void SelectSlashIcon(object sender, RoutedEventArgs e) => ChooseImage("连斩图标", SetSlashIcon);
    private void EditSlashAssets(object sender, RoutedEventArgs e) => ConfigureAssets(slashIcon, SetSlashIcon);
    private void ClearSlashIcon(object sender, RoutedEventArgs e) => SetSlashIcon("");

    private void SwapLinkedIcons(object sender, RoutedEventArgs e)
    {
        if (!SwapIcons.IsEnabled) return;
        (icon, slashIcon) = (slashIcon, icon);
        (IconPreview.Source, SlashIconPreview.Source) = (SlashIconPreview.Source, IconPreview.Source);
        RefreshPreview();
        Status.Text = "已对调草稿中的被动和主动图标。技能参数和特效保持不变。";
    }

    private void SetSlashIcon(string data)
    {
        SlashIconPreview.Source = StackIcon.Preview(data);
        slashIcon = data;
        NoSlashIcon.Visibility = data.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveSlashIcon.IsEnabled = data.Length != 0;
        RefreshPreview();
    }

    private void UpdateSlash(object sender, RoutedEventArgs e)
    {
        if (editing && valid?.Stack is { Slash: not null } stack)
            EstimateSlash(stack, stack.Stacks(descended, kills, bosses));
    }

    private void FillEnergy(object sender, RoutedEventArgs e)
    {
        if (valid?.Stack is not { Slash: not null } stack) return;
        UpdateBalance(stack, 100);
        UpdateSlash(sender, e);
    }

    private void EstimateSlash(StackSkill stack, int count)
    {
        if (stack.Slash is not { } slash) return;
        int energy = Points(stack);
        bool ready = lastSlashFloor != descended;
        SlashStats.Columns = slash.Cost > 0 ? 3 : 2;
        EnergyTest.Visibility = slash.Cost > 0 ? Visibility.Visible : Visibility.Collapsed;
        TestEnergy.Text = $"剑气 {energy}/100";
        SlashAction.IsEnabled = false;
        SlashResult.Text = "";
        if (!int.TryParse(TestAttack.Text, out int attack) || attack < 0 ||
            !int.TryParse(TestMagic.Text, out int magic) || magic < 0)
        {
            SlashEstimate.Text = "模拟攻击和魔力需要填写非负整数。";
            return;
        }
        bool visible = TestTarget.IsChecked == true;
        long current = attack + stack.AttackAt(count);
        try
        {
            long perHit = slash.DamageAt(current, magic, count);
            long total = checked(perHit * slash.Hits);
            long percent = slash.BasePercent + (long)count * slash.PerStack;
            SlashEstimate.Text = $"本层可用 {(ready ? 1 : 0)}/1  ·  当前攻击 {current}\n"
                + $"每斩按 {percent}% 结算，不受普攻暴击率影响。\n"
                + $"每斩 {perHit}，{slash.Hits} 斩全中估算 {total}。";
            if (slash.LifeSteal > 0)
            {
                long heal = (long)((decimal)total * slash.LifeSteal / 100);
                SlashEstimate.Text += $"\n吸血率 {slash.LifeSteal}%。若敌人共损失 {total} 点生命，预计回复 {heal} 点。"
                    + "超出敌人剩余生命的伤害不计入，回血可超过自身面板生命上限。";
            }
        }
        catch (OverflowException) { SlashEstimate.Text = "超出模拟范围，请调低属性或重置层数。"; return; }
        SlashAction.IsEnabled = ready && visible && energy >= slash.Cost;
        SlashResult.Text = !ready ? "本层已使用。进入下一层后恢复次数。" :
            !visible ? "没有可见目标，不能施放。" :
            energy < slash.Cost ? $"还差 {slash.Cost - energy} 点剑气。" :
            slash.Cost == 0 ? "每层可用一次，保留被动层数。" : $"本次消耗 {slash.Cost} 剑气，保留被动层数。";
    }

    private void PerformSlash(object sender, RoutedEventArgs e)
    {
        if (!SlashAction.IsEnabled || valid?.Stack is not { Slash: { } slash } stack) return;
        lastSlashFloor = descended;
        if (slash.Cost > 0) UpdateBalance(stack, Points(stack) - slash.Cost);
        UpdateSlash(sender, e);
        SlashResult.Text = $"已模拟 1 回合内完成 {slash.Hits} 斩，本回合自身无敌。下层恢复次数。";
    }
}
