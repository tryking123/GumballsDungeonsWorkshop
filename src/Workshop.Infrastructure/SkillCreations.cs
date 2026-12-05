using System.Globalization;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>复用构建 25202915 的被动专属技能。编号、图标和升级关系均沿用原表。</summary>
internal static class SkillCreations
{
    // 对照原版角色引用、中文技能说明和效果槽。主动技能也可能没有 dbase，不能只凭空字段筛选。
    private static readonly HashSet<int> PassiveSkills =
    [
        501, 511, 521, 531, 541, 551, 561, 591, 611, 671, 751, 801,
        811, 851, 871, 901, 941, 951, 961, 9101, 9241, 9281, 9371, 14521
    ];

    public static IEnumerable<Carrier> Carriers(string[] rows, EditTable table)
    {
        // LevelGroup 已沿 next 校验等级、类型和末级标记。按等级取行号，不假定文件中的行连续。
        var groups = Enumerable.Range(1, table.Entries.Count)
            .Where(i => table.Entries[i - 1].LevelGroup != null)
            .GroupBy(i => table.Entries[i - 1].LevelGroup!);
        foreach (var group in groups)
        {
            if (!int.TryParse(TableDigits.Decode(group.Key), out int id) || !PassiveSkills.Contains(id))
                continue;
            var chain = new int[5];
            foreach (int i in group)
            {
                string row = rows[i];
                if (!row.Contains("\n[\"pocf\"]=0\n") || !row.Contains("\n[\"vxgjf\"]=()\n"))
                    break;
                for (int n = 0; n < chain.Length; n++)
                    if (row.Contains($"\n[\"ifafi\"]={Number(n + 1)}\n"))
                        chain[n] = i;
            }
            if (chain.Contains(0)) continue;
            string title = table.Entries[chain[0] - 1].Title;
            yield return new Carrier(id, title.Replace("  ·  1 级", "  ·  1–5 级"), chain);
        }
    }

    public static string Render(string row, Creation content, int level)
    {
        // 输入为已验证的底表行。整段替换会一并去掉原槽和说明上的工坊注释。
        var result = new StringBuilder(row.Length);
        int start = 0;
        void CopyUntil(string field)
        {
            int end = FieldStart(field);
            result.Append(row, start, end - start);
        }
        int FieldStart(string field) => row.IndexOf($"[\"{field}\"]=", start, StringComparison.Ordinal);
        void Write(string field, string raw) => result.Append($"[\"{field}\"]=\"{raw}\"\n");

        CopyUntil("rgyf");
        Write("rgyf", SkillTextCodec.Encode(content.Name));
        start = FieldStart("bgre");
        CopyUntil("gccio9");
        for (int i = 0; i < 8; i++)
            Write("gccio" + Number(i + 1), i < content.Effects.Length ? Effect(content.Effects[i], level) : "");
        start = FieldStart("jzgef");
        CopyUntil("vfjw");
        Write("vfjw", SkillTextCodec.Encode(content.Display(level)));
        Write("vfjw,lzfr,ifgbr", "");
        Write("frpfb,srj,vfjw", SkillTextCodec.Encode(content.NoticeAt(level)));
        Write("rfmp,uiddb,vfjw", "");
        Write("jcfwsgi,jcfii,vfjw", "");
        Write("gccfrv,vfjw", "");
        start = FieldStart("vxgjf");
        return result.Append(row, start, row.Length - start).ToString();
    }

    private static string Number(int value) => TableDigits.Encode(value.ToString(CultureInfo.InvariantCulture));

    // 采用技能编辑器中相同的 prop 原码、目标和末尾参数。
    private static string Effect(CreationEffect effect, int level)
    {
        var (code, target) = effect.Code switch
        {
            "attack" => ("533", "gppgwe"),
            "magic" => ("533", "ygtsw"),
            "hp" => ("533", "ygm,zc"),
            "mp" => ("533", "ygm,yc"),
            "defense" => ("533", "vfufrjf"),
            "healHp" => ("532", "zc"),
            "healMp" => ("532", "yc"),
            "points" => ("532", "jfgbwz,cdsrp"),
            "carry" => ("547", Number(effect.ItemId)),
            _ => throw new InvalidDataException("不支持的专属技能效果。")
        };
        return $"cbdc:{code}\n{target}\n{Number(effect.At(level))}\n-9{{";
    }
}
