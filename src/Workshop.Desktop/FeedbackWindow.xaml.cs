using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using Workshop.Core;

namespace Workshop.Desktop;

public partial class FeedbackWindow : Window
{
    private FeedbackPreview? preview;

    public FeedbackWindow(string version)
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Category.ItemsSource = FeedbackDraft.Categories(version);
        Category.SelectedIndex = 0;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Owner != null) Resources.MergedDictionaries.Add(Owner.Resources);
        Subject.Focus();
    }

    private void Preview(object sender, RoutedEventArgs e)
    {
        if (Category.SelectedItem is not FeedbackDraft draft) return;
        try { preview = draft.Preview(); }
        catch (ArgumentException ex)
        {
            Status.Text = ex.Message;
            FormScroll.ScrollToTop();
            return;
        }
        Heading.Text = $"预览公开内容 · {draft.Category}";
        ReviewTitle.Text = preview.Title;
        ReviewBody.Text = preview.Body;
        ReviewBody.ScrollToHome();
        Transfer.Text = preview.PasteBody
            ? "正文较长，请先点“复制正文”，再打开网页，粘贴到正文栏。链接只预填标题。"
            : "链接将预填标题和正文。如果登录后网页未保留内容，可从这里复制。";
        Status.Text = "打开网页时，链接中的内容会发给 GitHub，并可能留在浏览器历史记录中。";
        Editor.Visibility = Visibility.Collapsed;
        Review.Visibility = Visibility.Visible;
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        preview = null;
        Review.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        Heading.Text = "提交反馈";
        Status.Text = "修改后请重新预览。关闭窗口后草稿不保留。";
    }

    private void CopyBody(object sender, RoutedEventArgs e)
    {
        if (preview == null) return;
        try
        {
            Clipboard.SetText(preview.Body);
            Status.Text = "正文已复制。可在 GitHub 网页的正文栏粘贴。";
        }
        catch (ExternalException)
        {
            Status.Text = "剪贴板暂不可用。请重试，或选中预览正文后按 Ctrl+C。";
        }
    }

    private void OpenPage(object sender, RoutedEventArgs e)
    {
        if (preview == null) return;
        try
        {
            Process.Start(new ProcessStartInfo(preview.Link) { UseShellExecute = true })?.Dispose();
            Status.Text = "已请求浏览器打开网页。请在 GitHub 核对内容并提交，工坊不会自动提交。";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Status.Text = "无法启动默认浏览器。请手动打开上方 GitHub 项目的 Issues 页面，创建 Issue 并粘贴标题和正文。";
        }
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();
}
