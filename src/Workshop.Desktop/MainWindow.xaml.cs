using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Workshop.Core;
using Workshop.Infrastructure;

namespace Workshop.Desktop;

public partial class MainWindow : Window
{
    private readonly BrowserModel model = new(new GameAssets());
    private MediaPlayer? player;
    private int selection;

    public MainWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        DataContext = model;
        model.SelectedCategory = model.Categories[0];
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var root = await Task.Run(GameLocation.Discover);
            if (root != null && model.Idle && model.Root.Length == 0 && IsVisible)
                await model.Load(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or System.Security.SecurityException)
        {
            model.Notify("未能自动定位 Steam 游戏库，请手动选择游戏目录。");
        }
    }

    private void EditLocal(object sender, RoutedEventArgs e)
    {
        if (model.Root.Length == 0)
        {
            MessageBox.Show(this, "请先选择 Steam 游戏安装目录。");
            return;
        }
        new EditorWindow(model.Root, (string)((Button)sender).Tag) { Owner = this }.ShowDialog();
    }

    private void CreateContent(object sender, RoutedEventArgs e) =>
        new CreationWindow(model.Root) { Owner = this }.ShowDialog();

    private void OpenDlc(object sender, RoutedEventArgs e)
    {
        if (model.Root.Length == 0)
        {
            MessageBox.Show(this, "请先选择 Steam 游戏安装目录。");
            return;
        }
        var window = new DlcWindow(model.Root) { Owner = this };
        window.Resources.MergedDictionaries.Add(Resources);
        window.ShowDialog();
    }

    private void BrowseTemplates(object sender, RoutedEventArgs e)
    {
        var window = new BuiltInTemplatesWindow { Owner = this };
        // 列表的虚拟化模式需要在窗口首次布局前确定。
        window.Resources.MergedDictionaries.Add(Resources);
        window.ShowDialog();
    }

    private void CreateAssets(object sender, RoutedEventArgs e) =>
        new SkillAssetsWindow { Owner = this }.ShowDialog();

    private void UpdateApp(object sender, RoutedEventArgs e)
    {
        if (new UpdateWindow { Owner = this }.ShowDialog() == true) Close();
    }

    private void Feedback(object sender, RoutedEventArgs e) =>
        new FeedbackWindow(OnlineUpdates.CurrentVersion) { Owner = this }.ShowDialog();

    private void OpenLogs(object sender, RoutedEventArgs e) =>
        new LogWindow { Owner = this }.ShowDialog();

    private async void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择不思议迷宫安装目录（slime）" };
        if (dialog.ShowDialog(this) != true || !await model.Load(dialog.FolderName)) return;
        try { GameLocation.Remember(model.Root); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            model.Notify("已加载素材，本次目录选择未能保存。");
        }
    }

    private async void Refresh(object sender, RoutedEventArgs e)
    {
        if (model.Root.Length == 0) Browse(sender, e);
        else await model.Load(model.Root);
    }

    private void Cancel(object sender, RoutedEventArgs e) => model.Cancel();
    private void ClearSearch(object sender, RoutedEventArgs e) { Search.Clear(); Search.Focus(); }

    private async void SelectAsset(object sender, SelectionChangedEventArgs e)
    {
        int current = ++selection;
        StopAudio();
        Play.Visibility = Snippet.Visibility = Details.Visibility = Visibility.Collapsed;
        Picture.Source = null;
        Hint.Text = "选择一项素材查看详情";
        if (Files.SelectedItem is not Asset asset) return;
        Files.ScrollIntoView(asset);
        Details.DataContext = asset;
        Details.Visibility = Visibility.Visible;
        var path = Path.Combine(model.Root, asset.RelativePath);
        Hint.Text = "";
        // 快速滚动时跳过中间项，较慢的旧预览也不能覆盖当前选择。
        await Task.Delay(90);
        if (selection != current) return;
        try
        {
            if (asset.StandardImage)
            {
                var bitmap = await Task.Run(() => Decode(path));
                if (selection == current) Picture.Source = bitmap;
            }
            else if (asset.Format is "PNG" or "GIF" or "JPG")
                Hint.Text = "文件头不是标准图片格式，暂时无法预览。可切换到左侧“标准图片”。";
            else if (asset.Format == "MP3")
            {
                Hint.Text = "MP3 音频";
                Play.Visibility = Visibility.Visible;
            }
            else if (asset.Format is "PLIST" or "JSON")
            {
                var snippet = await Task.Run(() => ReadSnippet(path));
                if (selection != current) return;
                Snippet.Text = snippet;
                Snippet.ScrollToHome();
                Snippet.Visibility = Visibility.Visible;
            }
            else Hint.Text = $"{asset.Format} 文件暂时只显示文件信息";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (selection == current) Hint.Text = "无法预览此文件。请确认文件仍在原位置且格式受支持。";
        }
    }

    private static BitmapSource Decode(string path)
    {
        using var stream = File.OpenRead(path);
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int width = frame.PixelWidth, height = frame.PixelHeight;
        if ((long)width * height > 64000000) throw new InvalidDataException();
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (width >= height) image.DecodePixelWidth = Math.Min(width, 1024);
        else image.DecodePixelHeight = Math.Min(height, 1024);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static string ReadSnippet(string path)
    {
        using var reader = File.OpenText(path);
        var chars = new char[4096];
        int length = reader.ReadBlock(chars, 0, chars.Length);
        string text = new(chars, 0, length);
        if (text.Contains('\0')) return "此文件不是可预览的文本格式。";
        return reader.EndOfStream ? text : text + "\n…（仅显示开头 4096 个字符）";
    }

    private void ToggleAudio(object sender, RoutedEventArgs e)
    {
        if (player != null) { StopAudio(); return; }
        if (Files.SelectedItem is not Asset asset) return;
        var media = player = new MediaPlayer();
        media.MediaEnded += (_, _) => { if (player == media) StopAudio(); };
        media.MediaFailed += (_, _) => {
            if (player != media) return;
            StopAudio();
            Hint.Text = "无法播放此音频，请检查文件和系统音频支持。";
        };
        media.Open(new Uri(Path.Combine(model.Root, asset.RelativePath)));
        media.Play();
        Play.Content = "停止播放";
    }

    private void StopAudio()
    {
        player?.Close();
        player = null;
        Play.Content = "播放音频";
    }

    private void CopyPath(object sender, RoutedEventArgs e)
    {
        if (Files.SelectedItem is not Asset asset) return;
        try { Clipboard.SetText(asset.RelativePath); model.Notify("已复制  ·  " + asset.RelativePath); }
        catch (System.Runtime.InteropServices.ExternalException) { model.Notify("剪贴板正忙，请重试。"); }
    }

    protected override void OnClosed(EventArgs e)
    {
        selection++;
        model.Cancel();
        StopAudio();
        base.OnClosed(e);
    }
}
