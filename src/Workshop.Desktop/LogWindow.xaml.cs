using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

/// <summary>查看本机诊断或外部日志，导出时使用已核对的文本快照。</summary>
public partial class LogWindow : Window
{
    private IReadOnlyList<LogSource> localSources = [];

    public LogWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        await ReadLog(null, rescan: true);
    }

    private void CheckClose(object? sender, CancelEventArgs e) => e.Cancel = !Surface.IsEnabled;

    private void SetBusy(string? message = null)
    {
        Surface.IsEnabled = message == null;
        Progress.Visibility = message == null ? Visibility.Hidden : Visibility.Visible;
        if (message != null) Status.Text = message;
    }

    private async void Refresh(object sender, RoutedEventArgs e) =>
        await ReadLog(Sources.SelectedItem as LogSource, rescan: true);

    private async void SelectSource(object sender, SelectionChangedEventArgs e)
    {
        if (Surface.IsEnabled && Sources.SelectedItem is LogSource source) await ReadLog(source);
    }

    private async void OpenLog(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "打开日志", Filter = "日志文件 (*.log;*.txt)|*.log;*.txt" };
        if (dialog.ShowDialog(this) != true) return;
        await ReadLog(new LogSource("外部日志 · " + Path.GetFileName(dialog.FileName), dialog.FileName));
    }

    private async Task ReadLog(LogSource? selected, bool rescan = false)
    {
        SetBusy("正在读取日志…");
        LogText.Clear();
        FindBar.IsEnabled = ExportButton.IsEnabled = false;
        try
        {
            if (rescan) localSources = await Task.Run(WorkshopLogs.Sources);
            // 刷新按文件路径定位。文件消失时显示读取错误，避免静默切换到另一份日志。
            var source = localSources.FirstOrDefault(s => string.Equals(s.Path, selected?.Path, StringComparison.OrdinalIgnoreCase))
                ?? selected ?? localSources[0];
            if (rescan || !Sources.Items.Contains(source))
                Sources.ItemsSource = localSources.Contains(source) ? localSources : localSources.Append(source).ToArray();
            Sources.SelectedItem = source;

            string text = await Task.Run(() => WorkshopLogs.Read(source.Path));
            if (string.IsNullOrWhiteSpace(text))
            {
                Status.Text = "日志为空，请稍后刷新或选择其他日志。";
                return;
            }
            LogText.Text = text;
            if (rescan && selected != null) LogText.ScrollToEnd();
            else LogText.ScrollToHome();
            FindBar.IsEnabled = ExportButton.IsEnabled = true;
            Status.Text = $"已读取 {text.Length:N0} 个字符  ·  {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status.Text = "读取日志失败。" + ex.Message;
        }
        finally { SetBusy(); }
    }

    private async void ExportLog(object sender, RoutedEventArgs e)
    {
        if (!ExportButton.IsEnabled) return;
        var dialog = new SaveFileDialog
        {
            Title = "导出日志到新文件",
            Filter = "日志文件 (*.log)|*.log|文本文档 (*.txt)|*.txt",
            FileName = $"工坊诊断-{DateTime.Now:yyyyMMdd-HHmmss}",
            DefaultExt = ".log",
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true) return;
        string path = dialog.FileName;
        string snapshot = LogText.Text;
        SetBusy("正在导出日志…");
        try
        {
            await Task.Run(() => WorkshopLogs.Export(path, snapshot));
            Status.Text = "已导出到 " + path;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status.Text = "导出日志失败。" + ex.Message;
        }
        finally { SetBusy(); }
    }

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        if (!FindBar.IsEnabled) return;
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Search.Focus();
            Search.SelectAll();
        }
        else if (e.Key == Key.F3 || (e.Key == Key.Enter && Search.IsKeyboardFocused)) FindNext(sender, e);
        else return;
        e.Handled = true;
    }

    private void FindNext(object sender, RoutedEventArgs e)
    {
        string query = Search.Text;
        if (query.Length == 0)
        {
            Search.Focus();
            Status.Text = "请输入要查找的内容。";
            return;
        }
        string text = LogText.Text;
        int start = LogText.SelectionStart + LogText.SelectionLength;
        int index = text.IndexOf(query, start, StringComparison.OrdinalIgnoreCase);
        bool wrapped = index < 0;
        if (wrapped) index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            Status.Text = "未找到匹配内容。";
            return;
        }
        LogText.Select(index, query.Length);
        int line = LogText.GetLineIndexFromCharacterIndex(index);
        if (line < 0) return;
        LogText.ScrollToLine(line);
        Status.Text = (wrapped ? "已从头查找  ·  " : "") + $"第 {line + 1:N0} 行";
    }
}
