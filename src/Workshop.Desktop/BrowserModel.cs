using System.ComponentModel;
using System.Runtime.CompilerServices;
using Workshop.Core;

namespace Workshop.Desktop;

public sealed class BrowserModel(IAssetSource source) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private Catalog catalog = new([]);
    private CancellationTokenSource? scan;
    public Category[] Categories => catalog.Categories;
    public bool Busy => scan != null;
    public bool Idle => !Busy;
    public string ModeLabel => $"●   只读模式      v{typeof(BrowserModel).Assembly.GetName().Version!.ToString(3)}";
    public string Root { get; private set; } = "";
    public Asset[] Results { get; private set; } = [];
    public string Status { get; private set; } = "请选择游戏安装目录";
    public string EmptyMessage => Results.Length > 0 ? "" : Busy ? "正在读取素材…" :
        Root.Length == 0 ? "选择游戏目录，开始浏览" : "没有匹配的素材，请更换分类或关键词";

    public Category? SelectedCategory
    {
        get;
        set { field = value; Changed(); Filter(); }
    }

    public string Query
    {
        get;
        set { field = value; Changed(); Filter(); }
    } = "";

    public void Notify(string message)
    {
        Status = message;
        Changed(nameof(Status));
    }

    private void Filter()
    {
        Results = catalog.Filter(SelectedCategory?.Name ?? Catalog.All, Query);
        Changed(nameof(Results));
        Changed(nameof(EmptyMessage));
    }

    public void Cancel() => scan?.Cancel();

    public async Task<bool> Load(string root)
    {
        if (Busy) return false;
        using var job = new CancellationTokenSource();
        scan = job;
        BusyChanged();
        Notify("正在扫描…");
        var progress = new Progress<int>(n => {
            if (scan == job) Notify($"已扫描 {n:N0} 项…");
        });
        try
        {
            var next = await Task.Run(() => source.Scan(root, job.Token, progress));
            job.Token.ThrowIfCancellationRequested();
            // 扫描完整后才替换当前目录与结果，取消或失败时保留上一次的素材库。
            var category = Root == root ? SelectedCategory?.Name : null;
            if (Root != root) Query = "";
            Root = root;
            catalog = next;
            Changed(nameof(Root));
            Changed(nameof(Categories));
            SelectedCategory = Categories.FirstOrDefault(c => c.Name == category) ?? Categories[0];
            Notify($"扫描完成  ·  共 {Categories[0].Count:N0} 项");
            return true;
        }
        catch (OperationCanceledException) { Notify("已取消扫描"); }
        catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException
            or UnauthorizedAccessException or ArgumentException)
        {
            Notify("扫描失败  ·  " + ex.Message);
        }
        finally
        {
            scan = null;
            BusyChanged();
        }
        return false;
    }

    private void BusyChanged()
    {
        Changed(nameof(Busy));
        Changed(nameof(Idle));
        Changed(nameof(EmptyMessage));
    }
}
