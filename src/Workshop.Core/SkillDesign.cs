using System.Text.Json;

namespace Workshop.Core;

public sealed record DesignReply(string Message, Creation? Draft);

/// <summary>软件和项目技能共用规范。无文件访问或写入游戏的工具权限。</summary>
public static class SkillDesign
{
    public static string Instructions { get; } = LoadRules();

    private static string LoadRules()
    {
        using var stream = typeof(SkillDesign).Assembly.GetManifestResourceStream("SkillDesign")
            ?? throw new InvalidOperationException("缺少技能设计规范。");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string Request(string prompt, Creation? current)
    {
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 8000)
            throw new InvalidDataException("对话文本需要 1–8000 字。");
        if (current == null || current.Kind != CreationKind.Skill) return prompt;
        return "当前草稿（不含图标）\n" + current.WithoutIcon().ToJson() + "\n对话\n" + prompt;
    }

    public static DesignReply Read(string json, Creation? current)
    {
        if (json.Length > 32768) throw new InvalidDataException("设计响应过长。");
        DesignReply reply;
        try
        {
            reply = JsonSerializer.Deserialize<DesignReply>(json, Creation.Format)
                ?? throw new InvalidDataException("设计响应为空。");
        }
        catch (JsonException e) { throw new InvalidDataException("AI 返回的格式不符合技能设计规范。", e); }
        if (string.IsNullOrWhiteSpace(reply.Message) || reply.Message.Length > 2048)
            throw new InvalidDataException("AI 的说明为空或过长。");
        if (reply.Draft is not { } work) return reply;
        work.Validate();
        if (work.Kind != CreationKind.Skill || work.Plan != null || work.NeedsSpecialUi || work.Stack?.Icon.Length > 0 ||
            work.Stack?.Slash?.Icon.Length > 0 ||
            work.Effects.Any(e => e.Code == "carry" && !Creation.CarriedItems.Contains(e.ItemId)))
            throw new InvalidDataException("AI 草稿包含不支持的类型、图标、道具或外部 UI。");
        if (current?.Stack is { } old && work.Stack is { } stack)
        {
            var slash = stack.Slash;
            if (slash != null && old.Slash != null) slash = slash with { Icon = old.Slash.Icon };
            work = work with { Stack = stack with { Icon = old.Icon, Slash = slash } };
        }
        work.Validate();
        return reply with { Draft = work };
    }
}
