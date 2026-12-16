using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>将已核对的满档能力接到端游的被动结算与主动技系统。未匹配的词条不产生效果。</summary>
internal static class DlcSkills
{
    // 以下规则只适用于发布清单限定的第一版包。所有参数都是内置值，包内文字不作为代码。
    // @ 在生成技能行时替换为玩家所选的端游阵营。百分比按千分值，套装和装备使用天赋等级。
    private static string Prop(int rule, object key, int amount, int end = -1) =>
        FormattableString.Invariant($"\"prop({rule},{key},{amount},{end})\"");

    private static string[] NativeTalent(DlcHero hero)
    {
        var text = hero.TalentText;
        foreach (var (name, key) in Monsters)
        {
            if (text.StartsWith($"同阵营冈布奥攻击{name}时，造成额外伤害+5%", StringComparison.Ordinal))
                return [Prop(41, "@_" + key, 50)];
            if (text.StartsWith($"同阵营冈布奥受{name}攻击时，所受伤害降低", StringComparison.Ordinal))
                return [Prop(1870, "@_" + key, text.Contains("10%") ? 100 : 50)];
        }
        foreach (var (element, style) in Elements)
            if (text.Contains($"同阵营冈布奥施放魔法时，所有{element}系魔法效果+10%"))
                return [Prop(1528, "@+" + style, 100)];
        if (text.StartsWith("同阵营冈布奥穿戴5件以上装备", StringComparison.Ordinal))
        {
            if (text.Contains("攻击+6")) return [Prop(1685, "@_5_attack", 6)];
            if (text.Contains("魔力+6")) return [Prop(1685, "@_5_magic", 6)];
            if (text.Contains("生命值+60")) return [Prop(1685, "@_5_hp", 60)];
            if (text.Contains("魔法值+60")) return [Prop(1685, "@_5_mp", 60)];
        }
        if (text.StartsWith("迷宫中，【", StringComparison.Ordinal) && text.Contains("】属性提升"))
        {
            int target = hero.Id switch
            {
                16 => 9, 97 => 3, 128 => 21, 205 => 2, 224 => 20,
                230 => 18, 242 => 8, 265 => 19, 302 => 17,
                101 => 5225, 85 => 5227, 202 => 5228, 93 => 5229, 119 => 5231, 86 => 5232,
                192 => 5234, 191 => 5235, 231 => 5236, 228 => 5237, 203 => 5239,
                _ => 0
            };
            if (target > 0) return [Prop(target < 100 ? 816 : 815, target, 6)];
        }
        return hero.Id switch
        {
            // 所有角色、同阵营或同系。复用游戏规则，让引擎根据当前主战角色判断范围。
            29 => [Prop(200, "attack", 6), Prop(200, "magic", 6)],
            35 or 139 or 144 or 146 => [Prop(573, "@", 6), Prop(578, "@", 60)],
            58 or 104 => [Prop(595, "@", 3), Prop(578, "@", 60)],
            140 => [Prop(573, "@", 6), Prop(584, "@", 180)],
            172 or 207 => [Prop(577, "@", 4), Prop(579, "@", 30)],
            147 => [Prop(749, 4, 4), Prop(747, 4, 60)],
            90 => [Prop(717, "@", 30)],
            190 => [Prop(718, "@", 30)],
            84 or 102 => [Prop(719, "@", 30)],
            // 施法、称号、状态、战利品和入场奖励。
            22 => [Prop(8, 1, 300), Prop(575, 1, 180)],
            42 => [Prop(8, 3, 300), Prop(300, 3, 1)],
            49 => [Prop(8, 41, 300), Prop(204, 41, 3)],
            62 => [Prop(8, 4, 300), Prop(204, 4, 3)],
            63 => [Prop(8, 42, 300), Prop(308, 42, 300)],
            64 => [Prop(226, 5, 5)],
            65 => [Prop(8, 33, 300)],
            68 => [Prop(8, 2, 300), Prop(576, 2, 1)],
            123 => [Prop(200, "cannon", 12)],
            127 => [Prop(8, 14, 300), Prop(273, 4014, 30)],
            245 => [Prop(1486, 1, 4)],
            248 => [Prop(8, 320, 300), Prop(1202, "5~300", 1000)],
            249 => [Prop(193, 1, 100)],
            255 => [Prop(12, "mp", 360)],
            263 => [Prop(319, "20~42~3~3201", 100)],
            264 => [Prop(281, "gun_only_endless", 10)],
            272 => [Prop(854, 2517, 500)],
            277 => [Prop(1527, "burn", 12)],
            278 => [Prop(1527, "spin", 12)],
            279 => [Prop(1527, "curse", 12), Prop(1527, "curse_magic", 12)],
            280 => [Prop(1527, "lost_light", 12)],
            313 => [.. Enumerable.Range(4021, 3).Select(id => Prop(324, id, 50, 102))],
            314 => [.. Enumerable.Range(5021, 3).Select(id => Prop(323, id, 5, 202))],
            // 局外生产与消耗。
            9 => [Prop(21, 1002, 240), Prop(21, 1003, 240)],
            15 => [Prop(21, 1004, 240), Prop(21, 1005, 240)],
            34 => [Prop(21, 1006, 240), Prop(21, 1007, 240)],
            43 => [Prop(244, 1, 180)],
            71 => [Prop(71, "food", 300)],
            80 => [Prop(21, 1009, 240)],
            81 => [Prop(21, 1008, 240)],
            126 => [Prop(274, "pearl", 60000)],
            181 or 182 or 183 or 184 => [Prop(299, 1, 6)],
            194 => [Prop(244, "wonders", 180)],
            421 => [Prop(295, 1, 3000000)],
            // 探险试剂、荒野探索和遗迹属性，仍需对应玩法开放。
            28 => [Prop(63, 1, 600)],
            105 => [Prop(1002, "fight_ability", 30000), Prop(1002, "fire", 2),
                Prop(1002, "armor", 2), Prop(1002, "speed", 2), Prop(1002, "luck", 2)],
            106 or 211 => [Prop(1002, "fight_ability", 30000), Prop(1002, "fire", 6)],
            107 => [Prop(1002, "fight_ability", 30000), Prop(1002, "speed", 6)],
            108 or 225 => [Prop(1002, "fight_ability", 30000), Prop(1002, "armor", 6)],
            109 => [Prop(1002, "fight_ability", 30000), Prop(1002, "luck", 6)],
            167 => [Prop(1001, "fight_ability", 30000), Prop(1001, "speed", 6)],
            171 => [Prop(293, 1, 150)],
            200 => [Prop(1001, "fight_ability", 30000), Prop(1001, "fire", 6)],
            254 => [Prop(1001, "skill_rate_change", 180)],
            256 => [Prop(1032, "defenser_skill_rate", 180)],
            273 => [Prop(1045, 1, 100)],
            274 => [Prop(1029, 2, 100)],
            275 => [Prop(1005, 1, 180)],
            295 => [Prop(1032, "skill_rate_change", 180)],
            298 => [Prop(1002, "skill_rate_change", 180)],
            299 => [Prop(1002, "defenser_skill_rate", 180)],
            301 => [Prop(1001, "defenser_skill_rate", 180)],
            303 => [Prop(1049, "combat_effectiveness", 60)],
            315 => [Prop(1050, 2, 50)],
            // 九柱神专用属性在 apply_passive_skills 按本次主战筛选，不影响其他角色。
            406 => [Prop(200, "attack", 6)],
            407 => [Prop(200, "max_hp", 60)],
            417 => [Prop(200, "magic", 6)],
            418 => [Prop(200, "max_mp", 60)],
            // 此构建由 SkyCombatM 和 NewAirShipM 读取天空战加成，外域舰队没有相应规则。
            82 => [Prop(1000, "fire", 6), Prop(1000, "armor", 12)],
            83 => [Prop(1000, "fire", 12), Prop(1000, "speed", 12)],
            252 => [Prop(1000, "fire", 12), Prop(1000, "luck", 6)],
            169 => [Prop(1000, "fight_ability", 30000), Prop(1003, 1, 6)],
            137 or 152 => [Prop(1000, "fight_ability", 30000), Prop(1000, "speed", 6)],
            138 or 151 => [Prop(1000, "fight_ability", 30000), Prop(1000, "fire", 6)],
            143 => [Prop(1000, "fight_ability", 30000), Prop(1000, "luck", 6)],
            195 => [Prop(1000, "fight_ability", 30000), Prop(1000, "armor", 6)],
            _ => []
        };
    }

