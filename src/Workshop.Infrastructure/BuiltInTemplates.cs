using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>随程序提供的已授权作品。浏览预览不写文件，导入才加入个人库。</summary>
public static class BuiltInTemplates
{
    internal const string HeartsteelFile = "心之钢.json";
    internal const string LinkedSkillFile = "剑心犹在＋无敌斩.json";

    public static IReadOnlyList<Creation> Read() => [Heartsteel(), LinkedSkill()];

    public static void Import(Creation work)
    {
        var original = work.Kind switch
        {
            CreationKind.Equipment => Heartsteel(),
            CreationKind.Skill => LinkedSkill(),
            _ => throw new InvalidDataException("未找到对应的内置模板。")
        };
        if (work.ToJson() != original.ToJson())
            throw new InvalidDataException("内置模板已修改，请在创作窗口另存为个人作品。");
        if (original.Kind == CreationKind.Skill) SkillLibrary.Save(original);
        else ItemLibrary.Save(original);
    }

    internal static Creation Heartsteel() => Open("Templates.Heartsteel.json");
    internal static Creation LinkedSkill() => Open("Templates.LinkedSkill.json");

    private static Creation Open(string resource)
    {
        using var stream = typeof(BuiltInTemplates).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidDataException("发布包缺少内置模板：" + resource);
        return CreationSession.ReadDraft(stream);
    }
}
