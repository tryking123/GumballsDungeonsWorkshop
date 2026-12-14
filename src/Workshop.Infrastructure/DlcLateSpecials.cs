namespace Workshop.Infrastructure;

/// <summary>补充世界树差异包中编号自 200 起、未由共用规则处理的五级专属。</summary>
internal static class DlcLateSpecials
{
    private static string P(int rule, object key, int value, int end = -1) =>
        FormattableString.Invariant($"\"prop({rule},{key},{value},{end})\"");

    private static string Carry(int item, int count = 1) => P(245, item, count);
    private static string Enter(int item, int count = 1) => P(246, item, count);
    private static string Active(int skill, int level = 5) => P(598, skill, level);
    private static string Energy(string name, int amount) => P(599, name, amount);
    private static string PerFloor(string items, int chance) => P(1761, items, chance);

    private static (string, string[]) Native(string summary, params string[] props) =>
        ($"端游原生效果（{summary}）", props);

    private static (string, string[]) Alternative(string summary, params string[] props) =>
        ($"端游替代效果（{summary}）", props);

    // 只用端游已存在的道具、卷轴、召唤物及规则。缺失的主动技索引由 registerLate 补齐。
    // 603 是说明占位，不占用结算槽。
    // 245 为出战携带，246 为进入迷宫携带，二者的链接行为不同。
    internal static (string Summary, string[] Props) Get(int id) => id switch
    {
        200 => Native("每层神之启示，出战携带胜利旗帜", P(1243, "revelation", 1000), Carry(8486)),
        203 => Native("死亡波纹转亡者之拥，入场及逐层补充卷轴",
            P(829, 4052, 4060), P(23, 4060, 3000), P(544, 4060, 1)),
        204 => Native("消耗靴子施放猛虎射门，入场及每三层补给靴子",
            Active(71), P(472, "boot", 3), P(1288, "boot", 1)),
        205 => Native("初始抽取三张红黄牌，每层36%概率补充", P(1211, "penalty_card", 360), P(472, "penalty_card", 3)),
        207 => Native("攻击时25%概率触发极光，翻开并攻击周围地格",
            P(955, "stinger", 250), P(1210, "stinger", 11052)),
        208 => Native("催化剂强化生命恢复，入场三支，每五层补充",
            P(496, "experiment_1", 150), Enter(15178, 3), P(463, 15178, 1)),
        209 => Native("催化剂强化免反击及额外伤害，入场三支，每五层补充",
            P(133, "experiment_2_1", 150), P(133, "experiment_2_2", 1000), Enter(15178, 3), P(463, 15178, 1)),
        210 => Native("催化剂强化全场持续伤害，入场三支，每五层补充",
            P(133, "experiment_3", 1500), Enter(15178, 3), P(463, 15178, 1)),
        212 => Native("攻击时30%概率投掷蛋糕，出战携带两支蜡烛",
            P(955, "stinger2", 300), P(1210, "stinger2", 11060), Carry(5533, 2)),
        218 => Native("主动吞噬，每层消化24点，出战携带胃液",
            Active(76), P(1375, "satiation_point", 24), Carry(15192)),
        219 => Native("初始抽取三根箭矢，每层50%概率补充", P(1211, "arrow", 500), P(472, "arrow", 3)),
        221 => Native("入场三份血液样本，击杀活物15%概率补充，主动召唤混合体",
            P(1376, 15316, 150), Active(78), Enter(15316, 3)),
        225 => Native("攻击感染，人类死亡时60%概率转化为丧尸，出战携带铁桶",
            P(1404, "16~100081", 600), P(42, 11091, 1000), Carry(16535)),
        227 => Native("每层20%概率派送礼物，出战携带圣诞帽子", P(957, 91105, 200), Carry(8266)),
        229 => Native("慈善事件与勋章兑换，出战携带两枚勋章",
            P(133, "charity", 240), Carry(15359, 2), P(1403, "charity_point", 15359)),
        230 => Native("分解装备积累符文能量，出战携带三种符文",
            P(958, "rune_energy", 20), Carry(7312), Carry(15356), Carry(15357)),
        232 => Native("防御装置强化，入场及逐层补充机械核心",
            P(959, 1, 5), P(472, "15362~15365", 3), P(473, "15362~15365", 500)),
        239 => Native("寄生藤蔓成长，入场及每三层补充藤蔓",
            P(496, 239, 5), Enter(15416), P(1288, 15416, 1)),
        242 => Native("侦测钥匙及洞窟隐藏物件，出战携带烟斗",
            P(764, 1, 800), P(763, "detective", 1), Carry(16560)),
        243 => Native("攻击有10%概率双倍伤害，每轮攻击提升5%，上限150%，出战携带铠甲",
            P(412, 1000, 100), P(133, "valor", 1500), P(1331, "valor", 50), Carry(16561)),
        245 => Native("暗影新星与失控，诅咒术卷轴补给，与牧师链接奖励",
            Carry(4051, 5), P(544, 4051, 1), P(1375, "wild_value", 10), Active(91),
            P(929, "wild_value", 1), P(318, "3+60245", 15585)),
        249 => Native("每层25%概率制帽，出战携带高帽", P(1211, "mad_hat", 250), Carry(16589)),
        254 => Native("快递站与投递事件，出战携带旧手套", P(892, "100087+100088", 1), Carry(16603)),
        255 => Native("新敌人出现时50%概率染色三轮，出战携带颜料桶", P(457, "paint", 500, 3), Carry(16601)),
        256 => Native("每层积累10点咒符能量，主动召唤四种式神，出战携带集气符",
            Active(93, 1), Active(94, 1), Active(95, 1), Active(96, 1), Energy("yinyang_energy", 10), Carry(15526, 3)),
        263 => Native("巨龙称号消耗降低15%，每掌握一项攻击提升6%，出战携带龙晶碎片",
            P(48, 8, 150), Carry(15582), P(320, 8, 60)),
        264 => Native("枪械补给、出售及额外伤害",
            P(1495, 1, 1500), P(472, "gun", 2), P(473, "gun", 200), P(1494, 1, 1), P(496, 264, 5)),
        265 => Native("入场携带猎人套装，每层布置狩猎陷阱",
            P(496, "hunting_trap", 5), Enter(5191), Enter(5192), Enter(5193), P(1243, "hunter_trap", 15416)),
        266 => Native("入场携带绯红晶核，每有20个敌人死亡，绯狼成长", P(961, 230, 20), Enter(15616)),
        268 => Native("祥瑞事件，高阶装备及卷轴概率提升30%，出战携带绣球",
            P(133, "kylin", 240), P(34, 1, 300), P(33, 1, 300), Carry(15645)),
        271 => Native("施法回收自然能量，满能量强化魔法，入场携带叶笛",
            P(1506, "nature_energy", 1500), P(1507, "nature_energy", 25), Enter(15659, 3), P(1297, 15659, 2)),
        272 => Native("消耗生命主动施放四种纹身术，出战携带纹身针",
            Active(405), Active(406), Active(407), Active(408), Carry(16639)),
        274 => Native("痊愈术转丰收之雨，入场及逐层补充卷轴",
            P(829, 4014, 4019), P(23, 4019, 3000), P(544, 4019, 1)),
        278 => Native("攻击叠加电磁侵蚀触发磁爆，补充闪电链卷轴",
            P(42, 11280, 1000), P(23, 4034, 3000), P(544, 4034, 1)),
        279 => Native("每五轮自动施放影鸦，出战携带白鸦羽", P(753, 11281, 5), Carry(16643)),
        281 => Native("天堂之拳转光之审判，出战及逐层补充卷轴",
            P(829, 4044, 4049), Carry(4049, 3), P(544, 4049, 1)),
        285 => Native("每层积累20点能量，主动施放终极乐章，出战携带指挥棒",
            P(632, 1, 100), Energy("musician_energy", 20), Active(417, 100), Carry(16648)),
        289 => Native("内爆术转死亡宣判，入场及逐层补充卷轴",
            P(23, 4068, 1000), P(544, 4068, 1), P(829, 4055, 4068)),
        291 => Native("攻击时35%概率引发深海漩涡，出战携带利维坦之甲", P(1563, 600, 350, 11295), Carry(16662)),
        293 => Native("击杀活物8%概率获取基因，出战抽取三份基因",
            P(1376, "devide_gene", 80), P(486, "15769~15773", 3)),
        294 => Native("每层24%概率遇到恐龙，主动驯龙，出战携带恐龙",
            P(821, 3678, 240), Active(422), P(486, "15774~15776", 1)),
        297 => Native("攻击触发火球术，补充火球术卷轴，每层积累20点能量，主动施放四种舞蹈",
            P(42, 21, 100), Carry(4021, 5), P(544, 4021, 1), Energy("dancer_energy", 20),
            Active(427), Active(425), Active(424), Active(426)),
        298 => Native("攻击附加敌人攻击50%的伤害，出战携带提尔之手", Carry(15792), P(1576, 1500, 500)),
        301 => Native("消耗魔法值切换有目者与无目者，出战携带双面王冠", Carry(16669), Active(429), Active(430)),
        302 => Native("机关兽强化，入场及逐层补充零件",
            P(472, "15797~15801", 3), P(473, "15797~15801", 500), P(496, "mechanism_animal", 5)),
        303 => Native("每层积累10点能量，主动锻造最高六阶装备，入场携带淬火精华",
            Active(431, 6), Enter(7303, 5), Energy("forging_energy", 10)),
        308 => Native("主动切换念气爆发，内伤强化，出战携带吐纳法", P(636, 1, 50), Active(435), Carry(15886)),
        309 => Native("生命低于60%触发无所畏惧，出战携带无畏者勋章",
            Carry(15887), P(1636, 309, 5), P(1639, 826, 600)),
        310 => Native("召唤邪恶化身，死亡波纹治疗化身，出战携带圣言秘卷",
            Carry(16689), P(1583, 303, 1), P(1364, "evil_devours", 1000), P(1636, 310, 5), P(1638, 52, 303)),
        314 => Native("负面状态积累药理经验，入场及逐层补充药材",
            Enter(15934, 3), P(473, 15934, 500), P(967, 1, 5)),
        315 => Native("每层积累20点能量，致命伤时触发浴血奋战，出战携带狂怒之血",
            Carry(15960, 3), Energy("attacked_energy", 20), P(1682, "attacked_energy+50", 11345)),
        316 => Native("魔剑吞噬灵魂成长，主动试刀，出战携带御剑诀",
            Carry(15961, 2), P(1243, 30522, 1000), Active(442), P(970, 308, 20)),
        317 => Native("入场携带风林火山四阵，逐层补充阵法",
            P(496, "military_division", 5), Enter(15963), Enter(15964), Enter(15965), Enter(15966),
            P(968, "15963~15972", 500)),
        321 => Native("攻击积累能量，满100点自动施放炎凤斩，出战携带流星雨卷轴",
            Carry(4023, 3), P(1695, "YanFeng_energy+100", 11349), P(1696, "YanFeng_energy", 20)),
        322 => Native("六系高阶魔法触发对应额外效果，出战携带元素之瓶",
            Carry(17530), P(1716, 1, 11351), P(1716, 2, 11352), P(1716, 32, 11354),
            P(1716, 16, 11356), P(1716, 8, 11357), P(1716, 4, 11358)),
        323 => Native("受创积累能量，主动持盾反击，出战携带符文重铠",
            Carry(16703), P(1683, "royal_shield_guard_energy", 2), Active(444)),
        324 => Native("入场及逐层获得戏法道具，出战携带戏法棒",
            P(1211, "magician", 400), Carry(16704), P(1717, "magician", 400)),
        325 => Native("火球术转熔岩爆裂，出战及逐层补充卷轴",
            P(829, 4021, 4069), Carry(4069, 3), P(544, 4069, 1)),
        326 => Native("运动之火明亮度加成，入场及每五层补充火炬",
            Enter(17540), P(463, 17540, 1), P(973, 1, 5)),
        327 => Native("入场携带长虹剑谱，每层积累20点能量，主动施放火舞旋风",
            Enter(16953), Active(452), Energy("pet_327_energy", 20)),
        329 => Native("每施放10次同系魔法强化8%，上限80%，出战携带储魔挂坠",
            P(1759, "10_800", 80), Carry(16947)),
        339 => Native("入场携带棋谱大全，每层24%概率出现上古残局", Enter(17581), P(133, "pet_339", 240)),
        340 => Native("入场携带四种书法之作并逐层补充",
            Enter(17582), Enter(17583), Enter(17584), Enter(17585), P(473, "17582~17585", 500)),
        353 => Native("致命伤触发四轮不屈，未及时击杀标记者会死亡，出战携带不屈之铠",
            P(984, 4, 300), Carry(16964), P(1845, "882+11445", 1000)),
        354 => Native("消耗生命切换力量解放与坚定意志，出战携带许德拉之箭",
            Active(467), Active(468), Carry(16965)),
        355 => Native("连续五轮未受伤进入求索，出战携带智慧之尘", P(1841, 11442, 5), Carry(17626, 3)),
        359 => Native("入场携带善恶天秤与正义之剑", Enter(16975), Enter(16976)),
        360 => Native("每层30%概率出现考验，出战携带神石", P(133, "hanged_man", 300), Carry(16978)),
        362 => Native("击败敌人30%概率获得军备物资，出战携带飞将头盔",
            P(798, "17664+17665+17666+17667+17668+17669+17670", 300), Carry(16980)),
        363 => Native("入场抽取三种兵法，每三层补充兵法",
            P(472, "17671+17672+17673+17676+17677+17678", 3), P(1288, "sunwu_item", 1)),
        366 => Native("每层积累25点能量，主动调节攻击与魔力，出战携带金杯",
            Active(479), Active(480), Energy("pet_366_energy", 25), Carry(16983)),
        368 => Native("每层40%概率引发自然灾难，出战携带破旧的金冠", P(1315, 11477, 400), Carry(16985)),
        369 => Native("施法积累能量，主动施放四种魔术，出战携带圣灵头盔",
            Carry(16986), Active(482), Active(483), Active(484), Active(485), P(1880, "pet_369_energy", 5)),
        373 => Native("预言事件及干预后的追缉，出战携带预言水晶",
            P(133, "prophecy_forerunner", 200), Carry(16999), P(987, 1, 250)),
        374 => Native("每层积累20点能量并产生气象，主动气止和风啸，出战携带安卡",
            Carry(17721), Energy("pet_374_energy", 20), Active(494), Active(495), P(1243, "pet_374", 1000)),
        376 => Native("攻击附加魔力60%的伤害，入场携带魔拳宗的修验",
            P(1786, "magic", 600), P(1902, 1, 1), Enter(17722)),
        377 => Native("连续三轮未受伤时伪装，出战携带欧泊", P(1841, 11499, 3), Carry(40011)),
        378 => Native("对亡灵和恶魔增伤30%，击败后召唤炽天使，出战携带炽天使之翼",
            P(158, 1, 300), P(158, 32, 300), P(1237, "1~100164", 1000), P(1237, "32~100164", 1000), Carry(40016)),
        380 => Native("受伤、负面状态及敌人数量等困境触发希望，出战携带天狼星",
            Carry(17724), P(1907, "2|11512", 1000), P(1379, 11513, 1000), P(1908, "17730|1", 1000),
            P(1909, "11514|11515", 5), P(1818, "11517+300", 1), P(1942, 1, 2), P(1943, 11520, 5)),
        404 => Native("出战抽取五张基础魔法卷轴，逐层补充随机一阶卷轴",
            P(486, "4001+4011+4021+4031+4041+4051", 5), P(1760, 1, 1)),

        // 端游缺少这些角色的主动技、专属物品或完整事件。把实际替代效果直接写入预览和技能说明。
        206 => Alternative("每层积累10点能量，致命伤时触发巴德尔形态十轮，结束保留25%生命，未附带专属物品",
            P(133, "nano_state", 250), P(1364, "nano_state", 1000), Energy("nano_energy", 10),
            P(786, "nano_energy2", 99)),
        211 => Alternative("每层积累20点能量，主动变身赫尔形态五轮，未附带专属物品",
            Active(72), Energy("hella_energy", 20)),
        // 端游的 shadow_guard 固定查找链接编号 318，不能识别独立编号的影卫。
        318 => Alternative("入场携带影卫令牌，首次阵亡恢复50%生命", Enter(15962), P(84, 1, 500)),
        351 => Alternative("每层积累15点能量，主动冻结敌人并召唤骑士和禁卫军，出战及每三层补充棋子雕像",
            Energy("pet_351_energy", 15), Active(465), Carry(7443, 2), P(713, 7443, 1)),
        370 => Alternative("每层25%概率获得随机戏法道具", P(1211, "magician", 250)),
        388 => Alternative("每层积累20点法力，主动获得魔法卡牌或施放群体伤害法力技，入场获得随机雇佣契约",
            Energy("pet_388_energy", 20), Active(520), Active(521), P(472, "15625~15628", 1)),
        391 => Alternative("每层随机获得一份法师、骑士、僧侣或剑士雇佣契约",
            PerFloor("15625|15626|15627|15628", 1000)),
        392 => Alternative("受创时40%概率反击火球术，消耗魔法值主动施放浮尘、雷暴云、寒潮、暴雨和积雨云",
            P(1379, 21, 400), Active(518), Active(519), Active(502), Active(503), Active(504)),
        393 => Alternative("每第三次攻击施放强力地震术，击败有生命的敌人10%概率拘禁灵魂",
            P(1722, 86, 3), P(98, 1, 100)),
        394 => Alternative("首次阵亡恢复50%生命并获得十轮神圣武装，出战携带神圣重生卷轴",
            P(985, 11172, 500), Carry(4045)),
        395 => Alternative("消耗8点魔法值主动施放沙漠风暴，持续四轮", Active(505)),
        396 => Alternative("每击败有生命的敌人恢复5点魔法，每五个提升1点魔力",
            P(723, "mp", 5), P(933, "magic", 5)),
        397 => Alternative("每层随机提升基础属性，每七层补充神圣重生卷轴",
            P(1864, 1, 1000), P(793, 4045, 7)),
        398 => Alternative("每层积累20点能量，主动获得三种回复药草",
            Energy("pet_398_energy", 20), Active(506)),
        399 => Alternative("对野兽增伤10%，每层获得一份野兽基因或光之符印用于召唤",
            P(158, 2, 100), PerFloor("15769|17651", 1000)),
        400 => Alternative("免疫燃烧，每第四次攻击施放火球术，逐层获得流星雨卷轴",
            P(405, "burn", 1), P(1722, 21, 4), P(544, 4023, 1)),
        401 => Alternative("每层积累20点能量并随机获得一种星碎，主动获得强化星碎",
            Energy("pet_401_energy", 20), Active(507), PerFloor("17725|17727|17728|17729", 1000)),
        402 => Alternative("入场抽取五份星碎，每层50%概率额外获得一份",
            P(472, "17725+17727+17728+17729+17730", 5), PerFloor("17725|17727|17728|17729|17730", 500)),
        403 => Alternative("每次击杀获得1滴蛇毒，主动伤敌并获得治疗术卷轴，出战及每十层获得神圣重生卷轴",
            Active(509, 1), P(597, "pet_403_energy", 1), Carry(4045), P(793, 4045, 10)),
        405 => Alternative("以运动之火获得明亮度加成，入场携带火炬和绯红晶核，每五层补充火炬",
            Enter(17540), P(973, 1, 5), Enter(15616), P(463, 17540, 1)),
        406 => Alternative("每两轮自动施放天堂之拳", P(753, 44, 2)),
        407 => Alternative("每两层补充星碎，每层50%概率随机提升一项属性",
            P(712, 17730, 1), P(1864, 1, 500)),
        408 => Alternative("每层随机获得一种雇佣契约，召唤生物攻击提升5点",
            PerFloor("15625|15626|15627|15628", 1000), P(261, "attack", 5)),
        409 => Alternative("每层积累20点演技，主动施放神圣武装与石肤术十轮",
            Energy("acting_skill", 20), Active(511)),
        410 => Alternative("击杀20%概率随机获得风、林、火、山四种阵法中的一种",
            P(798, "15963+15964+15965+15966", 200)),
        411 => Alternative("火球、流星雨、闪电、闪电链、圣光弹、冰锥、内爆有33%概率额外施放一次",
            P(542, "21+23+31+34+42+13+55", 330)),
        412 => Alternative("自身受创积累1层源泉，消耗5层主动治疗自身并获得寒冰护盾",
            P(1683, "fountain", 1), Active(512)),
        413 => Alternative("每层35%概率获得可召唤战马的道具", P(1601, 17667, 350)),
        414 => Alternative("逐层补充治疗术卷轴，每层50%概率获得战马或粮草",
            P(544, 4011, 1), PerFloor("17667|17664", 500)),
        415 => Alternative("每层33%概率获得战马，召唤生物攻击提升5点",
            P(1601, 17667, 330), P(261, "attack", 5)),
        416 => Alternative("每层33%概率获得战马或可施展战斗效果的书法之作",
            PerFloor("17667|17582|17583|17584", 330)),
        417 => Alternative("出战及每十层获得神圣重生卷轴，复活后攻魔各提升10、生命及魔法上限各提升100",
            Carry(4045), P(793, 4045, 10), P(219, "attack", 10), P(219, "magic", 10),
            P(219, "max_hp", 100), P(219, "max_mp", 100)),
        418 => Alternative("击败人类、野兽或植物时召唤僵尸协战",
            P(1237, "16~100064", 1000), P(1237, "2~100064", 1000), P(1237, "8~100064", 1000)),
        419 => Alternative("每次击杀获得5点情绪能量，主动选择治疗、群伤、护盾或群体冻结",
            P(597, "pet_419_energy", 5), Active(513), Active(514), Active(515), Active(516)),
        420 => Alternative("攻击时40%概率向目标施放梦境", P(42, 11080, 400)),
        421 => Alternative("击杀50%概率获得纸牌或魔法卡牌，每层25%概率补充戏法道具",
            P(798, "17536+15441", 500), P(1211, "magician", 250)),
        422 => Alternative("每层收集10滴露水，主动群攻并冻结敌人，受到的伤害固定降低20%",
            Energy("pet_422_energy", 10), Active(517), P(3, "skill", 200)),
        _ => ("", [])
    };

