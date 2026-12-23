using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

/// <summary>对话只保留在当前窗口中。确认发送与接受候选草稿是两个独立操作。</summary>
public partial class SkillDesignWindow : Window
{
    private static readonly string[] Providers = ["OpenAI", "DeepSeek", "Compatible"];
    private readonly List<string> history = [];
    private readonly Creation? initial;
    private bool cardsMode;
    private SkillPlan? initialPlan;
    private CancellationTokenSource? request;
    private AiProfile? profile;
    private string? pending;
    private Creation? Context => Draft ?? (Attach.IsChecked == true ? initial : null);
    private SkillPlan? CardContext => Plan ?? (Attach.IsChecked == true ? initialPlan : null);
    public Creation? Draft { get; private set; }
    public SkillPlan? Plan { get; private set; }
    internal Func<bool>? ConfirmReplace { get; set; }

    public static SkillDesignWindow ForCards(SkillPlan? current) =>
        new(null) { cardsMode = true, initialPlan = current, Title = "AI 整理效果卡 · 不思议迷宫工坊" };

    public SkillDesignWindow(Creation? draft)
    {
        initial = draft;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }

    private void Start(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        Rules.Text = cardsMode ? CardDesign.Instructions : SkillDesign.Instructions;
        if (cardsMode)
        {
            OfflinePage.Visibility = Visibility.Visible;
            CardPrompts.Visibility = Visibility.Visible;
            UseButton.Content = "将候选效果卡填入表单";
        }
        ResetChat();
        Service.ItemsSource = new[] { "OpenAI · GPT", "DeepSeek", "兼容服务" };
        LoadProfile();
    }

