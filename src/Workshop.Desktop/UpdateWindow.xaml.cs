using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

/// <summary>用户打开窗口才检查正式版，下载和启动分别由用户确认。</summary>
public partial class UpdateWindow : Window
{
    private enum Operation { Check, Program, Dlc }

    private UpdateRelease? release;
    private string? installed;
    private string? dlcDirectory;
    private CancellationTokenSource? active;
    private bool closeWhenIdle;

    public UpdateWindow()
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Versions.Text = "当前版本  " + OnlineUpdates.CurrentVersion;
    }

    private void Start(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        Check(sender, e);
    }

    private async void Check(object sender, RoutedEventArgs e) => await Run(Operation.Check, async token =>
    {
        release = null;
        dlcDirectory = null;
        DlcFolder.Visibility = DlcStatus.Visibility = Visibility.Collapsed;
        DlcDownload.Visibility = Visibility.Visible;
        DlcSummary.Text = "正在检查最新 DLC…";
        Details.Text = "";
        Versions.Text = "当前版本  " + OnlineUpdates.CurrentVersion;
        Status.Text = "正在检查本项目的 GitHub 正式版…";
        release = await OnlineUpdates.CheckAsync(token);
        Versions.Text += "    正式版  " + release.Version;
        Status.Text = release.IsNewer ? $"发现新版本。下载大小 {release.Size / 1048576d:F1} MiB。"
            : release.Version == OnlineUpdates.CurrentVersion ? "已是最新正式版。" : "当前版本高于正式版，无需更新。";
        Details.Text = "便携包 SHA-256\n" + release.Sha256;
        DlcSummary.Text = release.DlcSize is not long size ? release.DlcError ?? "最新正式版暂未附带 DLC。"
            : release.DlcFromPortable ? $"下载 {size / 1048576d:F1} MiB 便携包，仅提取 DLC。"
            : $"独立数据包 · {size / 1048576d:F1} MiB。只获取 DLC，保留当前程序。";
    });

    private async void Install(object sender, RoutedEventArgs e)
    {
        if (release is not { IsNewer: true } update) return;
        await Run(Operation.Program, async token =>
        {
            Status.Text = "正在连接下载服务器…";
            installed = await OnlineUpdates.DownloadAsync(update, DownloadProgress(token, Status), token);
            Status.Text = "下载与校验完成。点击“切换到新版”将启动新版并退出当前程序。";
            Details.Text = installed;
        });
    }

    private async void GetDlc(object sender, RoutedEventArgs e)
    {
        if (release is not { DlcSize: not null } update) return;
        await Run(Operation.Dlc, async token =>
        {
            DlcStatus.Visibility = Visibility.Visible;
            DlcStatus.Text = "正在连接下载服务器…";
            dlcDirectory = await OnlineUpdates.DownloadDlcAsync(update, DownloadProgress(token, DlcStatus), token);
            DlcStatus.Text = $"数据包已校验。请返回主窗口打开“DLC 导入”。\n{dlcDirectory}";
            DlcDownload.Visibility = Visibility.Collapsed;
            DlcFolder.Visibility = Visibility.Visible;
        });
    }

    private IProgress<int> DownloadProgress(CancellationToken token, TextBlock status) => new Progress<int>(n =>
    {
        if (active?.Token != token || token.IsCancellationRequested) return;
        Progress.Value = n;
        status.Text = n < 90 ? $"正在下载… {n * 100 / 90}%" : "正在校验并解压…";
    });

    private async Task Run(Operation operation, Func<CancellationToken, Task> work)
    {
        if (active != null || (installed != null && operation != Operation.Dlc)) return;
        var status = operation == Operation.Dlc ? DlcStatus : Status;
        using var source = new CancellationTokenSource();
        active = source;
        Retry.Visibility = Download.Visibility = ReleasePage.Visibility = Visibility.Collapsed;
        Folder.Visibility = Launch.Visibility = Visibility.Collapsed;
        DlcDownload.IsEnabled = DlcFolder.IsEnabled = false;
        Progress.Visibility = Cancel.Visibility = Visibility.Visible;
        Progress.Value = 0;
        Progress.IsIndeterminate = operation == Operation.Check;
        Cancel.Content = "取消";
        Cancel.IsEnabled = true;
        try { await work(source.Token); }
        catch (OperationCanceledException)
        {
            status.Text = source.IsCancellationRequested ? "已取消。" : "请求超时，请检查网络后重试。";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            status.Text = (operation == Operation.Dlc ? "未能获取 DLC。" : "未能完成更新。当前版本保持原样。")
                + "\n" + ex.Message;
        }
        finally
        {
            active = null;
            Progress.Visibility = Cancel.Visibility = Visibility.Collapsed;
            DlcDownload.IsEnabled = release?.DlcSize != null;
            DlcFolder.IsEnabled = true;
            if (release == null) DlcSummary.Text = "未获取到发布信息，请重新检查。";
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
        Cancel.Content = "正在取消…";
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
    private void OpenDlcFolder(object sender, RoutedEventArgs e) => Open(dlcDirectory!);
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
