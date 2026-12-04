namespace Workshop.Core;

/// <summary>一个可选或必填的反馈段落。仅在当前窗口内保存。</summary>
public sealed class FeedbackPart(string heading, string hint, string value = "")
{
    public string Heading => heading;
    public string Hint => hint;
    public string Value { get; set; } = value;
}

/// <summary>与仓库 Issue 模板一致的反馈草稿。只组合表单内容，不读取用户环境。</summary>
public sealed class FeedbackDraft
{
    private const string IssuePage = "https://github.com/tryking123/GumballsDungeonsWorkshop/issues/new";
    private readonly string prefix;
    public string Category { get; }
    public string Title { get; set; } = "";
    public IReadOnlyList<FeedbackPart> Parts { get; }

    private FeedbackDraft(string category, string prefix, FeedbackPart[] parts)
    {
        Category = category;
        this.prefix = prefix;
        Parts = parts;
    }

    public static FeedbackDraft[] Categories(string version) =>
    [
        new("问题报告", "[Bug]", [
            new("现象", "必填 · 哪个页面或功能出了什么问题？"),
            new("复现步骤", "按顺序列出操作，可注明相关物品或地图编号。"),
            new("预期结果", "你希望看到什么？"),
            new("实际结果", "实际发生了什么？错误提示请先删去个人信息。"),
            new("环境", "可补充 Windows 版本和游戏构建号。", $"软件版本 {version}")
        ]),
        new("功能建议", "[Feature]", [
            new("使用场景与目标", "必填 · 你在什么情况下想完成哪件事？"),
            new("期望行为", "你希望工坊如何支持这项操作？"),
            new("验收条件", "怎样判断这个需求已经满足？"),
            new("补充说明", "还有哪些限制或细节需要考虑？")
        ])
    ];

    public FeedbackPreview Preview()
    {
        string title = Title.Trim();
        if (title.Length is 0 or > 120 || title.Any(char.IsControl))
            throw new ArgumentException("请填写一行标题，最多 120 个字符。");
        if (string.IsNullOrWhiteSpace(Parts[0].Value))
            throw new ArgumentException($"请填写“{Parts[0].Heading}”。");
        title = $"{prefix} {title}";
        string body = string.Join("\n\n", Parts.Where(p => !string.IsNullOrWhiteSpace(p.Value))
            .Select(p => $"## {p.Heading}\n\n{p.Value.Trim().ReplaceLineEndings("\n")}"));
        string page = IssuePage + "?title=" + Uri.EscapeDataString(title);
        string full = page + "&body=" + Uri.EscapeDataString(body);
        // 以编码后的长度判断，避免中文正文经过转义后超过浏览器或系统的链接长度限制。
        bool paste = full.Length > 1900;
        return new(title, body, paste ? page : full, paste);
    }
}

public sealed record FeedbackPreview(string Title, string Body, string Link, bool PasteBody);