    private void InsertCardPrompt(object sender, RoutedEventArgs e)
    {
        const string passive = "设计被动“剑心犹在”。每下 10 层加 3 层，击杀普通怪加 1 层，首领加 5 层。每层攻击加 10，普攻暴击率 35%，暴击倍率从 100% 起，每层再加 2 个百分点。";
        var sample = ((Button)sender).Content switch
        {
            "剑心犹在" => passive,
            "剑心犹在＋无敌斩" => passive + "绑定“无敌斩”，每层可用一次，无消耗。本回合无敌，在可见敌人间轮转 12 斩，每斩为攻击与魔力之和的 100%，每层再加 2 个百分点，按实际失血总和吸血 40%。",
            _ => "每进入新的一层恢复 5 点生命，并获得 20 点探索点。"
        };
        if (Prompt.Text.Length != 0 && Prompt.Text != sample &&
            MessageBox.Show(this, "使用示例替换当前输入？", "填入示例", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Prompt.Text = sample;
        Prompt.CaretIndex = sample.Length;
        Prompt.Focus();
    }

    private void LoadProfile()
    {
        try
        {
            int index = Math.Max(0, Array.IndexOf(Providers, AiSettings.LastProvider));
            if (Service.SelectedIndex == index) ReadProfile();
            else Service.SelectedIndex = index;
        }
        catch (Exception) { Status.Text = "无法读取上次使用的服务商。可手动选择服务，或离线查看规则。"; }
    }

    private void SelectProfile(object sender, SelectionChangedEventArgs e) => ReadProfile();

    private void ReadProfile()
    {
        KeyInput.Clear();
        profile = null;
        ProviderLabel.Text = "";
        if (Service.SelectedIndex < 0) return;
        try
        {
            profile = AiSettings.Load(Providers[Service.SelectedIndex]);
            ProviderLabel.Text = $"{profile.BaseUrl}\n{profile.Model}";
            KeyInput.Password = AiSettings.ReadKey(profile) ?? "";
        }
        catch (Exception) { Status.Text = "无法读取配置或密钥，可离线查看规则。"; }
    }

    private void Settings(object sender, RoutedEventArgs e)
    {
        new SkillAssetsWindow { Owner = this }.ShowDialog();
        LoadProfile();
    }

    private void ResetChat()
    {
        history.Clear();
        Draft = null;
        Plan = null;
        OfflineInput.Clear();
        Attach.IsEnabled = initial != null || initialPlan != null;
        Attach.IsChecked = false;
        Attach.ToolTip = initialPlan?.Name ?? initial?.Name ?? "编辑表单未通过校验。";
        Prompt.Clear();
        Transcript.Text = cardsMode
            ? "描述触发条件、目标和效果，例如“每入一层恢复 5 点生命，再获得 20 点探索点”。修改现有方案时请勾选附当前草稿。也可以在“粘贴方案”页离线校验设计响应。"
            : "可以先提问，或描述技能的触发条件、收益与展示方式。也可以勾选附带表单中的草稿，请 AI 修改已有设计。";
        Level.Visibility = Visibility.Collapsed;
        UseButton.IsEnabled = false;
        Result.Text = "收到可用方案后，这里会显示工坊根据规则计算的效果。";
        Status.Text = "设计规则可离线阅读。对话只在本窗口保留。";
    }

    private bool CanDiscard() => history.Count == 0 && Prompt.Text.Length == 0 && OfflineInput.Text.Length == 0 ||
        MessageBox.Show(this, "放弃当前对话和候选草稿？", "AI 对话设计", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void ClearChat(object sender, RoutedEventArgs e)
    {
        if (CanDiscard()) ResetChat();
    }

    private string Conversation()
    {
        string text = "本轮需求\n" + Prompt.Text.Trim();
        foreach (string round in history.TakeLast(3).Reverse())
        {
            if (round.Length + 2 + text.Length > 8000) break;
            text = round + "\n\n" + text;
        }
        return text;
    }

    private void Prepare(object sender, RoutedEventArgs e)
    {
        if (profile == null || profile.Model.Length == 0) { Status.Text = "请先配置对话模型。"; return; }
        if (string.IsNullOrWhiteSpace(Prompt.Text)) { Status.Text = "请先输入需求或问题。"; Prompt.Focus(); return; }
        try
        {
            pending = Conversation();
            Payload.Text = cardsMode ? CardDesign.Request(pending, CardContext) : SkillDesign.Request(pending, Context);
            Payload.ScrollToHome();
            Destination.Text = $"{profile.BaseUrl}  ·  {profile.Model}";
            Pages.Visibility = Visibility.Collapsed;
            Review.Visibility = Visibility.Visible;
            Status.Text = "确认前不会发出请求。请核对地址、对话和草稿中有无私人资料。";
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        pending = null;
        Payload.Clear();
        Pages.Visibility = Visibility.Visible;
        Review.Visibility = Visibility.Collapsed;
        Status.Text = "对话只在本窗口保留。";
    }

    private async void Send(object sender, RoutedEventArgs e)
    {
        if (pending == null || request != null || profile == null) return;
        string text = pending;
        Back(sender, e);
        using var cancel = new CancellationTokenSource();
        request = cancel;
        Pages.IsEnabled = false;
        CancelRequest.Visibility = Visibility.Visible;
        Status.Text = "正在等待模型答复…";
        try
        {
            if (cardsMode)
            {
                var reply = await AiMaterials.DesignCards(profile, KeyInput.Password, text, CardContext, cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                ReceiveCards(reply);
            }
            else
            {
                var reply = await AiMaterials.Design(profile, KeyInput.Password, text, Context, cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                Receive(reply);
            }
        }
        catch (OperationCanceledException) { Status.Text = "请求已取消，当前方案未变。"; }
        catch (Exception ex) { Status.Text = "请求失败。 " + ex.Message; }
        finally
        {
            request = null;
            Pages.IsEnabled = true;
            CancelRequest.Visibility = Visibility.Collapsed;
        }
    }

    private void Receive(DesignReply reply)
    {
        if (reply.Draft is { } candidate)
        {
            candidate.Validate();
            Draft = candidate;
            Level.ItemsSource = Enumerable.Range(1, candidate.Levels).Select(n => $"{n} 级");
            Level.SelectedIndex = 0;
            Level.Visibility = candidate.Levels > 1 ? Visibility.Visible : Visibility.Collapsed;
            UseButton.IsEnabled = true;
            ShowDraft();
        }
        RecordReply(reply.Message, reply.Draft != null);
    }

    private void ReturnToChat(object sender, RoutedEventArgs e) => Pages.SelectedIndex = 0;

    private void ReadOffline(object sender, RoutedEventArgs e)
    {
        try
        {
            var reply = CardDesign.Read(OfflineInput.Text, Plan ?? initialPlan);
            ReceiveCards(reply, true);
            OfflineInput.Clear();
            Pages.SelectedIndex = 0;
        }
        catch (Exception ex) { Status.Text = "校验失败，当前方案未变。 " + ex.Message; }
    }

    private void ReceiveCards(CardDesignReply reply, bool offline = false)
    {
        if (reply.Plan is { } candidate)
        {
            candidate.Validate();
            string use;
            try
            {
                _ = candidate.ToCreation();
                use = "可以转换为工坊技能。保存、挂载前请核对素材与配置。";
            }
            catch (InvalidDataException ex) { use = "仅可保存为草稿 · " + ex.Message; }
            Result.Text = $"{candidate.Name} · {candidate.Cards.Length} 张效果卡\n{use}\n\n{candidate.Description}\n\n{candidate.Summary()}";
            Result.ScrollToHome();
            Plan = candidate;
            UseButton.IsEnabled = true;
        }
        RecordReply(reply.Message, reply.Plan != null, offline);
    }

    private void RecordReply(string message, bool hasCandidate, bool offline = false)
    {
        history.Add(offline ? $"离线方案\n{message}" : $"用户\n{Prompt.Text.Trim()}\n\nAI\n{message}");
        Transcript.Text = string.Join("\n\n", history);
        Transcript.ScrollToEnd();
        Attach.IsEnabled = false;
        if (!offline) Prompt.Clear();
        Status.Text = hasCandidate ? "候选草稿通过工坊格式校验。请核对实际效果和展示说明。" : "收到答复，候选草稿未变。";
    }

    private void Preview(object sender, SelectionChangedEventArgs e) => ShowDraft();

    private void ShowDraft()
    {
        if (Draft == null || Level.SelectedIndex < 0) return;
        int level = Level.SelectedIndex + 1;
        string body = Draft.Display(level).Replace("[blue]", "").Replace("[-]", "");
        string notice = Draft.Notice.Length == 0 ? "" : "\n\n附加提示\n" + Draft.NoticeAt(level);
        string warning = Draft.NeedsSpecialUi ? "\n\n需要专用 UI，仅限草稿。" :
            Draft.Stack?.Icon == "" || Draft.Stack?.Slash?.Icon == "" ? "\n\n挂载前请先补齐图标。" : "";
        Result.Text = $"{Draft.Name}\n\n说明\n{body}{notice}\n\n结算配置\n{Draft.EffectsAt(level)}{warning}";
        Result.ScrollToHome();
    }

    private void Cancel(object sender, RoutedEventArgs e) => request?.Cancel();

    private void Use(object sender, RoutedEventArgs e)
    {
        if ((cardsMode ? Plan != null : Draft != null) && ConfirmReplace?.Invoke() != false) DialogResult = true;
    }

    private void CheckClose(object? sender, CancelEventArgs e)
    {
        if (request != null) { request.Cancel(); e.Cancel = true; return; }
        if (DialogResult != true) e.Cancel = !CanDiscard();
        if (!e.Cancel) KeyInput.Clear();
    }
}
