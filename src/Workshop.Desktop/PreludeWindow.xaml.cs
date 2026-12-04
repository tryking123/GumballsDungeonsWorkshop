using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Workshop.Desktop;

/// <summary>分三段展示启动文字，完成或跳过后交给主窗口。</summary>
public partial class PreludeWindow : Window
{
    private readonly DispatcherTimer timer = new();
    private readonly (StackPanel Verse, Border Marker)[] verses;
    private int verseIndex;
    private int lineIndex;
    private bool finished;

    public PreludeWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        verses = [(First, One), (Second, Two), (Third, Three)];
        timer.Tick += Advance;
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (finished || timer.IsEnabled) return;
        ShowLine();
        timer.Start();
    }

    private void Advance(object? sender, EventArgs e)
    {
        if (finished) return;
        if (lineIndex < verses[verseIndex].Verse.Children.Count) ShowLine();
        else AdvanceVerse();
    }

    private void NextVerse(object sender, MouseButtonEventArgs e)
    {
        // 跳过按钮自行处理按下事件，只有其余区域的左键事件会传到这里。
        e.Handled = true;
        AdvanceVerse();
    }

    private void AdvanceVerse()
    {
        if (finished) return;
        timer.Stop();
        if (verseIndex == verses.Length - 1)
        {
            EnterWorkshop();
            return;
        }
        verses[verseIndex].Verse.Visibility = Visibility.Collapsed;
        verseIndex++;
        lineIndex = 0;
        if (verseIndex == verses.Length - 1) ClickHint.Text = "点击进入工坊";
        ShowLine();
        timer.Start();
    }

    private void ShowLine()
    {
        var (verse, marker) = verses[verseIndex];
        if (lineIndex == 0)
        {
            verse.Visibility = Visibility.Visible;
            marker.Opacity = 1;
            if (SystemParameters.ClientAreaAnimation) Pulse(verseIndex + 1);
        }
        var line = (TextBlock)verse.Children[lineIndex++];
        line.Opacity = 1;
        if (SystemParameters.ClientAreaAnimation)
            line.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)));

        // 长句按字数留出阅读时间，每段结束后再停留片刻。
        double seconds = Math.Max(1.1, line.Text.Length * 0.11);
        if (lineIndex == verse.Children.Count) seconds = Math.Max(2.6, seconds + 0.6);
        timer.Interval = TimeSpan.FromSeconds(seconds);
    }

    private void Pulse(int count)
    {
        var duration = TimeSpan.FromMilliseconds(690);
        var repeat = new RepeatBehavior(count);
        var scale = new DoubleAnimation(1, 1.48, duration) { RepeatBehavior = repeat };
        RingScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        RingScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
        Halo.BeginAnimation(OpacityProperty, new DoubleAnimation(0.65, 0, duration) { RepeatBehavior = repeat });
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        EnterWorkshop();
    }

    private void Skip(object sender, RoutedEventArgs e) => EnterWorkshop();

    private void EnterWorkshop()
    {
        if (finished) return;
        finished = true;
        timer.Stop();
        var main = new MainWindow();
        Application.Current.MainWindow = main;
        main.Show();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        finished = true;
        timer.Stop();
        timer.Tick -= Advance;
        base.OnClosed(e);
    }
}