    // 部分端游公式仍按规则名称查询数值，但 prop 表已移除对应编号。
    // 只为相关公式提供只读参数，不把手游编号解释为同号的端游效果。
    private static string AdditionalTalent(int id) => id switch
    {
        199 => "{'tech_speed',1,60}",
        221 => "{'tech_speed',1,120}",
        208 or 209 => "{'clone_base_limit',1,6}",
        210 => "{'clone_base_limit',1,12}",
        213 => "{'clone_fight_ability','high',1000}",
        214 => "{'clone_speed','all',50}",
        216 => "{'star_levy',1,200}",
        217 => "{'outland_cost','goodwill',300},{'add_friendship',1,3}",
        218 => "{'clone_energy',2,60}",
        219 => "{'clone_fight_ability','low',250}",
        232 => "{'satellite_max_level',1,5}",
        233 => "{'outland_gumball_attrib','fight_ability',600}",
        234 => "{'clone_energy',1,60}",
        258 => "{'clone_fight_ability','outland_super',5000}",
        266 => "{'energy_container_add','all',36000}",
        267 => "{'outland_gumball_attrib','fight_ability_2',2000}",
        268 => "{'outland_gumball_attrib','fight_ability_1',2000}",
        270 => "{'outland_gumball_attrib','fight_ability_4',2000}",
        286 => "{'clone_speed','all',150}",
        294 => "{'clone_energy',4,60}",
        308 or 309 or 310 => FormattableString.Invariant(
            $"{{'energy_hall_add',{14000 + id - 308},5}},{{'energy_container_add',{14000 + id - 308},50000}}"),
        // 舰队属性在 query_fleet_data 返回的副本中累加。第四项限定阵营。
        215 => "{'fleet','fight_ability',50000},{'fleet','speed',6}",
        220 => "{'fleet','fight_ability',50000},{'fleet','luck',6}",
        239 => "{'fleet','fight_ability',50000},{'fleet','fire',6}",
        271 => "{'fleet','fight_ability',50000},{'fleet','armor',6}",
        257 => "{'fleet','fire',15}",
        259 => "{'fleet','armor',15}",
        285 => "{'fleet','artifacts',2000,2}",
        289 => "{'fleet','speed',30}",
        290 => "{'fleet','luck',30}",
        291 => "{'fleet','armor',30}",
        292 => "{'fleet','fire',30}",
        293 => "{'fleet','luck',18}",
        307 => "{'fleet','clones',6000,nil,1,30}",
        321 => "{'fleet','clones',9000,nil,2,15}",
        342 => "{'fleet','fight_ability',25000},{'fleet','fire',5},{'fleet','armor',5},{'fleet','speed',5},{'fleet','luck',5}",
        343 => "{'fleet','artifacts',500}",
        344 => "{'fleet','clones',12000,nil,4,5}",
        373 => "{'fleet','robots',10000}",
        _ => ""
    };

