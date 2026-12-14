namespace Workshop.Infrastructure;

/// <summary>补齐早期 DLC 角色的五级专属。优先沿用端游规则，缺失的依赖在说明中标明改编方式。</summary>
internal static class DlcEarlySpecials
{
    private static string Prop(int rule, object key, int value, int duration = -1) =>
        FormattableString.Invariant($"\"prop({rule},{key},{value},{duration})\"");

    internal static (string Summary, string[] Props) Get(int id) => id switch
    {
        9 => ("每层研制机械装置，初始携带5件，装置威力提升",
            [Prop(476, 1, 5), Prop(472, "machinery", 5), Prop(473, "7212~7214", 1000)]),
        15 => ("攻击时50%概率将75%伤害溅射至全体敌人", [Prop(419, 750, 500)]),
        28 => ("携带并强化药剂师强化液", [Prop(453, 1, 5), Prop(245, 9031, 1), Prop(810, 1, 1)]),
        29 => ("初始携带3张塔罗牌，持续抽牌", [Prop(589, 1, 5), Prop(472, "tarot", 3)]),
        43 => ("制造并强化夜刃，携带5枚", [Prop(479, 1, 5), Prop(246, 7220, 5), Prop(473, 7220, 500)]),
        65 => ("中毒转为亢奋10轮，获得15点探索点",
            [Prop(722, "search_point", 15), Prop(23, 8130, 1000), Prop(497, 506, 1),
                Prop(811, "stimulate", 100, 10), Prop(235, 9052, 1)]),
        71 => ("吞食有生命的敌人，恢复15点生命和5点魔法，携带改造者基因",
            [Prop(723, "hp", 15), Prop(723, "mp", 5), Prop(245, 8150, 1)]),
        84 => ("每层24%概率遇见仙女，携带木头鼻子", [Prop(128, 1, 240), Prop(246, 8255, 1)]),
        86 => ("施法积蓄图腾之力，主动变身猛禽",
            [Prop(598, 30, 5), Prop(754, "totem_power2", 5), Prop(23, 4033, 5000)]),
        101 => ("将诅咒术转为法老王诅咒，携带强化卷轴",
            [Prop(829, 4051, 4057), Prop(245, 4057, 5), Prop(544, 4057, 1), Prop(932, 1, 300)]),
        102 => ("每轮蓄能切换光暗形态，携带光暗计时器",
            [Prop(707, "trans_point", 1), Prop(929, "trans_point", 5), Prop(245, 7474, 1), Prop(786, "trans_point", 99, 1)]),
        105 => ("每层30%概率遇到队员并模拟能力，携带战斗力探测器",
            [Prop(830, 1, 300), Prop(245, 8211, 1), Prop(831, "wakusei", 1)]),
        106 => ("每层积蓄30点能量，主动施放穿击炮，携带战斗力探测器",
            [Prop(598, 22, 5), Prop(245, 8211, 1), Prop(599, "wakusei_energy2", 30), Prop(926, "strike", 1)]),
        110 => ("携带零号基因，解锁终极形态", [Prop(496, 110, 5), Prop(246, 7473, 1)]),
        123 => ("每层布置定时炸弹，携带3枚超级定时炸弹", [Prop(496, "trap", 5), Prop(245, 7513, 3)]),
        124 => ("携带并强化可吸收装备的机械触手", [Prop(496, 124, 5), Prop(472, "tentacle", 1)]),
        126 => ("瓦解射线转为红宝石射线，击杀受影响敌人时60%概率掉落宝石",
            [Prop(133, "ruby_ray", 600), Prop(829, 4033, 4037), Prop(245, 4037, 3), Prop(544, 4037, 1)]),
        128 => ("携带预言之书，积累预言点施放大预言术", [Prop(598, 40, 5), Prop(246, 8272, 1)]),
        133 => ("翻开石板获得本层鼓舞加成，携带草戒指", [Prop(935, 1, 5), Prop(245, 8291, 1), Prop(888, 8291, 1)]),
        134 => ("提升舰队支援能力，携带荣耀勋章",
            [Prop(265, "fight_ability", 250000), Prop(265, "fire", 25), Prop(245, 8290, 1)]),
        139 => ("治疗术转为水雾术，携带海妖之螺", [Prop(603, 1, 5), Prop(829, 4011, 4018), Prop(246, 8307, 1)]),
        140 => ("携带5张唱碟，强化唱碟效果", [Prop(496, "dj", 5), Prop(472, "record", 5), Prop(473, "7669~7673", 500)]),
        143 => ("每层15%概率送出彩蛋", [Prop(133, "rabbit", 150), Prop(23, 4043, 3000), Prop(544, 4043, 1)]),
        147 => ("击败人类时10%概率收集器官，携带奇怪的信", [Prop(798, "ripper", 100), Prop(245, 7758, 1)]),
        151 => ("下层时30%概率获得食物，怪物不再看守石板",
            [Prop(1211, "hamster", 300), Prop(823, 1, 1), Prop(245, 7781, 3)]),
        154 => ("强化静电场，携带电气学头盔", [Prop(829, 4032, 4038), Prop(245, 8061, 1)]),
        155 => ("强化咒术师图腾，携带5个闪电图腾", [Prop(496, "totem", 5), Prop(246, 7785, 5), Prop(473, 7785, 300)]),
        // 端游缺少初始晶片 5577，直接启用该晶片的豹袭。其余五枚晶片仍由原版道具安装。
        165 => ("机甲强化（端游改编），初装豹袭，每次击杀获得5点能量，每5层补给1枚晶片，消耗30点施放晶片技",
            [Prop(597, "avalon_energy", 5), Prop(598, 50, 1), Prop(463, "5578+5579+5580+5581+5582", 1)]),
        166 => ("每翻开一块石板获得1点能量，消耗50点弹奏生命之旋律",
            [Prop(598, 48, 5), Prop(700, "deemo_energy", 1), Prop(23, 4041, 5000), Prop(544, 4041, 1), Prop(496, "deemo", 1)]),
        167 => ("每层获得15点能量，主动制作记忆标本复制上次施法",
            [Prop(598, 49, 5), Prop(599, "memory_energy", 15), Prop(23, 4034, 3000), Prop(544, 4034, 1)]),
        168 => ("每层24%概率遭遇被感染的高中生，携带其随身物品",
            [Prop(821, 3149, 240), Prop(486, "high_school_student", 1)]),
        // 缺少太子事件与胶囊。直接触发原有召唤，并将事件奖励改为定期获得。
        171 => ("能量冲击（端游改编），入场召唤小涅叽，每层获得20点能量，消耗40点连续攻击",
            [Prop(481, 124, 1), Prop(599, "custodian_energy", 20), Prop(598, 57, 5)]),
        179 or 180 => ("量产（端游改编），入场及每3层自动召唤同型机器人",
            [Prop(496, id == 179 ? "kairo_male" : "kairo_female", 5), Prop(481, id == 179 ? 136 : 137, 1),
                Prop(1298, id == 179 ? "3~136" : "3~137", 1)]),
        // 端游没有对应角色的宿主选择界面，分别采用宿主 1、3、4、8 的五级能力。
        181 => ("端游改编 · 固定寄生国王与冰霜女王之子，携带10件装备", [Prop(472, "equip", 10)]),
        182 => ("端游改编 · 固定寄生波塞冬与美杜莎之子，水系和暗系魔法效果提升30%", [Prop(14, 2, 300), Prop(14, 16, 300)]),
        183 => ("端游改编 · 固定寄生圣域斗士与雅典娜之子，防御+10", [Prop(200, "defense", 10)]),
        184 => ("端游改编 · 固定寄生特种兵与虫族女王之子，攻击+20，免疫中毒", [Prop(200, "attack", 20), Prop(405, "poisoned", 1)]),
        185 => ("强化暗影战士召唤的暗影之魂", [Prop(496, 185, 5), Prop(245, 8417, 1)]),
        186 => ("每2层召唤帝国勇士，征兵令额外召唤2名，强化勇士",
            [Prop(496, 186, 5), Prop(245, 5880, 1), Prop(1297, 5880, 2), Prop(140, 139, 500), Prop(1298, "2~139", 1)]),
        187 => ("炎龙刃转为强化的草薙剑", [Prop(496, "kusanagi", 5), Prop(245, 5879, 5), Prop(946, 100013, 100069)]),
        189 => ("每次击杀获得5点战斗经验，携带成长手册", [Prop(951, "evolution_point", 5), Prop(246, 15008, 1)]),
        190 => ("下层时36%概率诵经，携带紫金钵盂", [Prop(1243, "lection", 360), Prop(245, 8450, 1)]),
        191 => ("攻击时40%概率造成流血，受远程攻击时反击", [Prop(42, 454, 400), Prop(1335, 1, 1000), Prop(486, "food", 3)]),
        192 => ("石肤术转为罗汉金身，携带骷髅项链", [Prop(829, 4001, 4007), Prop(245, 8451, 1)]),
        194 => ("携带奇观建造手册，击杀时25%概率获得埃拉西亚印记",
            [Prop(1324, 15109, 250), Prop(246, 15110, 1), Prop(496, 194, 5)]),
        195 => ("攻击时20%概率触发战斗本能，驾驶机甲时各项能力提升20%",
            [Prop(784, "fight_instinct", 200, 10), Prop(1340, "attack", 200), Prop(1340, "magic", 200),
                Prop(1340, "max_hp", 200), Prop(1340, "max_mp", 200), Prop(245, 15108, 3)]),
        198 => ("每层25%概率出现游戏机，携带2份攻略", [Prop(953, 1, 250), Prop(472, "15145~15150", 2)]),
        _ => ("", [])
    };

