using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

/// <summary>编辑三份独立素材。AI 返回值先预览，只有用户确认时才交回技能草稿。</summary>
public partial class SkillAssetsWindow : Window
{
    private static readonly string[] Providers = ["OpenAI", "DeepSeek", "Compatible"];
    private static readonly string[] Slots = ["图标", "施放特效", "击中特效"];
    private static readonly SkillFx[] Examples =
    [
        new("ring", 86, 230, 196, 800, 4), new("slash", 255, 186, 96, 420, 3),
        new("burst", 217, 152, 255, 660, 10)
    ];

    public string IconData { get; private set; }
    public SkillFx? Cast { get; private set; }
    public SkillFx? Hit { get; private set; }
    private readonly bool standalone;
    private readonly HashSet<int> changed = [];
    private readonly string[] prompts = ["", "", ""];
    private int promptSlot = -1;
    private CancellationTokenSource? request;
    private int Index => Slot.SelectedIndex;
    private bool EditingIcon => Index == 0;
    private SkillFx? CurrentFx => Index == 1 ? Cast : Hit;
    private string Service => Providers[Provider.SelectedIndex];
    private bool ImageMode => EditingIcon && Method.SelectedIndex == 1 && Service != "DeepSeek";

    public SkillAssetsWindow() : this("", null, null, true) => standalone = true;

    public SkillAssetsWindow(string icon, SkillFx? cast, SkillFx? hit, bool active)
    {
        IconData = icon;
        Cast = cast;
        Hit = hit;
        InitializeComponent();
        CastSlot.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        CastSlot.IsEnabled = active;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }

    private void Start(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        UseAssets.Visibility = standalone ? Visibility.Collapsed : Visibility.Visible;
        Presets.ItemsSource = new[] { "青色光环", "金色斩击", "紫色迸发" };
        Presets.SelectedIndex = 0;
        Pattern.ItemsSource = new[] { "光环", "斩击", "迸发" };
        Provider.ItemsSource = new[] { "OpenAI · GPT", "DeepSeek", "兼容服务" };
        Slot.SelectedIndex = 0;
        Status.Text = standalone ? "可单独导出图标或特效，在技能编辑窗口导入。" : "确认后仅更新技能草稿，游戏配置不变。";
        try { Provider.SelectedIndex = Math.Max(0, Array.IndexOf(Providers, AiSettings.LastProvider)); }
        catch (Exception) { Provider.SelectedIndex = 0; Status.Text = "未能读取上次使用的服务商。"; }
    }