    // 仅有奖励、解锁或社交用途的默认天赋不参与属性结算。转配端游天赋后仍按所选技能处理。
    private static string? OutsideGameplay(int id) => id switch
    {
        91 or 124 or 131 or 133 or 149 or 154 or 155 or 157 or 165 or 166 or 185 or 187 or 193 or
        243 or 260 or 262 or 397 or 402 or 403 or 410 or 420 => "扫荡奖励",
        168 or 180 or 206 or 226 or 261 or 276 or 327 or 351 or 370 or 388 or 391 or 405 or 422 => "头像解锁",
        198 or 204 or 408 => "签到奖励",
        122 or 189 or 201 => "马戏团礼包或奖励",
        134 or 186 or 229 or 227 => "联盟或社交功能",
        110 or 179 or 212 or 404 => "局外奖励",
        _ => null
    };

    private static (string Summary, string[] Props) Talent(DlcHero hero)
    {
        if (OutsideGameplay(hero.Id) is string name) return (name + "，无挂树属性", []);
        var props = NativeTalent(hero);
        if (props.Length == 0 && AdditionalTalent(hero.Id).Length == 0)
            throw new InvalidDataException($"DLC {hero.Id} 缺少挂树规则。");
        string summary = hero.Id switch
        {
            28 => "探险试剂售价降低60%，不解锁新配方",
            29 => "所有冈布奥攻击和魔力各增加6点",
            257 => "额外伤害改为外域舰队火力+15",
            259 => "降低伤害改为外域舰队装甲+15",
            285 => "奥鲁维外域舰队每装备一件神器，战力+2000",
            286 => "克隆体医疗速度改为培育速度+15%",
            293 => "暴击伤害改为外域舰队幸运+18",
            342 => "改为外域舰队战力+25000，火力、装甲、机动、幸运各+5",
            343 => "外域舰队每装备一件神器，战力+500",
            167 => "端游开放遗迹守护时，舰队战力+30000、机动+6",
            200 => "端游开放遗迹守护时，舰队战力+30000、火力+6",
            254 => "端游开放遗迹守护时，舰队秘宝发动概率+18%",
            256 => "端游开放遗迹反击时，敌方舰队秘宝发动概率降低18%",
            295 => "端游开放遗迹反击时，舰队秘宝发动概率+18%",
            298 => "端游开放遗迹挑战时，舰队秘宝发动概率+18%",
            299 => "端游开放遗迹挑战时，敌方舰队秘宝发动概率降低18%",
            301 => "端游开放遗迹守护时，敌方舰队秘宝发动概率降低18%",
            315 => "端游开放天空战时，奥鲁维之刃秘宝伤害+5%",
            _ => ""
        };
        return (summary, props);
    }

    private static readonly (string Name, string Key)[] Monsters =
        [("亡灵", "1"), ("野兽", "2"), ("元素", "4"), ("植物", "8"), ("人类", "16"),
            ("恶魔", "32"), ("机械", "64"), ("BOSS", "boss")];
    private static readonly (string Element, int Style)[] Elements =
        [("火", 1), ("水", 2), ("气", 4), ("光", 8), ("暗", 16), ("土", 32)];

    // 只有核对过全五级链及道具引用的十个专属直接使用端游编号。同号异名的技能不能复用。
    private static int NativeSpecial(int id) => id switch
    {
        35 => 841, 62 => 9111, 63 => 9121, 64 => 9131, 82 => 9311, 83 => 9321,
        169 => 3681, 333 => 22321, 334 => 22331, 335 => 22341, _ => 0
    };

