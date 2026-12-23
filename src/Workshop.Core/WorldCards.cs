using System.Globalization;

namespace Workshop.Core;

/// <summary>构建 25202915 的迷宫效果。按端游 prop 表的实际规则号和单位编译，拒绝不能精确表达的选项。</summary>
public static class WorldCards
{
    private static readonly Dictionary<string, int> Spells = new()
    {
        ["石肤术"] = 1, ["地震术"] = 2, ["地刺术"] = 3, ["超重力"] = 4,
        ["治疗术"] = 11, ["寒冰护盾"] = 12, ["冰锥术"] = 13, ["痊愈术"] = 14, ["极光屏障"] = 15,
        ["火球术"] = 21, ["失明术"] = 22, ["流星雨"] = 23, ["毁灭之刃"] = 24, ["末日审判"] = 25,
        ["闪电术"] = 31, ["静电场"] = 32, ["瓦解射线"] = 33, ["闪电链"] = 34, ["时间停止"] = 35,
        ["祝福术"] = 41, ["圣光弹"] = 42, ["神恩术"] = 43, ["天堂之拳"] = 44, ["神圣重生"] = 45,
        ["诅咒术"] = 51, ["死亡波纹"] = 52, ["吸能术"] = 53, ["变形术"] = 54, ["内爆术"] = 55
    };

    // 只接受完整的已核对转换，避免通过任意编号把道具转为缺失的法术。
    private static readonly Dictionary<string, (int Source, int Result)> Replacements = new()
    {
        ["治疗术→水雾术"] = (4011, 4018), ["石肤术→罗汉金身"] = (4001, 4007),
        ["火球术→熔岩爆裂"] = (4021, 4069), ["死亡波纹→亡者之拥"] = (4052, 4060),
        ["诅咒术→法老王诅咒"] = (4051, 4057), ["痊愈术→丰收之雨"] = (4014, 4019),
        ["天堂之拳→光之审判"] = (4044, 4049), ["内爆术→死亡宣判"] = (4055, 4068),
        ["瓦解射线→红宝石射线"] = (4033, 4037), ["静电场→弗兰肯静电场"] = (4032, 4038)
    };

    private static int Item(SkillCard c, string source)
    {
        int.TryParse(c.Reference, NumberStyles.None, CultureInfo.InvariantCulture, out int id);
        if (source == "指定道具" && (Creation.CarriedItems.Contains(id) || Creation.IsCustomItemId(id) ||
            id is 7220 or 15109 or 15178 or 15316 or 15625 or 15626 or 15627 or 15628 or 17540 or 17730)) return id;
        if (source == "指定卷轴" && (Spells.ContainsValue(id - 4000) || Replacements.Values.Any(s => s.Result == id))) return id;
        throw new InvalidDataException("请选已核对的指定道具或指定卷轴，引用填写数字编号，如太阳光 7258、火球术 4021。");
    }

    private static string Attribute(string name) => name switch
    {
        "攻击" => "attack", "魔力" => "magic", "生命上限" => "max_hp", "魔法上限" => "max_mp",
        "防御" => "defense", "命中" => "accuracy", "闪避" => "dodge", _ => ""
    };

    private static string DrawPool(string name) => name switch
    {
        "雇佣契约" => "15625~15628", "箭矢" => "arrow", "红黄牌" => "penalty_card",
        _ => throw new InvalidDataException("随机池仅支持雇佣契约、箭矢或红黄牌。")
    };

