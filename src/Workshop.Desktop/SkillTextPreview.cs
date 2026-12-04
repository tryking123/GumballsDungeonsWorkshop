using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Workshop.Core;

namespace Workshop.Desktop;

/// <summary>将游戏高亮和工坊词条说明呈现为可换行的正文。</summary>
public sealed class SkillTextPreview : TextBlock
{
    private static readonly Regex Markup = new(@"(\[blue\]|\[-\]|⟦[^⟧]+⟧)");

    public SkillTextPreview()
    {
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is SkillText previous)
                PropertyChangedEventManager.RemoveHandler(previous, Update, nameof(SkillText.Preview));
            if (e.NewValue is SkillText current)
                PropertyChangedEventManager.AddHandler(current, Update, nameof(SkillText.Preview));
            ShowText();
        };
    }

    private void Update(object? sender, PropertyChangedEventArgs e) => ShowText();

    private void ShowText()
    {
        Inlines.Clear();
        if (DataContext is not SkillText draft) return;
        bool blue = false;
        foreach (var (text, note) in draft.Parts())
        {
            foreach (var part in Markup.Split(text))
            {
                if (part == "[blue]") { blue = true; continue; }
                if (part == "[-]") { blue = false; continue; }
                if (part.Length == 0) continue;
                var run = new Run(part);
                string hint = note;
                if (hint.Length == 0 && part.StartsWith('⟦') && part.EndsWith('⟧'))
                    hint = "游戏按当前技能效果填入此项。可保留原标记，也可用固定文字或自定义参数替换。";
                if (blue || !string.IsNullOrWhiteSpace(hint)) run.Foreground = Brushes.RoyalBlue;
                if (!string.IsNullOrWhiteSpace(hint))
                {
                    run.FontWeight = FontWeights.SemiBold;
                    run.ToolTip = new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };
                    ToolTipService.SetShowDuration(run, 30000);
                }
                Inlines.Add(run);
            }
        }
    }
}