    // 主动技的施放逻辑、消耗和能量字段在运行时读取端游配置。只关联确认过单一能量来源的技能。
    private static (int Rule, int Gain) Energy(int id) => id switch
    {
        16 or 149 => (597, 5),
        58 or 90 or 193 or 257 => (716, 3),
        93 => (716, 2),
        259 or 341 => (599, 10),
        68 or 202 or 358 => (599, 15),
        290 => (599, 16),
        146 or 199 or 214 or 215 or 216 or 226 or 234 or 258 or 261 or 280 or 286 or 292
            or 307 or 313 or 328 or 331 or 338 or 342 or 343 or 344 or 345 or 348 or 365
            or 367 or 379 or 381 => (599, 20),
        122 or 137 or 138 or 220 or 248 or 260 or 267 or 277 or 282 or 295 or 330 => (599, 25),
        107 or 108 or 109 or 299 => (599, 30),
        42 => (599, 50),
        _ => default
    };

    // 245、23、486 和 544 仅出战生效，246 和 472 也可通过灵魂链接携带。
    // 让原版按迷宫类型发放物品，按卷轴自身的间隔补给，不在角色列表刷新时写入背包。
    private static (string Summary, string[] Props) Carry(string name, int item, int count = 1) =>
        ("出战携带" + name, [Prop(245, item, count)]);

    private static string[] Scrolls(int item, int count, bool direct = false) =>
        [direct ? Prop(245, item, count) : Prop(23, item, count * 1000), Prop(544, item, 1)];