    /// <summary>只使用内置规则。每张示例都可以单独填写，不要求创建其他卡。</summary>
    public static IEnumerable<SkillCard> Examples()
    {
        yield return new("追加施法", "回合", "敌方", "当前目标", "指定法术", "每次事件一次", 1, 100, Reference: "闪电术", Interval: 2);
        yield return new("魔法强化", "常驻", "规则对象", "法术", "火系", "效果增幅", 50, 0);
        yield return new("卷轴转换", "获得", "规则对象", "法术", "指定卷轴", "固定替换", Reference: "治疗术→水雾术");
        yield return new("队友联动", "常驻", "友方", "仅自己", "主动技能", "威力", 20);
        yield return new("召唤单位", "入层", "友方", "指定召唤物", "周期召唤", "阵亡", 1, Reference: "帝国勇士", Interval: 2);
        yield return new("召唤物强化", "常驻", "友方", "全部召唤物", "全部召唤物", "加攻击", 5);
        yield return new("敌方转化", "击杀", "敌方", "当前目标", "死亡后转化", "同普通敌人", Reference: "僵尸", Condition: "人类");
        yield return new("入场携带", "入场", "规则对象", "背包", "主战或链接", "指定道具", 1, 0, Reference: "7258");
        yield return new("道具补给", "入层", "规则对象", "背包", "指定卷轴", "按层补给", 1, 5, Reference: "4021");
        yield return new("掉落与夺取", "击杀", "敌方", "当前目标", "击杀掉落", "指定道具", 1, Reference: "7220", Chance: 10);
        yield return new("制作与兑换", "入场", "规则对象", "背包", "抽取", "无", Value2: 1, Reference: "雇佣契约");
        yield return new("装备与道具强化", "常驻", "规则对象", "装备", "套装", "升级", 3, Reference: "21");
        yield return new("称号调整", "常驻", "规则对象", "称号", "巨龙系", "降低比例", 15);
        yield return new("商店与交易", "常驻", "规则对象", "商店", "宝物", "价格折扣", 10);
        yield return new("石板与楼层", "常驻", "地格", "所有石板", "解除看守", "当前层");
        yield return new("地格生成", "入层", "地格", "随机空地", "敌人", "随机合法位置", 1, Reference: "狼先生", Chance: 36);
        yield return new("侦测定位", "入层", "地格", "所有石板", "钥匙", "位置标记", 1, Chance: 80);
        yield return new("场景事件", "入层", "规则对象", "场景", "人物", "任意层", Reference: "仙女", Chance: 24);
        yield return new("模式增益", "常驻", "规则对象", "当前模式", "机甲", "基础能力", 0, 20, Reference: "攻击");
        yield return new("专属交互", "入层", "规则对象", "场景", "投票", "场景对象", Reference: "圆桌会议", Chance: 15);
    }

    /// <summary>只允许代码内的键与已核对的整数进入运行表。最后一项为 0 通用、1 仅主战、2 仅链接。</summary>
    private static string Prop(int rule, object key, int amount, int growth = 0, int role = 0) =>
        FormattableString.Invariant($"{{{rule},'{key}',{amount},{growth},{role}}}");

    public static void Validate(SkillCard card) => _ = Native(card);

