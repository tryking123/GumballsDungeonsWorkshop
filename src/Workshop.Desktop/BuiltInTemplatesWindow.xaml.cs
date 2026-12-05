using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class BuiltInTemplatesWindow : Window
{
    private sealed record TemplateChoice(Creation Work)
    {
        public string Label => Work.Stack?.Slash is { } slash ? $"{Work.Name}＋{slash.Name}" : Work.Name;
    }

    private TemplateChoice? previewed;

    public BuiltInTemplatesWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        try
        {
            Templates.ItemsSource = BuiltInTemplates.Read().Select(work => new TemplateChoice(work)).ToArray();
            Templates.Focus();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            Status.Text = "无法读取内置模板。 " + ex.Message;
        }
    }

    private void SelectTemplate(object sender, SelectionChangedEventArgs e)
    {
        previewed = null;
        PreviewPrompt.Visibility = Visibility.Visible;
        PreviewScroll.Visibility = Visibility.Collapsed;
        PreviewButton.IsEnabled = Templates.SelectedItem is TemplateChoice;
        ImportButton.IsEnabled = false;
        Status.Text = "导入后可在个人库中选用。";
    }

    private void Preview(object sender, RoutedEventArgs e)
    {
        if (Templates.SelectedItem is not TemplateChoice template) return;
        var work = template.Work;
        PreviewTitle.Text = template.Label;
        PreviewKind.Text = work.Equipment is { } gear ? EquipmentDesign.SlotName(gear.Slot) : "专属技能";
        PrimaryIcon.Source = StackIcon.Preview(work.Equipment?.Icon ?? work.Stack?.Icon ?? "");
        SecondaryIcon.Source = StackIcon.Preview(work.Stack?.Slash?.Icon ?? "");
        PrimaryArt.Visibility = PrimaryIcon.Source == null ? Visibility.Collapsed : Visibility.Visible;
        SecondaryArt.Visibility = SecondaryIcon.Source == null ? Visibility.Collapsed : Visibility.Visible;
        PrimaryLabel.Text = work.Name;
        SecondaryLabel.Text = work.Stack?.Slash?.Name ?? "";
        AutomationProperties.SetName(PrimaryIcon, PrimaryLabel.Text + "图标");
        AutomationProperties.SetName(SecondaryIcon, SecondaryLabel.Text + "图标");
        string body = work.Display(1).Replace("[blue]", "", StringComparison.Ordinal).Replace("[-]", "", StringComparison.Ordinal);
        PreviewBody.Text = work.ShowEffects ? body : body + "\n\n" + work.EffectsAt(1);
        PreviewPrompt.Visibility = Visibility.Collapsed;
        PreviewScroll.Visibility = Visibility.Visible;
        PreviewScroll.ScrollToTop();
        previewed = template;
        ImportButton.IsEnabled = true;
    }

    private void Import(object sender, RoutedEventArgs e)
    {
        if (previewed is not { } template || !ReferenceEquals(Templates.SelectedItem, template)) return;
        try
        {
            BuiltInTemplates.Import(template.Work);
            ImportButton.IsEnabled = false;
            Status.Text = template.Work.Kind == CreationKind.Skill
                ? "已导入个人技能库，可在冈布奥的专属技能中选择。"
                : "已导入个人物品库，可在出战携带、技能携带和地图掉落中选择。";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status.Text = "导入失败。 " + ex.Message;
        }
    }
}