    private static (string Summary, string[] Props) SpecialRules(int id) => id switch
    {
        // 附属触发、能量和主动施放共同构成一条专属。能量与施放行由运行时按版本匹配。
        16 => ("拘禁灵魂，出战携带大恶魔之角并补给流星雨",
            [Prop(112, 108, 500), Prop(245, 8107, 1), Prop(544, 4023, 1)]),
        42 => Carry("戈耳工之眼", 8103),
        58 => ("出战携带合金盾牌", [Prop(23, 8135, 1000)]),
        68 => Carry("火种源", 8191),
        93 => Carry("格斗家束带", 8208),
        107 => ("变异体链接加成，出战携带战斗力探测器", [Prop(926, "crit", 350), Prop(245, 8211, 1)]),
        108 => ("变异体链接加成，出战携带战斗力探测器", [Prop(926, "smash", -300, 3), Prop(245, 8211, 1)]),
        109 => Carry("战斗力探测器", 8211),
        122 => ("忽视敌人双抗，出战携带王牌Joker", [Prop(43, "attack", 100), Prop(43, "magic", 100), Prop(245, 15325, 1)]),
        137 => ("携带黄金箭", [Prop(246, 8297, 1)]),
        138 => Carry("飞碟传送器", 7674),
        146 => Carry("地精扳手", 8318),
        149 => Carry("部落徽记", 7742),
        193 => Carry("芭蕉扇", 15085),
        199 => ("能量累积加速，出战携带并补给吸能术", [Prop(160, 1, 500), .. Scrolls(4053, 3)]),
        202 => ("携带跃迁卷轴", [Prop(246, 15160, 1)]),
        214 => ("出战携带5张瓦解射线", [Prop(23, 4033, 5000)]),
        215 => Carry("合金手铐", 15186),
        216 => Carry("宇宙立方体", 15187),
        220 => ("出战携带并补给瓦解射线", Scrolls(4033, 2)),
        226 => ("黑死病成长，出战携带鸦嘴鬼医的面具",
            [Prop(854, "11092_add", 300), Prop(854, "11092_max", 1500), Prop(245, 16536, 1)]),
        234 => Carry("3枚辐射石", 15388, 3),
        248 => ("出战携带并补给寒冰护盾", Scrolls(4012, 3, true)),
        257 => ("狂暴攻击加成，出战携带熊皮", [Prop(629, 1, 150), Prop(245, 16604, 1)]),
        258 => ("海妖之歌状态加成，出战携带并补给痊愈术",
            [Prop(630, 1, 200), Prop(630, 1, 5), .. Scrolls(4014, 3, true)]),
        259 => ("出战携带并补给神恩术", Scrolls(4043, 3, true)),
        260 => ("出战携带并补给寒冰护盾", Scrolls(4012, 3)),
        261 => Carry("旅行背包", 15543),
        267 => ("出战携带并补给天堂之拳", Scrolls(4044, 3)),
        277 => Carry("2枚地狱结晶", 15701, 2),
        280 => Carry("强力止痛药", 15702),
        282 => ("分身协攻，出战携带影子卷轴", [Prop(964, 1, 1), Prop(245, 15703, 1)]),
        286 => ("出战携带并补给治疗术", Scrolls(4011, 5)),
        290 => Carry("五芒星手环", 16661),
        292 => ("出战携带5张随机火系卷轴", [Prop(486, "4021~4025", 5)]),
        295 => ("攻击施加印记，出战携带名簿", [Prop(1582, 1, 1), Prop(245, 15793, 1)]),
        299 => Carry("培养基", 15795),
        307 => Carry("2张变形术", 4054, 2),
        313 => ("太极八卦阵减益，出战携带八卦图", [Prop(637, 1, 90), Prop(245, 16692, 1)]),
        328 => Carry("负能戒指", 16946),
        330 => Carry("构筑之眼", 16948),
        331 => Carry("疾走之靴", 16949),
        338 => ("携带入阵曲", [Prop(246, 17580, 1)]),
        341 => ("携带传统墨汁", [Prop(246, 17586, 1)]),
        342 => Carry("混沌之火", 17594),
        343 => Carry("魔幻斗篷", 16961),
        344 => ("出战携带并补给吸能术", Scrolls(4053, 2, true)),
        345 => Carry("教皇腰带", 5155),
        348 => ("洁癖加成，出战携带并补给圣光弹", [Prop(983, "cleanliness", 300), .. Scrolls(4042, 3, true)]),
        358 => Carry("罗盘", 16977),
        365 => Carry("统帅铠甲", 16981),
        367 => Carry("铁链", 16984),
        379 => Carry("向日葵", 17723),
        381 => Carry("蛊惑之眼", 40017),
        // 被动专属的触发、装备、补给和卷轴转换走同一技能链，转配原生技能时一并替换。
        22 => ("魔力熔炉抵伤，出战携带并补给石肤术", [Prop(564, 300, 5), .. Scrolls(4001, 5)]),
        34 => ("攻击触发闪电术，出战携带5份淬火精华", [Prop(902, 31, 250), Prop(245, 7303, 5)]),
        49 => ("圣光印记、免疫诅咒、魔法值上限+200，出战携带并补给祝福术",
            [Prop(405, "curse", 1), Prop(200, "max_mp", 200), Prop(919, 49, 5), .. Scrolls(4041, 5)]),
        80 => ("远古记忆，出战携带并补给神恩术", [Prop(924, 2000, 250, 10), .. Scrolls(4043, 3)]),
        81 => ("泰坦护盾，出战携带黄金之种", [Prop(923, 500, 100), Prop(245, 8143, 1)]),
        85 => ("副系称号消耗降低30%，出战携带真十字架", [Prop(111, 1, 300), Prop(245, 8224, 1)]),
        91 => ("潜行及翻板闪避，出战携带间谍训练手册", [Prop(925, "dodge", 5), Prop(823, 1, 1), Prop(245, 8194, 1)]),
        97 => ("攻击触发死亡波纹，出战携带刺客面罩", [Prop(42, 52, 400), Prop(245, 8210, 1)]),
        104 => ("攻击触发强力地震术，出战携带完整的象牙", [Prop(42, 86, 150), Prop(245, 7482, 1)]),
        119 => ("对人类增伤、击杀提升攻击，出战携带3瓶鲜血", [Prop(41, 16, 500), Prop(933, "attack", 15, 1), Prop(245, 7029, 3)]),
        127 => ("新敌人出现时概率冰冻，出战携带雪人的冰晶", [Prop(130, 1, 400, 3), Prop(245, 8271, 1)]),
        131 => ("免疫中毒，携带乾坤圈、混天绫和风火轮",
            [Prop(405, "poisoned", 1), Prop(246, 8279, 1), Prop(246, 8280, 1), Prop(246, 8281, 1)]),
        144 => ("对野兽增伤、减伤，出战携带驯兽口哨", [Prop(41, 2, 500), Prop(151, 2, 300), Prop(245, 7740, 1)]),
        152 => ("闪避+15%，携带、强化并补给手里剑",
            [Prop(200, "dodge", 15), Prop(496, "frog", 5), Prop(246, 7782, 5), Prop(473, 7782, 500)]),
        157 => ("对恶魔及亡灵增伤，出战携带吸血鬼基因", [Prop(41, 1, 500), Prop(41, 32, 500), Prop(245, 7787, 1)]),
        172 => ("对机械增伤、减伤，出战携带3个超频模块", [Prop(41, 64, 500), Prop(151, 64, 300), Prop(245, 5668, 3)]),
        201 => ("每层探索点和积累加成，出战携带打折卡",
            [Prop(203, "search_point", 20), Prop(954, 1, 5), Prop(245, 8487, 1)]),
        213 => ("闪避及上限提升，攻击触发流血，出战携带神树之种",
            [Prop(200, "dodge", 10), Prop(223, 1, 10), Prop(42, 11064, 400), Prop(245, 15188, 1)]),
        217 => ("降低敌人攻击，出战携带并补给祝福术", [Prop(103, "amity", 180), .. Scrolls(4041, 5)]),
        224 => ("携带贵族套装并增加生命值", [Prop(628, 20, 300), Prop(246, 5201, 1), Prop(246, 5202, 1), Prop(246, 5203, 1)]),
        228 => ("气系增效，闪电术转为哈斯塔之触，出战携带并补给",
            [Prop(14, 4, 250), Prop(829, 4031, 4067), .. Scrolls(4067, 5, true)]),
        231 => ("火系增效，三阶卷轴转为流星雨，出战携带并补给",
            [Prop(14, 1, 500), Prop(491, "1+3", 1), Prop(802, 1, 1), .. Scrolls(4023, 3)]),
        233 => ("闪避和远程反弹，出战携带超能发饰", [Prop(200, "dodge", 10), Prop(960, 1, 300), Prop(245, 16540, 1)]),
        252 => ("火系增效及连发，出战携带并补给末日审判", [Prop(14, 1, 750), Prop(542, "21+23+25+26", 500), .. Scrolls(4025, 1)]),
        262 => ("显示石板下物件类型，闪避+15%，出战携带夜视仪", [Prop(200, "dodge", 15), Prop(1482, 1, 1), Prop(245, 16626, 1)]),
        270 => ("免疫诅咒，完美击败增加探索点和属性，出战携带金锭",
            [Prop(405, "curse", 1), Prop(505, "search_point", 360), Prop(1490, 11259, 1000), Prop(245, 15658, 1)]),
        273 => ("辅助魔法、能量加成，出战携带充电器", [Prop(14, "assist", 400), Prop(160, 1, 600), Prop(245, 15660, 1)]),
        275 => ("闪避及上限提升，闪避时反击，出战携带2只烤鸡",
            [Prop(200, "dodge", 5), Prop(223, 1, 5), Prop(1458, 11271, 1000), Prop(245, 15672, 2)]),
        276 => ("对宝箱怪物增伤，携带藏宝图", [Prop(41, "box", 1500), Prop(472, "15662~15664", 1)]),
        283 => ("减伤，超重力转为地灵束缚，出战携带并补给",
            [Prop(3, "skill", 100), Prop(829, 4004, 4008), .. Scrolls(4008, 3, true)]),
        284 => ("延长冰锥术、保留护盾，出战携带5张随机水系卷轴",
            [Prop(204, 13, 3), Prop(963, "ice_shield", 500), Prop(963, "light_shield", 500), Prop(486, "spell_2", 5)]),
        300 => ("植物增伤及击杀探索点，出战携带3颗仙人掌种子", [Prop(41, 8, 500), Prop(1570, 8, 5), Prop(245, 15796, 3)]),
        306 => ("对首领增伤和斩杀，出战携带箭袋", [Prop(41, "boss", 300), Prop(41, "skill_boss", 300),
            Prop(41, "property_boss", 300), Prop(757, 250, 250), Prop(245, 16687, 1)]),
        375 => ("光系增效，神恩术转为圣光照耀，出战携带并补给",
            [Prop(14, 8, 500), Prop(829, 4043, 4070), .. Scrolls(4070, 2, true)]),
        _ when NativeSpecial(id) != 0 || Energy(id).Rule != 0 => ("", []),
        _ => id < 200 ? DlcEarlySpecials.Get(id) : DlcLateSpecials.Get(id)
    };

