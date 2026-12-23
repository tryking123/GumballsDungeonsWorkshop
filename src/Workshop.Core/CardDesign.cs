using System.Text.Json;
using System.Text.Json.Serialization;

namespace Workshop.Core;

public sealed record CardDesignReply(string Message, SkillPlan? Plan);

/// <summary>设计响应只生成待确认的效果卡。模型与离线粘贴共用相同的格式、选项和素材校验。</summary>
public static class CardDesign
{
    private sealed record Response(string Message, JsonElement Plan = default, JsonElement Draft = default);
    private static readonly JsonSerializerOptions Compact = new(Creation.Format)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    public static string Instructions { get; } = LoadRules();

    private static string LoadRules()
    {
        using var stream = typeof(CardDesign).Assembly.GetManifestResourceStream("CardDesign")
            ?? throw new InvalidOperationException("缺少效果卡设计规范。");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd() + "\n\n## 页面效果目录\n" + SkillCatalog.AiGuide;
    }

    public static string Request(string prompt, SkillPlan? current)
    {
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 8000)
            throw new InvalidDataException("对话文本需要 1–8000 字。");
        if (current == null) return prompt;
        current.Validate();
        string cards = JsonSerializer.Serialize(current.WithoutIcons(), Compact);
        return "当前效果卡（不含图标）\n" + cards + "\n对话\n" + prompt;
    }

    public static CardDesignReply Read(string json, SkillPlan? current)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 131072)
            throw new InvalidDataException("请提供完整的设计响应，最多 131072 字。");
        Response reply;
        try
        {
            reply = JsonSerializer.Deserialize<Response>(json, Creation.Format)
                ?? throw new InvalidDataException("设计响应为空。");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("设计响应格式错误，请检查 message 及 plan 或 draft 字段。", e);
        }
        if (string.IsNullOrWhiteSpace(reply.Message) || reply.Message.Length > 2048)
            throw new InvalidDataException("设计说明需要 1–2048 字。");
        bool legacy = reply.Draft.ValueKind != JsonValueKind.Undefined;
        if (legacy == (reply.Plan.ValueKind != JsonValueKind.Undefined))
            throw new InvalidDataException("设计响应必须包含且仅包含 plan 或 draft 其中一个方案字段。");
        if ((legacy ? reply.Draft : reply.Plan).ValueKind == JsonValueKind.Null)
            return new(reply.Message, null);

        // 复用已发布的技能格式校验，先拒绝模型提供的图标，再合并本地素材。
        var plan = legacy
            ? SkillPlan.FromCreation(SkillDesign.Read(json, null).Draft!)
            : SkillPlan.FromJson(reply.Plan.GetRawText());
        if (plan.Cards.Length == 0)
            throw new InvalidDataException("请至少提供一张效果卡。仅回答问题时请将 plan 设为 null。");
        if (plan.NeedsSpecialUi || plan.Icon.Length != 0 || plan.SlashIcon.Length != 0)
            throw new InvalidDataException("设计响应不能包含图标或请求专用界面，请在工坊本地设置。");
        if (current != null)
            plan = plan with
            {
                Icon = current.Icon, SlashIcon = current.SlashIcon,
                Hit = current.Hit ?? plan.Hit, Cast = current.Cast ?? plan.Cast
            };
        plan.Validate();
        return new(reply.Message, plan);
    }
}