    // 共用早期角色的主动技注册和能量读写。魔法值交回原生扣费，500 和 501 已被端游其他技能使用。
    // 端游的部分技能和状态通过 User:getSkillLevel(旧专属首级编号) 查询出战或链接者。
    // 仅补缺失的编号，保留原生查询对队伍、等级和其他角色的判断，自选专属不触发映射。
    internal const string Source = """
        local function registerLate(energy)
            local state = SkillM.workshopDlc
            local function cast(id,key,name,number,cost,skill,action,title,desc,target,style,rules,limit)
                local add = energy(id,key,name,number,cost)
                if not add then return end
                if key == "mp" then state.earlyEnergy[key] = nil
                elseif limit then state.earlyEnergy[key].limit = limit end
                add(skill,action,title,desc,target,style,"",rules)
                if state.earlyCasts[action] == skill and action >= 11571 then
                    state.rows[action].icon = string.match(byRole[60000+id].skillIcon,"([^/]+)%.png$")
                end
            end
            energy(206,"nano_energy","能量",105,0)
            energy(206,"nano_energy2","初始能量",106,0)
            cast(211,"hella_energy","能量",107,50,72,11058,"赫尔形态","变身五轮，提升生存能力并伤害所有敌人",1,4,
                {"hull_state(72,17,200,600,100,11059,5)"})
            cast(327,"pet_327_energy","能量",178,50,452,11391,"火舞旋风","令所有敌人无法行动，双方每轮损失生命，持续四轮",1,5,
                {"blade_storm(452,fire_dance_whirlwind,0,150,4)","slime_status(452,768,0,4,50)"})
            cast(351,"pet_351_energy","能量",191,50,465,11436,"天地棋盘","冻结敌人两轮并召唤骑士和禁卫军",1,5,
                {"global_weaken(frozen,407,1,1000,2,1)","call_summon(44)","call_summon(45)"})
            cast(388,"pet_388_energy","法力",208,40,520,11636,"时光牌盒","获得一张魔法卡牌",1,5,
                {"bonus(1,15441,1)"})
            cast(388,"pet_388_energy","法力",208,30,521,11637,"法力冲击","对所有敌人造成伤害",1,1,
                {"global_damage(1600)"})
            local weather = byRole[60392]
            if weather and weather.specialOverride == 0 then
                local function sky(skill,action,cost,title,desc,status,assist,amount)
                    local rule = "skill_level_status4("..weather.specialId..","..status..
                        ",-1,id+key+value+id2+key2+value2,603+1+0+825+*+"..assist..",0+0+"..amount.."+0+0+0)"
                    cast(392,"mp","魔法值",0,cost,skill,action,title,desc,1,5,{rule})
                end
                sky(518,11571,10,"浮尘","降低所有敌人命中","floating_dust",434,4)
                sky(519,11572,20,"雷暴云","提高所有敌人所受伤害","thunderstorm_cloud",435,5)
                sky(502,11573,20,"寒潮","降低所有敌人攻击","cold_wave",436,4)
                cast(392,"mp","魔法值",0,15,503,11574,"暴雨","每十轮延长所有敌人攻击倒计时",1,5,
                    {"common_status(rainstorm,1887,10,-1,key,11504)"})
                cast(392,"mp","魔法值",0,15,504,11575,"积雨云","所有敌人不再看守石板",1,5,
                    {"common_status(rain_accumulation,825,437,-1,key,*)"})
            end
            cast(395,"mp","魔法值",0,8,505,11578,"沙漠风暴","对所有敌人造成持续伤害，持续四轮",1,5,
                {"blade_storm(505,zero_sword,500,0,4)"})
            cast(398,"pet_398_energy","能量",211,50,506,11585,"万物复苏","获得三种回复药草",1,5,
                {"bonus(1,17550,1)","bonus(1,15922,1)","bonus(1,15892,1)"})
            cast(401,"pet_401_energy","能量",212,30,507,11589,"卦象置换","获得具有五轮防护效果的星碎",1,5,
                {"bonus(1,17730,1)"})
            cast(403,"pet_403_energy","蛇毒",214,20,509,11598,"再生蛇毒","造成魔力150%的伤害，获得一张治疗术卷轴",2,1,
                {"damage_by_attrib(magic,1500)","bonus(1,4011,1)"})
            cast(409,"acting_skill","演技点",218,50,511,11610,"演技爆发","获得神圣武装和石肤术，持续十轮",1,3,
                {"common_status(holy_arms,1,500,10,key+id2+key2+value2,attack+419+300+1000)","stone_skin(400,10)"})
            cast(412,"fountain","源泉",223,5,512,11611,"涌动","恢复生命并获得寒冰护盾",1,2,
                {"cure(2400)","acc_prop(ice_shield,1800)"})
            local function emotion(skill,action,title,desc,rule)
                cast(419,"pet_419_energy","情绪能量",221,25,skill,action,"欲望涌动·"..title,desc,1,3,{rule},100)
            end
            emotion(513,11632,"愉悦","恢复自身生命","cure(2400)")
            emotion(514,11633,"愤怒","对所有敌人造成伤害","global_damage(1600)")
            emotion(515,11634,"哀伤","获得寒冰护盾","acc_prop(ice_shield,1800)")
            emotion(516,11635,"恐惧","冻结敌人两轮","global_weaken(frozen,407,1,1000,2,1)")
            cast(422,"pet_422_energy","露水",222,50,517,11618,"储水爆发","对所有敌人造成伤害并冻结两轮",1,1,
                {"global_damage(2000)","global_weaken(frozen,407,1,1000,2,1)"},50)
        end
        local function prepareLate()
            local s = SkillM
            local state = s.workshopDlc
            if state and state.lateRows == state.rows then return end
            local native, aliases = s.getSkillTable(), {}
            for _,h in ipairs(heroes) do
                if h.id >= 1 and h.id <= 380 and h.specialOverride == 0 and h.nativeSpecial == 0 then
                    local old
                    if h.id <= 50 then old = 501+(h.id-1)*10
                    elseif h.id <= 150 then old = 9001+(h.id-51)*10
                    elseif h.id <= 200 then old = 3501+(h.id-151)*10
                    elseif h.id <= 300 then old = 14001+(h.id-201)*10
                    else old = 22001+(h.id-301)*10 end
                    if not native[old] then aliases[old] = h.specialId end
                end
            end
            if state then state.lateRows = state.rows end
            s.workshopDlcAliases = aliases
            if s.workshopDlcLate then return end
            local base = s.findBaseSkill
            function s.findBaseSkill(id)
                return s.workshopDlcAliases[id] or base(id)
            end
            s.workshopDlcLate = true
        end
        """;
}