    private static (string Summary, string[] Props) Special(int id)
    {
        var (summary, props) = SpecialRules(id);
        if (NativeSpecial(id) > 0) return ("专属沿用端游五级技能链", props);
        bool active = Energy(id).Rule > 0;
        if (!active && (props.Length == 0 || string.IsNullOrWhiteSpace(summary)))
            throw new InvalidDataException($"DLC {id} 缺少专属规则。");
        if (props.Length + (active ? 2 : 0) > 8)
            throw new InvalidDataException($"DLC {id} 的专属规则超过端游的八个效果栏。");
        if (active) summary = "专属使用端游主动技和能量规则" + (summary.Length > 0 ? "，" + summary : "");
        else if (!summary.StartsWith("端游", StringComparison.Ordinal) && !Adapted(id, summary))
            summary = "专属 · " + summary;
        return (summary, props);
    }

    internal static string TalentDescription(DlcHero hero) =>
        Talent(hero).Summary is { Length: > 0 } text ? text : hero.TalentText;

    private static bool Adapted(int id, string summary) => id is 165 or 171 or >= 179 and <= 184 ||
        summary.StartsWith("端游替代效果", StringComparison.Ordinal);

    internal static string SpecialDescription(DlcHero hero)
    {
        string text = Special(hero.Id).Summary;
        return Adapted(hero.Id, text) ? text : hero.SpecialText;
    }

    internal static string Describe(DlcHero hero, bool talentOverride, bool specialOverride, bool passive)
    {
        string talent = !passive ? "挂树已关闭" : talentOverride ? "使用所选端游六级天赋" :
            OutsideGameplay(hero.Id) != null ? TalentDescription(hero) :
            "挂树 · " + TalentDescription(hero).TrimEnd('。');
        return talent + "。" + (specialOverride ? "使用所选端游五级专属" : Special(hero.Id).Summary) + "。";
    }

    internal static string Fields(DlcHero hero)
    {
        var (rule, gain) = Energy(hero.Id);
        var (specialSummary, special) = Special(hero.Id);
        bool adapted = Adapted(hero.Id, specialSummary);
        bool endless = hero.TalentText.Contains("限无尽模式", StringComparison.Ordinal);
        var (summary, talent) = Talent(hero);
        return $"talentProps={{{string.Join(',', talent)}}},specialProps={{{string.Join(',', special)}}}," +
            $"talentSummary=\"{summary}\",talentExtra={{{AdditionalTalent(hero.Id)}}}," +
            FormattableString.Invariant($"nativeSpecial={NativeSpecial(hero.Id)},energyRule={rule},gain={gain},") +
            $"specialSummary=\"{specialSummary}\",adaptedSpecial={(adapted ? "true" : "false")}," +
            $"endless={(endless ? "true" : "false")},";
    }

