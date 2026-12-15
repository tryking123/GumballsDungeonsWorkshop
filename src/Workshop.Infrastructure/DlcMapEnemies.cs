using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>将端游缺少主图的战斗单位接入原有怪物、楼层和首领表。来源记录仅提供数据。</summary>
internal static class DlcMapEnemies
{
    // 1014 的端游怪物和手游原型一致。后四图缺少动画和部分技能，按种类选取可加载的模型，
    // 优先复用效果参数相同的端游技能。避免引用手游专属掉落、事件、召唤物和变身目标。
    private static int Model(int map, int original, int family) => map == 1014 ? original : family switch
    {
        10084 => 69, 10085 => 75, 10086 => 72, 10087 => 33, 10088 => 41, 10089 => 42, 8108 => 511,
        10092 => 21, 10093 => 17, 10094 => 94, 10095 => 20, 10096 => 92, 10097 => 19, 8112 => 505,
        10601 => 24, 10602 => 30, 10603 => 32, 10604 => 26, 10605 => 74, 10606 => 72,
        10607 => 29, 10608 => 94, 10609 => 25, 10610 => 28, 10611 => 27, 10612 => 62, 8116 => 504,
        10616 => 95, 10617 => 44, 10618 => 17, 10619 => 3, 10620 => 22, 10621 => 18,
        10622 => 22, 10623 => 35, 10624 => 7, 10625 => 43, 8120 => 503,
        _ => throw Invalid()
    };

    private static int Skill(int source) => source switch
    {
        15355 => 2031, 15368 or 15369 or 15370 => 2119, 15386 => 2032,
        15330 => 0, // 不发放异图货币。
        < 30000 => source,
        30608 => 2060, 30620 or 30766 or 30874 => 2393, 30751 => 2300, 30755 => 30005,
        30756 => 2010, 30757 or 30965 => 2089, 30811 => 15860, 30813 or 30968 => 2212,
        30816 => 15491, 30817 => 30237, 30818 => 15362, 30827 => 15857, 30830 => 2932,
        30960 => 2471, 30978 => 2470,
        30605 or 30617 or 30758 or 30961 => 2002,
        30606 or 30613 => 2027, 30609 => 2061, 30610 or 30821 => 2119,
        30618 or 30764 or 30990 => 2078, 30621 => 2023,
        30750 or 30814 => 2032, 30752 or 30958 => 2038,
        30753 or 30819 or 30823 or 30828 or 30832 or 30956 or 30976 => 2003,
        30761 or 30825 or 30970 => 2041, 30822 or 30983 or 30993 => 30005, 30872 => 2075,
        30963 or 30966 => 2006, 30969 => 2016, 30975 => 15362, 30979 => 2035,
        _ => 0
    };

    private static readonly Regex Labels = new("""\["(monster|skill)_(\d+)_1"\]="([^"]+)""");
    private static readonly Regex Identity = new(@"^([\p{IsCJKUnifiedIdeographs}]+) · 手游 (\d+) · 系列 (\d+) · 种族 (\d+)$");
    private static readonly int[] Common = [2003, 2005, 2006, 2031, 2038, 2060, 2075, 2078, 2119, 2300, 15362, 15363];

