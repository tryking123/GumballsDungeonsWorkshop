using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

/// <summary>用户打开窗口才检查正式版，下载和启动分别由用户确认。</summary>
public partial class UpdateWindow : Window
{
    private UpdateRelease? release;
    private string? installed;
    private CancellationTokenSource? active;
    private bool closeWhenIdle;

    public UpdateWindow()
    {
        InitializeComponent();
        Versions.Text = "当前版本  " + OnlineUpdates.CurrentVersion;
    }

    private void Start(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        Check(sender, e);
    }

    private async void Check(object sender, RoutedEventArgs e) => await Run(true, async token =>
    {
        release = null;
        Details.Text = "";
        Versions.Text = "当前版本  " + OnlineUpdates.CurrentVersion;
        Status.Text = "正在检查本项目的 GitHub 正式版…";
        release = await OnlineUpdates.CheckAsync(token);
        Versions.Text += "    正式版  " + release.Version;
        Status.Text = release.IsNewer ? $"发现新版本。下载大小 {release.Size / 1048576d:F1} MiB。"
            : release.Version == OnlineUpdates.CurrentVersion ? "已是最新正式版。" : "当前版本高于正式版，无需更新。";
        Details.Text = "便携包 SHA-256\n" + release.Sha256;
    });

    private async void Install(object sender, RoutedEventArgs e)
    {
        if (release is not { IsNewer: true } update) return;
        await Run(false, async token =>
        {
            Status.Text = "正在连接下载服务器…";
            var progress = new Progress<int>(n =>
            {
                if (active?.Token != token || token.IsCancellationRequested) return;
                Progress.Value = n;
                Status.Text = n < 90 ? $"正在下载… {n * 100 / 90}%" : "正在校验并解压…";
            });
            installed = await OnlineUpdates.DownloadAsync(update, progress, token);
            Status.Text = "下载与校验完成。点击“切换到新版”将启动新版并退出当前程序。";
            Details.Text = installed;
        });
    }

    private async Task Run(bool check, Func<CancellationToken, Task> work)
    {
        if (active != null || installed != null) return;
        using var source = new CancellationTokenSource();
        active = source;
        Retry.Visibility = Download.Visibility = ReleasePage.Visibility = Visibility.Collapsed;
        Progress.Visibility = Cancel.Visibility = Visibility.Visible;
        Progress.Value = 0;
        Progress.IsIndeterminate = check;
        Cancel.IsEnabled = true;
        try { await work(source.Token); }
        catch (OperationCanceledException)
        {
            Status.Text = source.IsCancellationRequested ? "已取消。" : "请求超时，请检查网络后重试。";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status.Text = "未能完成更新。当前版本保持原样。\n" + ex.Message;
        }
        finally
        {
            active = null;
            Progress.Visibility = Cancel.Visibility = Visibility.Collapsed;
            if (release != null) ReleasePage.Visibility = Visibility.Visible;
            if (installed != null) Folder.Visibility = Launch.Visibility = Visibility.Visible;
            else
            {
                Retry.Visibility = Visibility.Visible;
                if (release?.IsNewer == true) Download.Visibility = Visibility.Visible;
            }
            if (closeWhenIdle) Close();
        }
    }

    private void Stop(object sender, RoutedEventArgs e)
    {
        Cancel.IsEnabled = false;
        Status.Text = "正在取消…";
        active?.Cancel();
    }

    private void CheckClose(object? sender, CancelEventArgs e)
    {
        if (active == null) return;
        closeWhenIdle = true;
        e.Cancel = true;
        Stop(this, new RoutedEventArgs());
    }

    private void OpenPage(object sender, RoutedEventArgs e) => Open(release!.ReleaseUrl);
    private void OpenFolder(object sender, RoutedEventArgs e) => Open(Path.GetDirectoryName(installed!)!);
    private void Switch(object sender, RoutedEventArgs e)
    {
        if (installed != null && Open(installed, executable: true)) DialogResult = true;
    }

    private bool Open(string path, bool executable = false)
    {
        try
        {
            // 通过 Windows 外壳启动，保留系统对网络来源程序的提示。
            var start = new ProcessStartInfo(path) { UseShellExecute = true };
            if (executable) start.WorkingDirectory = Path.GetDirectoryName(path)!;
            using var process = Process.Start(start);
            return !executable || process != null;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Status.Text = "无法打开，请检查系统设置或文件位置。\n" + ex.Message;
            return false;
        }
    }
}