    // 等级链仅供 DLC 角色读取。避免将虚拟行加入原版可购买、可升级的天赋列表。
    internal static string Source(bool trained) => """
        local pillars = {[374]=true,[392]=true,[393]=true,[394]=true,[395]=true,
            [406]=true,[407]=true,[417]=true,[418]=true}
        local function enabled(h,actor)
            return actor and actor.pets and actor.pets[h.role] and h.passive ~= false and h.talentOverride == 0
        end
        local function prepareExtraTalents(state)
            local groups = {}
            for _,h in ipairs(heroes) do
                for _,term in ipairs(h.talentExtra) do
                    local rule = term[1]
                    local list = groups[rule] or {}
                    groups[rule] = list
                    term.hero = h
                    list[#list+1] = term
                end
            end
            state.groups = groups
            if not state.extra and next(groups) and PropM and PropM.combine and PropM.apply then
                local combine, apply = PropM.combine, PropM.apply
                function PropM.combine(actor,rule,key)
                    local terms = state.groups[rule]
                    if not terms or not ME or actor ~= ME.user then return combine(actor,rule,key) end
                    local amount = 0
                    for _,term in ipairs(terms) do
                        if tostring(term[2]) == tostring(key) and enabled(term.hero,actor) then
                            amount = amount+term[3]
                        end
                    end
                    if amount == 0 then return combine(actor,rule,key) end
                    return {200,key,amount,-1,workshopRule=rule}
                end
                function PropM.apply(prop,value,...)
                    if prop and prop.workshopRule then
                        local name = prop.workshopRule
                        if name == "clone_energy" then
                            return FormulaM.invoke("CALC_BIG_DIVISION",value,1000-prop[3],1000)
                        elseif name == "outland_cost" then
                            return value-FormulaM.invoke("CALC_BIG_DIVISION",value,prop[3],1000)
                        end
                    end
                    return apply(prop,value,...)
                end
                state.extra = true
            end
            if groups.fleet and not state.fleet and FleetM and FleetM.query_fleet_data then
                local query, power = FleetM.query_fleet_data, FleetM.query_fleet_fight_ability
                local function boost(camp,fleet)
                    if not fleet then return end
                    local attack = 0
                    for _,term in ipairs(state.groups.fleet) do
                        if (not term[4] or term[4] == camp) and enabled(term.hero,ME.user) then
                            local key, delta = term[2],term[3]
                            if key == "clones" then
                                local count = 0
                                for id,n in pairs(fleet.clones or {}) do
                                    if SkyCloneM.calcCloneType(id) == term[5] then count = count+n end
                                end
                                key,delta = "fight_ability", math.floor(count/term[6])*delta
                            elseif key == "robots" or key == "artifacts" then
                                local count = 0
                                for _,id in pairs(fleet[key] or {}) do
                                    if type(id) == "number" and id > 0 then count = count+1 end
                                end
                                if key == "robots" then count = math.floor(count/8) end
                                key,delta = "fight_ability", count*delta
                            end
                            if key == "fight_ability" then attack = attack + delta end
                            fleet[key] = (fleet[key] or 0)+delta
                        end
                    end
                    return attack
                end
                function FleetM.query_fleet_data(camp)
                    local copy = query(camp)
                    boost(camp,copy)
                    return copy
                end
                function FleetM.query_fleet_fight_ability(camp)
                    local result = power(camp)
                    if result <= 0 then return result end
                    return result+(boost(camp,query(camp)) or 0)
                end
                state.fleet = true
            end
        end
        local function prepareSkills()
            local s = SkillM
            if not s or not s.getSkillTable or not s.apply_passive_skills then return false end
            local native = s.getSkillTable()
            if not native or not next(native) then return false end
            local state = s.workshopDlc
            if state and state.source == native then return true end
            if not state then
                state = {}
                s.workshopDlc = state
                local query, getRow = s.query, s.getRow
                function s.query(id,key)
                    local row = state.rows[id]
                    if not row then return query(id,key) end
                    if not key or key == "" then return row end
                    return row[key]
                end
                function s.getRow(id) return state.rows[id] or getRow(id) end
                local base, find = s.findBaseSkill, s.findSkill
                function s.findBaseSkill(id)
                    local row = state.rows[id]
                    return row and row.first or base(id)
                end
                function s.findSkill(id,level)
                    local row = state.rows[id]
                    if not row then return find(id,level) end
                    return math.min(row.last,row.first+math.max(level-1,0))
                end
                for _,key in ipairs({"getSkillDesc","getSkillDesc1","getDescByType"}) do
                    local read = s[key]
                    s[key] = function(id,...)
                        local row = state.rows[id]
                        if row then return row.desc end
                        return read(id,...)
                    end
                end
        """ + " " + (trained ? TalentSelector + " " : "") + """
                local apply = s.apply_passive_skills
                function s.apply_passive_skills(actor,ids,...)
                    if not ME or not actor or actor ~= ME.user or not actor.pets then
                        return apply(actor,ids,...)
                    end
        """ + " " + (trained ? "local copy = state.withTalents(actor,ids)" : LegacySelection) + " " + """
                    return apply(actor,copy,...)
                end
            end
            state.rows, state.active = {}, {}
            prepareExtraTalents(state)
            local active = SlimeSkillM
            if active and active.query and not active.workshopDlc then
                local query = active.query
                function active.query(id,key)
                    if key == "pet_id" and state.active[id] then return state.active[id] end
                    return query(id,key)
                end
                active.workshopDlc = true
            end
            local function chain(h,talent,props)
                local first = 700001+h.id*20+(talent and 0 or 10)
                local last = first+(talent and 5 or 4)
                local icon = string.match(h.skillIcon,"([^/]+)%.png$")
                local desc = talent and h.talentText or h.specialText
                local scope = talent and h.talentSummary or h.specialSummary
                if scope ~= "" and (talent or h.adaptedSpecial) then
                    desc = scope
                    if not talent then h.specialText = desc end
                end
                if talent and h.passive == false then desc = "【挂树已关闭】"..desc end
                for id=first,last do
                    local row = {first=first,last=last,skill_id=id,name=talent and h.talent or h.special,
                        type=talent and 8 or 5,level=id-first+1,rank=1,next=id<last and id+1 or -1,
                        icon=icon,cost_type=talent and "" or "slime",style="",effect_style="",target=1,
                        desc=desc,desc_when_learn="",dbase={},
                        enter_ins_desc="",next_floor_desc="",special_spell_desc="",append_desc="",
                        upgrade_cost={},learn={}}
                    if id < last then
                        row.desc = (talent and "【按六级结算】" or "【按五级结算】")..desc
                    end
                    for slot=1,8 do
                        local prop = id == last and props[slot]
                        row["apply"..slot] = prop and string.gsub(prop,"@",tostring(h.camp)) or ""
                    end
                    state.rows[id] = row
                end
                return first,last
            end
            local function specialProps(h)
                if h.energyRule == 0 then
                    for _,item in ipairs(h.specialProps) do
                        local id = string.match(item,"^prop%(598,(%d+),")
                        if id then state.active[tonumber(id)] = h.role end
                    end
                    return h.specialProps
                end
                if active and active.query then
                    for id=1,501 do
                        local row = active.query(id)
                        if row and row.pet_id == h.id and (h.id ~= 248 or id == 92) and
                            native[row.cast_skill_id] and type(row.energy) == "table" then
                            local key = next(row.energy)
                            if type(key) == "string" and not next(row.energy,key) then
                                state.active[id] = h.role
                                local props = {"prop(598,"..id..",5,-1)",
                                    "prop("..h.energyRule..","..key..","..h.gain..",-1)"}
                                for _,extra in ipairs(h.specialProps) do props[#props+1] = extra end
                                return props
                            end
                        end
                    end
                end
                return nil
            end
            for _,h in ipairs(heroes) do
                h.canApply = h.talentOverride > 0 or #h.talentProps > 0
                h.pillarTalent = h.talentOverride == 0 and
                    (h.id == 406 or h.id == 407 or h.id == 417 or h.id == 418)
                if h.talentOverride > 0 then
                    h.talentId,h.talentMax = h.talentOverride,s.findMaxSkill(h.talentOverride)
                else
                    h.talentId,h.talentMax = chain(h,true,h.talentProps)
                end
                local special = h.specialOverride > 0 and h.specialOverride or h.nativeSpecial
                if special > 0 then
                    h.specialId,h.specialMax = special,s.findMaxSkill(special)
                    if special == 22321 then state.active[451] = h.role end
                else
                    local props = specialProps(h)
                    if not props or #props == 0 then return false end
                    h.specialId,h.specialMax = chain(h,false,props)
                end
            end
            state.source = native
            return true
        end
        """;

