using System.Globalization;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>将全部效果按原顺序编译为数字和字符串组成的表。逻辑仅取自工坊内嵌资源。</summary>
internal static class CardRuntime
{
    internal const string Marker = "--[[WSK1]]";

    private static string Source(string name)
    {
        using var stream = typeof(CardRuntime).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("缺少技能模块 " + name);
        using var reader = new StreamReader(stream);
        // 游戏原码里换行表示逗号。只在嵌入前移除整行注释，不对用户字符串进行源码替换。
        return string.Join(' ', reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n')
            .Select(line => line.Trim()).Where(line => !line.StartsWith("--") && line.Length > 0));
    }

    private static readonly Lazy<string> Logic = new(() =>
    {
        var ui = StackSkillUi.Source.Replace("workshopStacks", "workshopCardButtons")
            .Replace("node:setPosition(0,186)", "node:setPosition(0,240)")
            .Replace("for p = 0,4095 do", "for p = 0,(#hex == 0 and -1 or 4095) do")
            .Replace("icon:addChild(art)", "icon:addChild(art) if #hex == 0 then stackLabel(icon,'技',22,23,23) end")
            .Replace("text = n..\" 层　攻击 +\"..(rule.attack*n)", "text = rule.caption..' '..n")
            .Replace("..\"　持续 \"..active.turns..\" 回合\"", "..'　'..active.note")
            .Replace("text = \"能量 \"", "text = active.resource..' '");
        return "local rules = {} " + ui + " " + Source("StatCards") + " " + Source("CombatCards")
            + " " + Source("WorldCards") + " " + Source("DispatchCards");
    });

    internal static string Render(string root, IEnumerable<(Creation Work, int[] Ids)> works)
    {
        var entries = works.ToArray();
        if (entries.Length == 0) return "";
        (string, string)[] extra = [
            ("src/game/csv/prop.luac", "f2f56340161ac128d8eadf03710407422d84d137ab2ca9571cbcf0f8a6d1a618"),
            ("src/game/logic/module/BonusM.luac", "dc5ad2cb2d8a330ac0f52b0306c2f0c200fbc5ae6ccb9c7ff0292cef117c5d28"),
            ("src/game/logic/module/ItemM.luac", "e0baac656d2514867943047614dac95e5b4ab95c8648c632224ca1ae429bd14a")
        ];
        foreach (var (file, digest) in StackRuntime.CardDependencies.Concat(extra))
        {
            var path = new FileInfo(Path.Combine(root, file));
            if (!path.Exists || path.Length > 8_000_000) throw new InvalidDataException("缺少技能依赖 " + file);
            GameTables.Check(file, File.ReadAllBytes(path.FullName), digest);
        }
        return Marker + StackRuntime.Script(Plain(entries));
    }

    // 供离线回归执行与写入技能表完全相同的逻辑。
    internal static string Plain(IEnumerable<(Creation Work, int[] Ids)> works)
    {
        var b = new StringBuilder(" do local W={effects={},installers={},rules={");
        foreach (var (work, ids) in works)
        {
            work.Validate();
            var plan = work.Plan!;
            var levels = string.Join(",", ids.Select((id, i) => $"[{id}]={i+1}"));
            b.Append(CultureInfo.InvariantCulture, $"{{id={ids[0]},ids={{{levels}}},name={Text(work.Name)},");
            b.Append($"desc={Text(work.Display(1).Replace("[blue]", "").Replace("[-]", ""))},");
            b.Append($"icon={Icon(plan.Icon)},slashIcon={Icon(plan.SlashIcon)},");
            foreach (var (key, fx) in new[] { ("cast", plan.Cast), ("hit", plan.Hit) })
                if (fx != null)
                    b.Append(CultureInfo.InvariantCulture, $"{key}={{pattern='{fx.Pattern}',r={fx.R},g={fx.G},b={fx.B},duration={fx.Duration},count={fx.Count}}},");
            b.Append("cards={");
            for (int i = 0; i < plan.Cards.Length; i++)
            {
                var c = plan.Cards[i];
                string native = c.Effect == "分支结算" ? "nil" : WorldCards.Native(c);
                b.Append(CultureInfo.InvariantCulture, $"{{index={i+1},effect={Text(c.Effect)},trigger={Text(c.Trigger)},target={Text(c.Target)},scope={Text(c.Scope)},");
                b.Append($"first={Text(c.First)},second={Text(c.Second)},reference={Text(c.Reference)},condition={Text(c.Condition)},");
                b.Append(CultureInfo.InvariantCulture, $"value1={c.Value1 ?? (c.Effect == "暴击判定" ? 100 : 0)},value2={c.Value2 ?? 0},value3={c.Value3 ?? 0},");
                b.Append(CultureInfo.InvariantCulture, $"count={c.Count},chance={c.Chance},interval={c.Interval},turnCost={c.TurnCost},rounds={c.Rounds},native={native}}},");
            }
            b.Append("}},");
        }
        return b.Append("}} ").Append(Logic.Value).Append(" end ").ToString();
    }

    private static string Icon(string data) => "\"" + Convert.ToHexString(Convert.FromBase64String(data)) + "\"";

    private static string Text(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"")
        .ReplaceLineEndings("\\n") + "\"";
}