    private void ProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Provider.SelectedIndex < 0) return;
        Address.Clear();
        ChatModel.Clear();
        ImageModel.Clear();
        ClearKey();
        Address.IsReadOnly = Service != "Compatible";
        ImageModelRow.Visibility = Service == "DeepSeek" ? Visibility.Collapsed : Visibility.Visible;
        Method.IsEnabled = Service != "DeepSeek";
        Method.SelectedIndex = Service == "OpenAI" ? 1 : 0;
        try
        {
            var profile = AiSettings.Load(Service);
            Address.Text = profile.BaseUrl;
            ChatModel.Text = profile.Model;
            ImageModel.Text = profile.ImageModel;
            KeyInput.Password = AiSettings.ReadKey(profile) ?? "";
            Remember.IsChecked = KeyInput.Password.Length > 0;
        }
        catch (Exception) { Status.Text = "无法读取该服务配置或已存的密钥，请核对后重新保存。"; }
    }

    private void ClearKey()
    {
        KeyInput.Clear();
        Remember.IsChecked = false;
    }

    private void AddressChanged(object sender, TextChangedEventArgs e) => ClearKey();

    private AiProfile Profile() => new(Service, Address.Text.Trim(), ChatModel.Text.Trim(), ImageModel.Text.Trim());

    private void SaveConfig(object sender, RoutedEventArgs e)
    {
        if (Remember.IsChecked == true && KeyInput.Password.Length == 0)
        {
            Status.Text = "请填写 API 密钥，或取消记住密钥。";
            return;
        }
        try
        {
            AiSettings.Save(Profile(), Remember.IsChecked == true ? KeyInput.Password : null);
            Status.Text = Remember.IsChecked == true ? "配置与密钥已保存在本机。" : "配置已保存在本机，未保留该服务密钥。";
        }
        catch (Exception ex) { Status.Text = "无法保存配置。 " + ex.Message; }
    }

    private void ForgetKey(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "删除当前服务商保存在本机的密钥？", "删除密钥", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            AiSettings.Save(AiSettings.Load(Service), null);
            ClearKey();
            Status.Text = "已移除本机保存的该服务密钥。";
        }
        catch (Exception) { Status.Text = "未能删除密钥，请检查本机配置。"; }
    }

    private void SlotChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Index < 0) return;
        if (promptSlot >= 0) prompts[promptSlot] = Prompt.Text;
        promptSlot = Index;
        Prompt.Text = prompts[Index];
        PassivePrompt.Visibility = Index == 1 ? Visibility.Collapsed : Visibility.Visible;
        SlashPrompt.Visibility = Index == 2 ? Visibility.Collapsed : Visibility.Visible;
        ImportButton.Content = EditingIcon ? "导入图片…" : "导入特效…";
        Method.Visibility = EditingIcon ? Visibility.Visible : Visibility.Collapsed;
        GenerateButton.Content = "使用 AI 生成" + Slots[Index] + "…";
        PromptHint.Text = EditingIcon ? "描述主体、颜色和风格。请勿输入私人资料或密钥。" :
            "对话模型可生成光环、斩击或迸发。描述颜色、速度和数量。";
        RefreshPreview();
    }

    private void FillExample(object sender, RoutedEventArgs e)
    {
        string text = Index switch
        {
            1 => "无敌斩施放成功时，向外扩散 4 圈青色光环，RGB 86、230、196，持续 800 毫秒。",
            2 => "剑心犹在的普通攻击命中时，闪过 2 道平行金色斩击，RGB 255、195、73，持续 360 毫秒。",
            _ when sender == SlashPrompt => "无敌斩图标，金色与青色剑光交错，轮廓有速度感，主体居中，圆形构图，无文字。",
            _ => "剑心犹在图标，红色弧光凝聚为剑心，深色背景，中心清晰，留出圆形裁切边缘，无文字。"
        };
        if (Prompt.Text.Length > 0 && Prompt.Text != text &&
            MessageBox.Show(this, "用示例替换当前素材描述？", "填入示例", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Prompt.Text = text;
        Prompt.CaretIndex = text.Length;
        Prompt.Focus();
        Status.Text = "已填入示例，可继续修改。确认生成后才会发送。";
    }

    private void RefreshPreview()
    {
        bool present = EditingIcon ? IconData.Length > 0 : CurrentFx != null;
        Icons.Visibility = EditingIcon ? Visibility.Visible : Visibility.Collapsed;
        EffectControls.Visibility = EditingIcon ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = present ? Visibility.Collapsed : Visibility.Visible;
        Replay.IsEnabled = ExportButton.IsEnabled = ClearButton.IsEnabled = present;
        BigIcon.Source = EditingIcon ? StackIcon.Preview(IconData) : null;
        Scene.Show(EditingIcon ? null : CurrentFx);
        if (!EditingIcon)
        {
            var value = CurrentFx ?? Examples[0];
            Pattern.SelectedIndex = Array.FindIndex(Examples, preset => preset.Pattern == value.Pattern);
            FxColor.Text = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
            FxTime.Text = value.Duration.ToString();
            FxCount.Text = value.Count.ToString();
            TuneError.Text = "";
        }
        Caption.Text = EditingIcon ? "PNG 或 JPG 居中裁成 64 × 64 圆图。左侧放大，右侧为小图。" :
            CurrentFx is { } fx ? Describe(fx) + "\n播放结束后显示静态样张。" : "可离线套用预设或导入特效 JSON。";
        string[] available = Slots.Where((_, i) => i switch { 0 => IconData.Length > 0, 1 => Cast != null, _ => Hit != null }).ToArray();
        Overview.Text = available.Length == 0 ? "" : "已选素材  ·  " + string.Join("、", available);
    }

    private static string Describe(SkillFx fx)
    {
        string name = fx.Pattern switch { "ring" => "光环", "slash" => "斩击", _ => "迸发" };
        return $"{name} × {fx.Count}  ·  #{fx.R:X2}{fx.G:X2}{fx.B:X2}  ·  {fx.Duration} 毫秒";
    }

    private void UpdateAsset(string icon = "", SkillFx? fx = null)
    {
        if (EditingIcon)
        {
            new StackSkill(Icon: icon).Validate();
            IconData = icon;
        }
        else
        {
            fx?.Validate();
            if (Index == 1) Cast = fx;
            else Hit = fx;
        }
        changed.Add(Index);
        RefreshPreview();
    }

    private void Clear(object sender, RoutedEventArgs e)
    {
        UpdateAsset();
        if (standalone) changed.Remove(Index);
        Status.Text = $"已在此窗口清除{Slots[Index]}。";
    }

    private void Play(object sender, RoutedEventArgs e) => Scene.Show(CurrentFx);
    private void Preset(object sender, RoutedEventArgs e) => UpdateAsset(fx: Examples[Presets.SelectedIndex]);

    private void ApplyTuning(object sender, RoutedEventArgs e)
    {
        if (EditingIcon) return;
        string hex = FxColor.Text.Trim();
        if (hex.StartsWith('#')) hex = hex[1..];
        if (Pattern.SelectedIndex < 0) TuneError.Text = "请选择特效样式。";
        else if (hex.Length != 6 || !hex.All(char.IsAsciiHexDigit))
            TuneError.Text = "颜色需要 6 位十六进制数字，例如 #FF9900。";
        else if (!int.TryParse(FxTime.Text, out int duration) || duration is < 150 or > 1200)
            TuneError.Text = "时长需要填写 150–1200 之间的整数，单位为毫秒。";
        else if (!int.TryParse(FxCount.Text, out int count) || count is < 1 or > 12)
            TuneError.Text = "数量需要填写 1–12 之间的整数。";
        else
        {
            byte[] rgb = Convert.FromHexString(hex);
            var fx = new SkillFx(Examples[Pattern.SelectedIndex].Pattern, rgb[0], rgb[1], rgb[2], duration, count);
            Scene.BringIntoView();
            UpdateAsset(fx: fx);
            Status.Text = $"已更新{Slots[Index]}。";
        }
    }

    private void Import(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = EditingIcon ? "图片|*.png;*.jpg;*.jpeg" : "特效|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (EditingIcon) UpdateAsset(StackIcon.Load(dialog.FileName));
            else
            {
                using var stream = File.OpenRead(dialog.FileName);
                if (stream.Length > 4096) throw new InvalidDataException("特效文件不能超过 4 KiB。");
                using var input = new StreamReader(stream, new UTF8Encoding(false, true));
                UpdateAsset(fx: SkillFx.FromJson(input.ReadToEnd()));
            }
            Status.Text = "已导入" + Slots[Index] + "。";
        }
        catch (Exception ex) { Status.Text = "导入失败。 " + ex.Message; }
    }

    private void Export(object sender, RoutedEventArgs e)
    {
        string ext = EditingIcon ? ".png" : ".json";
        var dialog = new SaveFileDialog
        {
            Filter = $"{Slots[Index]}|*{ext}", DefaultExt = ext, FileName = Slots[Index] + ext,
            Title = "导出素材到新文件", OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (!dialog.FileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase) || File.Exists(dialog.FileName))
                throw new IOException($"请指定一个尚不存在的 {ext} 文件。");
            byte[] bytes = EditingIcon ? StackIcon.ToPng(IconData) : Encoding.UTF8.GetBytes(CurrentFx!.ToJson());
            using (var stream = new FileStream(dialog.FileName, FileMode.CreateNew)) stream.Write(bytes);
            if (standalone) changed.Remove(Index);
            Status.Text = "已导出到 " + dialog.FileName;
        }
        catch (Exception ex) { Status.Text = "导出失败。 " + ex.Message; }
    }

    private async void Generate(object sender, RoutedEventArgs e)
    {
        if (request != null) return;
        string prompt = Prompt.Text.Trim();
        if (prompt.Length == 0) { Status.Text = "请先描述要生成的素材。"; Prompt.Focus(); return; }
        var config = Profile();
        string model = ImageMode ? config.ImageModel : config.Model;
        string key = KeyInput.Password;
        try { config.Validate(); }
        catch (InvalidDataException ex) { Status.Text = ex.Message; return; }
        if (model.Length == 0) { Status.Text = "请填写当前生成方式使用的模型。"; return; }
        if (key.Length == 0 && !new Uri(config.BaseUrl).IsLoopback) { Status.Text = "请填写 API 密钥。"; return; }
        string question = $"向 {config.BaseUrl}\n使用 {model} 生成{Slots[Index]}？\n\n"
            + $"会发送你输入的 {prompt.Length} 字素材描述和格式要求，并使用当前密钥认证。"
            + "不会上传游戏、存档、模板或图片。服务商可能计费，取消后也可能已扣费。";
        if (MessageBox.Show(this, question, "确认发送", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) != MessageBoxResult.Yes) return;
        using var cancel = new CancellationTokenSource();
        request = cancel;
        Fields.IsEnabled = CloseWindow.IsEnabled = UseAssets.IsEnabled = false;
        CancelRequest.Visibility = Visibility.Visible;
        Status.Text = "正在生成" + Slots[Index] + "…";
        try
        {
            string icon = "";
            SkillFx? fx = null;
            if (!EditingIcon) fx = await AiMaterials.GenerateFx(config, key, prompt, cancel.Token);
            else if (ImageMode) icon = StackIcon.FromImage(await AiMaterials.GenerateImage(config, key, prompt, cancel.Token));
            else icon = await AiMaterials.GeneratePixelIcon(config, key, prompt, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            UpdateAsset(icon, fx);
            Status.Text = "已生成" + Slots[Index] + "，请预览确认。";
        }
        catch (OperationCanceledException) { Status.Text = cancel.IsCancellationRequested ? "已取消生成。" : "服务超时，请检查服务商记录后再试。"; }
        catch (Exception ex) { Status.Text = "生成失败。 " + ex.Message; }
        finally
        {
            request = null;
            Fields.IsEnabled = CloseWindow.IsEnabled = UseAssets.IsEnabled = true;
            CancelRequest.Visibility = Visibility.Collapsed;
        }
    }

    private void CancelGeneration(object sender, RoutedEventArgs e) => request?.Cancel();
    private void CloseEditor(object sender, RoutedEventArgs e) => Close();
    private void Use(object sender, RoutedEventArgs e) => DialogResult = true;

    private void CheckClose(object? sender, CancelEventArgs e)
    {
        if (request != null) { request.Cancel(); e.Cancel = true; return; }
        if (DialogResult != true && changed.Count > 0)
            e.Cancel = MessageBox.Show(this, standalone ? "放弃尚未导出的素材？" : "放弃尚未用于当前技能的素材改动？",
                "素材制作", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes;
        if (!e.Cancel) ClearKey();
    }
}