    // 详情按正在浏览的队员预览，结算按实际主战筛选。两条路径都只操作技能列表副本。
    // 保留旧版内联片段的空白，便于旧名单按原字节验证、备份和恢复。
    private const string CopySkills = """
                    local copy, present = {}, {}
                    for i,id in ipairs(ids) do
                        copy[i] = id
                        present[s.findBaseSkill(id)] = i
                    end
        """;
    private const string AddTalents = """
                    local pillar = type(lead) == "number" and pillars[lead-60000]
                    local dungeon = actor.dbase and actor.dbase:query("current_dungeon")
                    local endless = type(dungeon) == "number" and dungeon > 0 and DungeonAreaM.isEndlessArea(dungeon)
                    for _,h in ipairs(heroes) do
                        if actor.pets[h.role] and h.passive ~= false and h.canApply and
                            (h.talentOverride > 0 or not h.endless or endless) and
                            (not h.pillarTalent or pillar) then
                            local index = present[h.talentId] or #copy+1
                            copy[index], present[h.talentId] = h.talentMax, index
                        end
                    end
        """;
    private const string LegacySelection = CopySkills + " " + """
                    local lead = actor.dbase and actor.dbase:query("active_pet",0)
        """ + " " + AddTalents;
    private const string TalentSelector = "function state.withTalents(actor,ids,lead) " + CopySkills +
        " lead = lead or (actor.dbase and actor.dbase:query('active_pet',0)) " + AddTalents + " return copy end";
}