    private static InvalidDataException Invalid() => new("地图的怪物、首领或技能配置无效。");
    private static int Number(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
    private static int[] List(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();

    internal static EditEntry[] Entries(string mobileRoot, int id)
    {
        var monsters = DlcMapData.Mobile(mobileRoot, "csv/monster.lua",
            "38bb9432437ae78965ad272613d0b202f353deef5d1a23a4a7f9b1b20b3891a0");
        var bosses = DlcMapData.Mobile(mobileRoot, "csv/dungeon_boss.lua",
            "2f20130661a20dded13a962661e673f71a813db70372e8adf081144edc5661c2");
        var words = DlcMapData.Mobile(mobileRoot, "loc/csv_loc_zh.lua",
            "b295853e1be20d1551650ea991e936b50b0fc1dd438c0959fb69ed9f8a1a5dc1");
        var elementFiles = new[]
        {
            DlcMapData.Mobile(mobileRoot, "csv/dungeon_element.lua",
                "031c6cd84327bd6e3fd89dc7a11e8ad2581e1a654fce52af763fdb4ba4778db8"),
            DlcMapData.Mobile(mobileRoot, "csv/dungeon_element_2.lua",
                "8f156edf13e22924cc56a1cf55107ce33ce4bd9091f222f0773dc68c2306cc05")
        };
        // 奖励包的 class_id 是道具。只取同一行 dbase 内的怪物引用，按 boss_elem 保留三档顺序。
        var element = new Regex("""\{\["id"\]=(\d+),\["dungeon"\]=""" + id +
            """,\["class"\]=(2|19),.{0,1024}?\["dbase"\]=\{(?:\["dream_dungeon"\]=\{[\d,]+\},|\["need_shadow"\]=1,)?\["class_id"\]=\{?([0-9,]+)""");
        var normal = new List<int>();
        var boss = new Dictionary<int, int>();
        foreach (var file in elementFiles)
            foreach (Match m in element.Matches(file))
            {
                int[] ids = List(m.Groups[3].Value);
                if (m.Groups[2].Value == "2") normal.AddRange(ids);
                else boss.Add(Number(m.Groups[1].Value), ids.Single());
            }
        var slots = Regex.Match(bosses, """\["id"\]=""" + id + """,\["boss_grid"\]=\d+,\["boss_elem"\]=\{([\d,]+)\}""");
        int[] stages = List(slots.Groups[1].Value).Select(k => boss[k]).ToArray();
        if (stages.Length != 3 || normal.Count == 0) throw Invalid();
        var names = Labels.Matches(words).ToDictionary(m => (m.Groups[1].Value, Number(m.Groups[2].Value)), m => m.Groups[3].Value);
        var entries = normal.Concat(stages).Distinct().Select(Entry).ToArray();
        if (entries.Length != (id switch { 1014 => 26, 1024 or 1025 => 21, 1026 => 39, 1027 => 31, _ => 0 }))
            throw Invalid();
        return entries;

        EditEntry Entry(int key)
        {
            int start = monsters.IndexOf($"{{[\"class_id\"]={key},[\"name\"]=", StringComparison.Ordinal);
            if (start < 0) throw Invalid();
            var row = monsters[start..monsters.IndexOf("[\"package\"]=", start, StringComparison.Ordinal)];
            var dbase = row[row.IndexOf("[\"dbase\"]=", StringComparison.Ordinal)..];
            var original = List(Regex.Match(row, """\["skills"\]=\{([\d,]+)\}""").Groups[1].Value);
            int[] skills = original.Select(Skill).Where(s => s != 0).Distinct().ToArray();
            int family = Number(Read(row, "base_class_id")), style = Number(Read(row, "style"));
            bool isBoss = stages.Contains(key);
            if (isBoss != row.Contains("\"dungeon_boss\"") || skills.Length == 0) throw Invalid();
            string name = names[("monster", key)];
            string summary = $"{name} · 手游 {key} · 系列 {family} · 种族 {style}";
            if (!Identity.IsMatch(summary)) throw Invalid();
            List<EditField> fields =
            [
                new("基础生命值", Read(dbase, "hp"), min: 1, max: 99999, allowDecimal: !isBoss),
                new("基础攻击", Read(dbase, "attack"), max: 99999, allowDecimal: !isBoss),
                new("命中", Read(dbase, "accuracy"), max: 200),
                new("闪避", Read(dbase, "dodge"), max: 100)
            ];
            foreach (var f in fields) f.Group = "基础与成长";
            for (int i = 0; i <= skills.Length; i++)
            {
                bool add = i == skills.Length;
                string[] options = ["无", .. (add ? Common : Common.Append(skills[i]).Distinct()).Select(Choice)];
                fields.Add(new EditField(add ? "新增技能" : $"技能 {i + 1}", add ? "无" : Choice(skills[i]), options)
                    { Group = "技能" });
            }
            if (fields.Any(f => !f.IsValid)) throw Invalid();
            var detail = $"手游技能  {string.Join("、", original.Select(SkillName))}\n" +
                $"使用端游模型 {Model(id, key, family)} 和{(isBoss ? "首领" : "普通")}成长。技能栏显示适配后的端游技能，部分专用效果已替换或省略。";
            return new EditEntry($"{name}  ·  {key}  ·  {DlcMapData.Name(id)} {id}  ·  {(isBoss ? "Boss" : "怪物")}",
                detail, fields) { Summary = summary, IsBoss = isBoss, MapIds = [id], Section = MapSection.Enemy };
        }

        string SkillName(int key) => names[("skill", key)].Replace("【怪】", "");
        string Choice(int key) => $"{SkillName(key)} · {key}";
        static string Read(string row, string field) => Regex.Match(row, "\\[\"" + field + "\"\\]=([\\d.]+),").Groups[1].Value;
    }

    internal static IEnumerable<int> Bases(EditEntry[] enemies) => enemies.Where(e => !e.IsBoss)
        .Select(e => Number(Identity.Match(e.Summary).Groups[3].Value)).Distinct();

    internal static string Fields(int id, EditEntry[] entries)
    {
        var text = new StringBuilder("{");
        foreach (var e in entries)
        {
            var m = Identity.Match(e.Summary);
            var fields = e.Fields;
            if (!m.Success || fields.Count < 5 || fields.Any(f => !f.IsValid)) throw Invalid();
            int original = Number(m.Groups[2].Value), family = Number(m.Groups[3].Value);
            int[] skills = fields.Skip(4).Where(f => f.Value != "无")
                .Select(f => Number(f.Value[(f.Value.LastIndexOf(' ') + 1)..])).ToArray();
            if (skills.Distinct().Count() != skills.Length) throw new InvalidDataException($"{e.Title} 的技能不能重复。");
            text.Append(CultureInfo.InvariantCulture, $"{{id={30000 + original},base={30000 + family},model={Model(id, original, family)},");
            text.Append($"name=\"{m.Groups[1].Value}\",style={m.Groups[4].Value},boss={(e.IsBoss ? "true" : "false")},");
            text.Append($"hp={fields[0].Value},attack={fields[1].Value},accuracy={fields[2].Value},dodge={fields[3].Value},");
            text.Append("skills={").AppendJoin(',', skills).Append("}},");
        }
        return text.Append('}').ToString();
    }

    // 构建 25202915 的元素编号 21578–27000 空闲。每图占用 100 个编号，按固定编号分配，
    // 追加其他主图时不改变已安装主图的元素。怪物本体和系列号均偏移 30000，供击杀 DP 使用。
    // 伊甸的主题首领只有两个 B 类奖励槽。端游公式从三项中抽取，第三项复用第二项，避免奖励缺格。
    internal const string Source = """
        do
            local function copy(row)
                if type(row) ~= "table" then return row end
                local result = {}
                for k,v in pairs(row) do result[k] = copy(v) end
                return result
            end
            local function extend(key,make)
                patch(key,function(rows)
                    local templates = {}
                    for _,r in ipairs(rows) do templates[r.id or r.class_id] = r end
                    for _,m in ipairs(maps) do
                        if m.native and key == "dungeon_element" then
                            for id,value in pairs(m.parameters) do
                                local args = templates[id].args
                                if m.id == 1011 then args.left_crash_times = value
                                else args.drop_rate = value end
                            end
                        elseif not m.native then
                            local offset = 22000+(m.id-1014)*100
                            make(m,offset,templates,function(row) rows[#rows+1] = row end)
                        end
                    end
                end)
            end
            extend("monster",function(m,offset,models,add)
                for _,e in ipairs(m.enemies) do
                    local r = copy(models[e.model])
                    r.name,r.class_id,r.base_class_id,r.style = e.name,e.id,e.base,e.style
                    r.init_rule = e.boss and "dungeon_boss" or "dungeon_normal"
                    r.monster_type = e.boss and 3 or 1
                    r.dbase = {hp=e.hp,attack=e.attack,accuracy=e.accuracy,dodge=e.dodge}
                    if e.boss then
                        r.dbase.boss_click_range = {3,3}
                        r.dbase.boss_frame_icon = models[e.model].dbase.boss_frame_icon
                        r.dbase.monster_info_scale = 0.55
                    end
                    r.package,r.property_droped,r.special_droped = {normal={2,"search_point",30},better={2,"search_point",50}},"",""
                    r.soul_item,r.food_material,r.artifact_chips,r.photo_item = "","","",{}
                    r.skills,r.desc = copy(e.skills),{}
                    add(r)
                end
            end)
            extend("dungeon_element",function(m,offset,templates,add)
                local function spawn(sample,k)
                    local r = copy(templates[sample])
                    r.dungeon,r.id = m.id,offset+k
                    add(r)
                    return r
                end
                for _,k in ipairs({7,8,9,10,11,12,13,14,15,20}) do spawn(k,k) end
                local groups,order,stages = {},{},{}
                for _,e in ipairs(m.enemies) do
                    if e.boss then stages[#stages+1] = e.id
                    else
                        if not groups[e.base] then
                            groups[e.base] = {}
                            order[#order+1] = e.base
                        end
                        local g = groups[e.base]
                        g[#g+1] = e.id
                    end
                end
                for i,base in ipairs(order) do
                    local g = groups[base]
                    if base == 31552 then
                        for j=1,3 do
                            local r = spawn(1,60+j)
                            r.ratio,r.dbase.class_id = 0,g[j]
                        end
                    else
                        local r = spawn(math.min(i,5),30+i)
                        r.dbase.class_id = {g[1],g[2] or g[1],g[3] or g[#g]}
                    end
                end
                for i=1,3 do
                    local r = spawn(6,50+i)
                    r.dbase.class_id = stages[i] or stages[1]
                end
            end)
            extend("dungeon_boss",function(m,offset,templates,add)
                local r = copy(templates[1])
                r.id,r.boss_elem = m.id,{offset+51,offset+52,offset+53}
                r.monster_grids,r.monster_elems = {},{}
                if m.id == 1014 then
                    r.monster_grids = copy(templates[1].monster_grids)
                    for j=1,3 do r.monster_elems[j] = {offset+60+j,offset+60+j} end
                end
                add(r)
            end)
            for _,m in ipairs(maps) do
                if m.id == 1011 then
                    patch("dungeon_theme_boss",function(rows)
                        for _,row in ipairs(rows) do
                            local pool = row.bonus_elems.typeb
                            if row.id <= 11 and #pool == 2 then pool[3] = pool[2] end
                        end
                    end)
                end
            end
        end
        """;
}