    // 端游保留了晶片、战斗脚本、状态与图标，缺少对应的能量和主动技索引。
    // 原版 canCast 直接读取 getSkillTable() 的内部表。仅为使用默认专属的已导入角色
    // 补充空缺的施放 ID，重载时只回收自身添加的同一实例，保留第三方修改。
    internal const string Source = """
        local function prepareEarly(registerLate)
            local state = SkillM.workshopDlc
            local a, d = SlimeSkillM, DungeonServiceM
            if not state or not a or not a.query then return end
            local function role(id)
                local h = byRole[60000+id]
                if h and h.specialOverride == 0 then return h.role end
            end
            if state.earlyRows ~= state.rows then
                if state.earlyRows then
                    for cast in pairs(state.earlyCasts) do
                        if state.source[cast] == state.earlyRows[cast] then state.source[cast] = nil end
                    end
                end
                for id,skill in pairs({[102]=27,[105]=21}) do
                    if role(id) then state.active[skill] = role(id) end
                end
                state.earlyRows = state.rows
                state.earlySkills, state.earlyCasts, state.earlyEnergy = {}, {}, {}
                local function energy(id,key,name,number,cost)
                    local owner = role(id)
                    if not owner then return end
                    state.earlyEnergy[key] = {id=number,attrib=key,name=name,limit=99}
                    return function(skill,cast,title,desc,target,style,hit,rules,options,properties)
                        if a.query(skill) or state.source[cast] or state.rows[cast] then return end
                        local row = {skill_id=cast,first=cast,last=cast,level=1,next=-1,rank=(id==171 or id>=327) and 1 or 3,
                            type=3,icon=cast,name=title,desc=desc,cost_type="",style="",target=target,
                            effect_style=style,prepare_effect="",bullet_effect="",hit_effect=hit,
                            pre_hit_time="",scene_effect="",shake=0,freeze=0,dbase=properties or {},
                            desc_when_learn="",enter_ins_desc="",next_floor_desc="",special_spell_desc="",
                            append_desc="",upgrade_cost={},learn={}}
                        for i=1,8 do row["apply"..i] = rules[i] or "" end
                        state.source[cast] = row
                        state.rows[cast], state.earlyCasts[cast], state.active[skill] = row,skill,owner
                        state.earlySkills[skill] = {id=skill,name=title,cast_skill_id=cast,pet_id=owner,
                            energy={[key]=cost},dbase=options or {},dragon_magic="",need_delay=""}
                    end
                end
                if registerLate then registerLate(energy) end
                local chip = energy(165,"avalon_energy","机甲能量",71,30)
                if chip then
                    chip(50,326,"豹袭","攻击同一列的敌人",2,1,"",{"slime_vertical_damage(50,1000,200)"},nil,{effect_id=3052})
                    chip(51,327,"预知之力","延长目标的攻击倒计时",2,5,3055,{"add_cd(51,1,1)"})
                    chip(52,328,"漩涡刃","对目标及附近敌人造成范围伤害",2,1,3054,{"slime_area_damage2(52,800,200,2)"})
                    chip(53,329,"零之剑","召唤剑刃风暴，持续3轮",1,5,3012,{"blade_storm(53,zero_sword,200,50,3)"})
                    chip(54,330,"奈米庇佑","降低受到的伤害并反击，持续6轮",1,5,821,{"slime_status(54,96,0,6,200+100)"})
                    chip(55,331,"RX瓦解者","降低敌人的物理抗性，持续6轮",2,5,822,{"slime_status(55,147,0,6,-200)"})
                end
                local music = energy(166,"deemo_energy","旋律能量",69,50)
                if music then
                    music(48,321,"生命之旋律","恢复生命，减伤并提升生命上限，促进古树生长",1,5,3051,
                        {"slime_cure(48,60,1)","slime_status(48,91,0,15,100)","add_building_energy(ancient_tree,3~5)"})
                end
                local record = energy(167,"memory_energy","记忆能量",70,50)
                if record then
                    record(49,325,"记忆标本","复制上一次可记录的魔法或技能",1,5,3053,{"record_last_skill()"},
                        {check_formula="CALC_CAN_RECORD_LAST_SKILL",changeable_cost="CALC_CYTUS_MEMORY_COST"})
                end
                local impact = energy(171,"custodian_energy","护法能量",73,40)
                if impact then
                    impact(57,353,"能量冲击","对场上敌人连续发动攻击",2,1,162,{"slime_star_damage2(57,800,0,0,1)"})
                end
            end
            if not next(state.earlySkills) and not next(state.earlyEnergy) then return end
            if not state.earlyActiveInstalled then
                for _,method in ipairs({"query","querySlimeSkill"}) do
                    local read = a[method]
                    a[method] = function(id,key)
                        local row = state.earlySkills[id]
                        if not row then return read(id,key) end
                        if key then return row[key] end
                        return row
                    end
                end
                for _,method in ipairs({"getIdBySkill","getSlimeActiveSkillId"}) do
                    local read = a[method]
                    a[method] = function(id) return state.earlyCasts[id] or read(id) end
                end
                state.earlyActiveInstalled = true
            end
            if not d or not d.addDungeonAttrib or state.earlyEnergyInstalled then return end
            local info,limit,query,add = d.getDungeonAttribInfo,d.getDungeonAttribLimit,d.queryDungeonAttrib,d.addDungeonAttrib
            function d.getDungeonAttribInfo(key,field)
                local row = state.earlyEnergy[key]
                if not row then return info(key,field) end
                if field then return row[field] end
                return row
            end
            function d.getDungeonAttribLimit(key)
                local row = state.earlyEnergy[key]
                return row and row.limit or limit(key)
            end
            function d.queryDungeonAttrib(key,user)
                if not state.earlyEnergy[key] then return query(key,user) end
                return (user or ME.dummy or ME.user).dbase:query("dungeon_attrib",{})[key] or 0
            end
            function d.addDungeonAttrib(key,n)
                local row = state.earlyEnergy[key]
                if not row then return add(key,n) end
                local db = ME.user.dbase
                local values = db:query("dungeon_attrib",{})
                local before = values[key] or 0
                values[key] = math.min(row.limit,math.max(0,before+n))
                db:set("dungeon_attrib",values)
                local change = {attrib=key,from=before,to=values[key]}
                if DungeonM.getState() == DUNGEON_LOADING then
                    db:setTemp("temp_dungeon_attrib",key,change)
                else
                    EventMgr.fire(event.DUNGEON_ATTRIB_CHANGE,change)
                end
                return true
            end
            state.earlyEnergyInstalled = true
        end
        """;
}