    /// <summary>供离线校验及运行表生成共用。事件驱动的效果和其他模块负责的卡返回 nil。</summary>
    public static string Native(SkillCard card)
    {
        var c = card;
        string a = c.First, b = c.Second, name = c.Reference;
        int x = c.Value1 ?? 0, y = c.Value2 ?? 0, z = c.Value3 ?? 0;
        bool plain = c.Count == 1 && c.Rounds == 1 && c.TurnCost == 0 && c.Condition == "";
        bool fixedRule = plain && c.Interval == 1 && c.Chance == 100;
        bool self = c.Target == "友方" && c.Scope == "仅自己";
        bool backpack = c.Target == "规则对象" && c.Scope == "背包";
        bool magic = c.Target == "规则对象" && c.Scope == "法术";
        bool current = c.Target == "敌方" && c.Scope == "当前目标";
        void Require(bool valid, string rule)
        {
            if (!valid) throw new InvalidDataException($"{c.Effect} · {rule}");
        }
        void Fixed(string trigger, bool scope, string target)
        {
            Require(c.Trigger == trigger && scope, $"请选择{trigger}，对象范围选{target}。");
            Require(fixedRule, "仅支持单目标、单轮、100% 概率、间隔 1，不耗回合，不附加条件。");
        }

        switch (c.Effect)
        {
            case "属性增减":
                if (fixedRule && self && c.Trigger == "常驻" && b == "增加点数" && z == 0 &&
                    Attribute(a) is { Length: > 0 } key && x > 0 && y >= 0 && x + 4L * y <= 9999)
                    return Prop(200, key, x, y);
                return "nil";
            case "追加施法":
                Require(a == "指定法术" && b == "每次事件一次" && x == 1 && y == 100 && plain,
                    "仅支持指定法术、每次事件一次、次数 1、倍率 100%，不附加条件或回合消耗。");
                int spell = Spells.GetValueOrDefault(name);
                Require(spell is 13 or 21 or 31 or 33 or 42 or 51 or 53 or 55,
                    "请选择冰锥术、火球术、闪电术、瓦解射线、圣光弹、诅咒术、吸能术或内爆术。");
                if (c.Trigger == "回合" && current && c.Chance == 100 && c.Interval is >= 1 and <= 99)
                    return Prop(753, spell, c.Interval);
                Require(c.Interval == 1 && c.Chance > 0 && ((c.Trigger == "普攻" && current) ||
                    (c.Trigger == "受伤" && c.Target == "敌方" && c.Scope == "攻击来源")),
                    "普攻选当前目标，受伤选攻击来源，间隔均填 1。回合自动施法选当前目标、概率 100%、间隔 1–99 轮。");
                return Prop(c.Trigger == "普攻" ? 42 : 1379, spell, c.Chance * 10);
            case "魔法强化":
                Fixed("常驻", magic, "规则对象 · 法术");
                Require(x is >= 1 and <= 999 && y == 0, "增量填 1–999，上限填 0。");
                bool single = a == "指定法术";
                int id = Spells.GetValueOrDefault(name);
                Require(!single || id > 0, "请引用基础法术名，如火球术。");
                string style = a switch
                {
                    "火系" => "1", "水系" => "2", "气系" => "4", "光系" => "8", "暗系" => "16", "土系" => "32",
                    "全部" => "all", "辅助类" => "assist", "伤害类" => "damage", "恢复类" => "cure", _ => ""
                };
                if (b == "效果增幅" && single) return Prop(8, id, x * 10);
                if (b == "效果增幅" && style.Length > 0) return Prop(14, style, x * 10);
                if (b == "降低耗魔" && single) return Prop(205, id, x);
                if (b == "降低耗魔" && int.TryParse(style, out int element)) return Prop(211, element, x);
                if (b == "延长持续" && single && id is 4 or 13 or 22 or 24 or 25 or 35 or 41) return Prop(204, id, x);
                if (b == "延长持续" && a is "全部" or "辅助类") return Prop(204, style, x);
                throw new InvalidDataException("魔法强化 · 降耗限指定法术或单系。延长持续限已核对的持续法术、全部或辅助类。暂不支持提高暴击。");
            case "卷轴转换":
                Fixed("获得", magic, "规则对象 · 法术");
                var pair = Replacements.GetValueOrDefault(name.Replace("->", "→"));
                Require(a == "指定卷轴" && b == "固定替换" && pair.Source > 0, "仅支持原生固定替换，引用如“治疗术→水雾术”。");
                return Prop(829, pair.Source, pair.Result);
            case "队友联动":
                Fixed("常驻", self, "友方 · 仅自己");
                Require(a == "主动技能" && b == "威力" && name == "" && x is >= 1 and <= 999,
                    "仅支持主动技能威力整体提高 1–999%，不能限定单个队员。");
                return Prop(185, 1, x * 10);
            case "召唤单位":
                int summon = name switch { "小涅叽" => 124, "量产开罗君" => 136, "量产开罗姬" => 137, "帝国勇士" => 139, _ => 0 };
                Require(plain && c.Chance == 100 && c.Target == "友方" && c.Scope == "指定召唤物" &&
                    b == "阵亡" && x == 1 && y == 0, "选指定召唤物、阵亡，每次 1 只，上限留空由端游控制，概率 100%，不附加条件。");
                if (a == "指定单位" && c.Trigger == "入场" && c.Interval == 1 && summon is 124 or 136 or 137)
                    return Prop(481, summon, 1);
                Require(a == "周期召唤" && c.Trigger == "入层" && c.Interval is >= 1 and <= 99 && summon is 136 or 137 or 139,
                    "入场指定单位支持小涅叽、量产开罗君或量产开罗姬。入层每 1–99 层可召唤量产开罗君、量产开罗姬或帝国勇士。");
                return Prop(1298, $"{c.Interval}~{summon}", 1);
            case "召唤物强化":
                Fixed("常驻", c.Target == "友方" && c.Scope == "全部召唤物", "友方 · 全部召唤物");
                string attr = b switch { "加攻击" => "attack", "加魔力" => "magic", "加生命" => "hp", _ => "" };
                Require(a == "全部召唤物" && attr != "" && x is >= 1 and <= 9999 && z == 0,
                    "仅支持全部召唤物常驻加攻、加魔力或加生命，持续填 0。");
                return Prop(261, attr, x);
            case "敌方转化":
                Require(c.Trigger == "击杀" && current && a == "死亡后转化" && b == "同普通敌人" && y == 0 &&
                    c.Chance > 0 && c.Interval == 1 && c.TurnCost == 0 && c.Rounds == 1 && c.Count == 1,
                    "仅支持击杀当前目标后按种族转化，首领按同普通敌人处理，无强化与额外消耗。");
                int species = c.Condition switch { "人类" => 16, "野兽" => 2, "植物" => 8, "亡灵" => 1, "恶魔" => 32, _ => 0 };
                Require((species is 16 or 2 or 8 && name == "僵尸") || (species is 1 or 32 && name == "炽天使"),
                    "条件填人类、野兽或植物时引用僵尸，亡灵或恶魔时引用炽天使。地图已清空或无空位时不召唤。");
                return Prop(1237, name == "僵尸" ? $"{species}~100064" : $"{species}~100164", c.Chance * 10);
            case "入场携带":
                Fixed("入场", backpack, "规则对象 · 背包");
                Require(x >= 1 && y >= 0 && x + 4L * y <= 99, "初始数量须为正，五级最多 99 件。");
                int role = a switch
                {
                    "主战或链接" => 0, "仅主战" => 1, "仅链接" => 2,
                    _ => throw new InvalidDataException("入场携带 · 请选择携带角色。")
                };
                if (b == "随机池") return Prop(role == 1 ? 486 : 472, DrawPool(name), x, y, role);
                return Prop(role == 1 ? 245 : 246, Item(c, b), x, y, role);
            case "道具补给":
                Require(backpack && plain && c.Chance > 0 && c.Interval == 1 && x is >= 1 and <= 99,
                    "选规则对象 · 背包，每次 1–99 件，公共间隔填 1，单轮且无额外条件。");
                Require((b == "直接给予" && c.Trigger is "入层" or "回合" or "击杀") ||
                    (y is >= 1 and <= 999 && ((b == "按层补给" && c.Trigger == "入层") || (b == "按轮补给" && c.Trigger == "回合"))),
                    "按层选入层，按轮选回合，补给间隔填 1–999。直接给予支持入层、回合或击杀。");
                Require(y <= 1 || c.Chance == 100, "间隔大于 1 时请使用 100% 概率。");
                _ = Item(c, a);
                return "nil";
            case "掉落与夺取":
                Require(c.Trigger == "击杀" && (current || backpack) && plain && c.Interval == 1 && c.Chance > 0 && x == 1,
                    "选击杀，范围选当前目标或背包，每次 1 件，间隔 1，单轮且无额外条件。");
                if (a == "拘魂" && b == "随机池" && name == "灵魂") return Prop(98, 1, c.Chance * 10);
                Require(a == "击杀掉落", "支持击杀掉落或拘魂，拘魂选随机池并引用“灵魂”。");
                if (b == "随机池" && name == "器官") return Prop(798, "ripper", c.Chance * 10);
                return Prop(798, Item(c, b), c.Chance * 10);
            case "制作与兑换":
                Fixed("入场", backpack, "规则对象 · 背包");
                Require(a == "抽取" && b == "无" && y is >= 1 and <= 9 && z == 0,
                    "支持入场免材料抽取，产量填 1–9，最高品阶留空。消耗材料的配方尚未接入。");
                return Prop(472, DrawPool(name), y);
            case "装备与道具强化":
                Fixed("常驻", c.Target == "规则对象" && c.Scope == "装备", "规则对象 · 装备");
                if (a == "神器" && b == "属性放大" && name == "" && y is >= 1 and <= 100) return Prop(85, 1, y * 10);
                Require(b == "升级" && x is >= 1 and <= 6, "仅支持装备或套装的天赋强化等级 1–6，或全部神器属性放大 1–100%。");
                int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int equip);
                if (a == "装备" && equip is >= 5225 and <= 5239) return Prop(815, equip, x);
                if (a == "套装" && equip is >= 1 and <= 22 && equip is not (4 or 7)) return Prop(816, equip, x);
                throw new InvalidDataException("装备与道具强化 · 暂限装备编号 5225–5239，或套装编号 1–22（不含 4 和 7）。");
            case "称号调整":
                Fixed("常驻", c.Target == "规则对象" && c.Scope == "称号", "规则对象 · 称号");
                int type = a switch { "战斗系" => 1, "魔法系" => 2, "冒险系" => 4, "巨龙系" => 8, "恶魔系" => 16, _ => 0 };
                if (b == "降低比例" && x is >= 1 and <= 90 && a == "副系") return Prop(111, 1, x * 10);
                if (b == "降低比例" && x is >= 1 and <= 90 && type > 0) return Prop(48, type, x * 10);
                Require(b == "减少点数" && x is >= 1 and <= 9999 && type > 0, "仅支持分系减少 1–9999 点或降低 1–90%。副系只支持比例。");
                return Prop(1496, type, x);
            case "商店与交易":
                Fixed("常驻", c.Target == "规则对象" && c.Scope == "商店", "规则对象 · 商店");
                string store = a switch { "宝物" => "treasure", "卷轴" => "spell", _ => "" };
                Require(store != "" && name == "" && ((b == "增售商品" && x is >= 1 and <= 3) ||
                    (b == "价格折扣" && x is >= 1 and <= 30)), "宝物或卷轴商店可随机增售 1–3 件，或降价 1–30%，商品名留空。");
                return b == "增售商品" ? Prop(262, store, x) : Prop(105, store, x * 10);
            case "石板与楼层":
                Fixed("常驻", c.Target == "地格" && c.Scope == "所有石板", "地格 · 所有石板");
                Require(a == "解除看守" && b == "当前层" && x == 0, "仅支持解除当前层全部石板的看守，格数留空。");
                return Prop(823, 1, 1);
            case "地格生成":
                // 821 使用地格 class 而非怪物编号。位置、出现条件和掉落交由原生地图生成流程结算。
                Require(c.Trigger == "入层" && c.Target == "地格" && c.Scope == "随机空地" && plain && c.Interval == 1 &&
                    b == "随机合法位置" && x == 1 && y == 0 && z == 0 && c.Chance > 0,
                    "选入层、地格 · 随机空地、随机合法位置，数量 1，无自定延迟和持续时间。");
                if (a == "建筑" && name == "圆桌会议") return Prop(1221, 3083, c.Chance * 10);
                if (a == "建筑" && name == "游戏机") return Prop(953, 1, c.Chance * 10);
                int gridClass = name switch { "狼先生" => 279, "被感染的高中生" => 3149, "恐龙" => 3678, _ => 0 };
                Require(a == "敌人" && gridClass > 0, "仅支持狼先生、被感染的高中生、恐龙，或建筑圆桌会议、游戏机。");
                return Prop(821, gridClass, c.Chance * 10);
            case "侦测定位":
                Require(c.Trigger == "入层" && c.Target == "地格" && c.Scope == "所有石板" && plain && c.Interval == 1 &&
                    c.Chance > 0 && b == "位置标记" && x is 0 or 1, "选入层、地格 · 所有石板、位置标记，标记数量填 0 或 1，间隔 1。");
                if (a == "钥匙") return Prop(764, 1, c.Chance * 10);
                Require(a == "隐藏物" && c.Chance == 100 && x == 0, "可侦测钥匙，或以 100% 概率侦测洞窟全部隐藏物。");
                return Prop(763, "detective", 1);
            case "场景事件":
                Require(c.Trigger == "入层" && c.Target == "规则对象" && c.Scope == "场景" && plain && c.Interval == 1 &&
                    c.Chance > 0 && b == "任意层" && x == 0 && y == 0, "选入层、规则对象 · 场景、任意层，出现次数与最短间隔留空，由原版决定。");
                if (a == "人物" && name == "仙女") return Prop(128, 1, c.Chance * 10);
                if (a == "建筑" && name == "圆桌会议") return Prop(1221, 3083, c.Chance * 10);
                throw new InvalidDataException("场景事件 · 只支持人物“仙女”或建筑“圆桌会议”。");
            case "模式增益":
                Fixed("常驻", c.Target == "规则对象" && c.Scope == "当前模式", "规则对象 · 当前模式");
                if (a == "机甲" && b == "基础能力" && name is "攻击" or "魔力" or "生命上限" or "魔法上限" && x == 0 && y is >= 1 and <= 100)
                    return Prop(1340, Attribute(name), y * 10);
                string stat = name switch { "战力" => "fight_ability", "火力" => "fire", "装甲" => "armor", "机动" => "speed", "幸运" => "luck", _ => "" };
                Require(a == "迷宫支援" && b == "基础能力" && stat != "" && x is >= 1 and <= 250000 && y == 0,
                    "机甲基础能力支持攻魔或生命、魔法上限的百分比，迷宫支援支持战力、火力、装甲、机动、幸运的固定值。");
                return Prop(265, stat, x);
            case "专属交互":
                Require(c.Trigger == "入层" && c.Target == "规则对象" && c.Scope == "场景" && plain && c.Interval == 1 &&
                    c.Chance > 0 && b == "场景对象" && x == 0, "选入层、规则对象 · 场景、场景对象，次数留空。交互由原生场景管理。");
                if (a == "投票" && name == "圆桌会议") return Prop(1221, 3083, c.Chance * 10);
                if (a == "小游戏" && name == "游戏机") return Prop(953, 1, c.Chance * 10);
                throw new InvalidDataException("专属交互 · 投票引用“圆桌会议”，小游戏引用“游戏机”。不执行外部脚本。");
            default:
                return "nil";
        }
    }
}
