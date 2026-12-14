using System.Globalization;
using System.Text;

namespace Workshop.Core;

/// <summary>本地差异包中的角色原始记录。手游编号用于关联导入配置，端游角色使用独立编号。</summary>
public sealed record DlcHero(int Id, string Name, string Camp, string Talent, string Special,
    string TalentText, string SpecialText, string Certificate, int Hp, int Mp, int Attack, int Magic,
    byte[] Icon, byte[] Portrait, byte[] SkillIcon)
{
    public static IReadOnlyList<string> Camps { get; } = Array.AsReadOnly(
        new[] { "奥鲁维之刃", "卡纳斯的启示", "游荡者之歌", "深渊的咆哮" });

    /// <summary>支持名称片段、技能名片段及用空格隔开的多个关键词。</summary>
    public bool Matches(string query) =>
        query.Normalize(NormalizationForm.FormKC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(word => Name.Contains(word, StringComparison.OrdinalIgnoreCase)
                || Talent.Contains(word, StringComparison.OrdinalIgnoreCase)
                || Special.Contains(word, StringComparison.OrdinalIgnoreCase)
                || Id.ToString(CultureInfo.InvariantCulture).Contains(word, StringComparison.Ordinal));
}
