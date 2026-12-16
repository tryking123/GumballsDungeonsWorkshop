using System.Globalization;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>共享原生角色表验证过的一级技能池，不把个人绑定编号混入共享配置。</summary>
internal sealed class DlcSkillOptions
{
    public Dictionary<string, int> Talents { get; } = [];
    public Dictionary<string, int> Specials { get; } = [];
    public Dictionary<string, string> Hints { get; set; } = [];

    internal DlcSkillOptions(string root) =>
        GameTables.Open(root, "pet", new LocalFiles(root, "pet").Read(), null, this);
}

/// <summary>世界树队员配置。手游编号标识来源，独立的角色编号用于端游队伍。</summary>
internal sealed record DlcRole(int Id, int Camp, int Job, int Hp, int Mp, int Attack, int Magic,
    int Accuracy, int Dodge, int Talent, int Special, bool Passive)
{
    private static readonly Dictionary<string, int> Camps = new()
    {
        ["奥鲁维之刃"] = 2, ["卡纳斯的启示"] = 1, ["游荡者之歌"] = 3, ["深渊的咆哮"] = 4
    };
    private static readonly Dictionary<string, int> Jobs = new()
    {
        ["战斗系"] = 1, ["冒险系"] = 4, ["魔法系"] = 16
    };
    private static readonly Dictionary<string, int> Switch = new() { ["开启"] = 1, ["关闭"] = 0 };

    // 主系按角色的称号顺序分组。不能根据生命或魔法推断，二者都已包含证书加成。
    // 端游没有寄生宿体选择，四个寄生体默认冒险系，可在本地调整。
    private static int DefaultJob(int id) => id switch
    {
        15 or 35 or 43 or 62 or 68 or 81 or 83 or 85 or 90 or 93 or 104 or 105 or 106 or 108 or
        110 or 119 or 127 or 133 or 134 or 139 or 146 or 149 or 152 or 157 or 165 or 171 or 179 or
        185 or 186 or 187 or 193 or 195 or 200 or 204 or 206 or 209 or 211 or 215 or 216 or 218 or
        225 or 231 or 234 or 243 or 257 or 263 or 265 or 266 or 270 or 275 or 276 or 277 or 282 or
        291 or 295 or 298 or 301 or 306 or 308 or 309 or 315 or 316 or 323 or 327 or 333 or 334 or
        335 or 339 or 353 or 354 or 363 or 368 or 377 or 379 or 393 or 395 or 396 or 399 or 406 or
        415 or 419 => 1,
        9 or 16 or 22 or 28 or 34 or 49 or 63 or 80 or 82 or 86 or 109 or 123 or 126 or 128 or
        137 or 143 or 155 or 166 or 167 or 169 or 172 or 180 or 190 or 199 or 202 or 203 or 207 or
        210 or 214 or 217 or 220 or 221 or 228 or 230 or 233 or 245 or 248 or 252 or 255 or 258 or
        260 or 267 or 271 or 274 or 278 or 281 or 283 or 286 or 289 or 290 or 292 or 293 or 297 or
        299 or 307 or 310 or 313 or 317 or 321 or 322 or 329 or 330 or 340 or 343 or 344 or 348 or
        355 or 360 or 369 or 373 or 374 or 375 or 397 or 400 or 402 or 403 or 404 or 405 or 407 or
        408 or 411 or 412 or 414 or 417 or 418 or 421 or 422 => 16,
        _ => 4
    };

    public static DlcRole Default(DlcHero h) =>
        new(h.Id, Camps[h.Camp], DefaultJob(h.Id),
            h.Hp, h.Mp, h.Attack, h.Magic, 100, 0, 0, 0, true);

    internal void Validate(Lazy<DlcSkillOptions> choices)
    {
        if (!Camps.ContainsValue(Camp) || !Jobs.ContainsValue(Job) ||
            Hp is < 1 or > 99999 || Mp is < 0 or > 99999 || Attack is < 0 or > 99999 ||
            Magic is < 0 or > 99999 || Accuracy is < 0 or > 100 || Dodge is < 0 or > 100 ||
            Talent != 0 && !choices.Value.Talents.ContainsValue(Talent) ||
            Special != 0 && !choices.Value.Specials.ContainsValue(Special))
            throw new InvalidDataException($"DLC 角色 {Id} 的属性、阵营或技能引用无效。");
    }

    internal string Scope(DlcHero hero) => DlcSkills.Describe(hero, Talent != 0, Special != 0, Passive);
    internal string Stats => $"生命 {Hp}、魔法 {Mp}、攻击 {Attack}、魔力 {Magic}";

    internal (EditEntry Entry, Func<DlcRole> Collect) Edit(DlcHero hero, DlcSkillOptions choices)
    {
        var camp = Choose("所属阵营", Camp, Camps);
        var job = Choose("主系", Job, Jobs);
        var passive = Choose("挂树天赋", Passive ? 1 : 0, Switch);
        var hp = Number("生命值", Hp, 1);
        var mp = Number("魔法值", Mp);
        var attack = Number("攻击", Attack);
        var magic = Number("魔力", Magic);
        var accuracy = Number("命中", Accuracy, max: 100);
        var dodge = Number("闪避", Dodge, max: 100);
        var talent = Choose("天赋", Talent, choices.Talents, hero.Talent, DlcSkills.TalentDescription(hero));
        var special = Choose("专属技能", Special, choices.Specials, hero.Special, DlcSkills.SpecialDescription(hero));
        var entry = new EditEntry($"{hero.Name}  ·  DLC {Id}",
            $"五星，数值已含满喂食、五阶装备和证书。出战天赋另算。挂树开启时无需出战，仍遵循效果条件。\n{Scope(hero)}",
            [camp, job, passive, talent, special, hp, mp, attack, magic, accuracy, dodge]);
        return (entry, () => new(Id, Camps[camp.Value], Jobs[job.Value], Read(hp), Read(mp), Read(attack),
            Read(magic), Read(accuracy), Read(dodge), choices.Talents.GetValueOrDefault(talent.Value),
            choices.Specials.GetValueOrDefault(special.Value), Switch[passive.Value] == 1));

        static EditField Number(string label, int value, int min = 0, int max = 99999) =>
            new(label, value.ToString(CultureInfo.InvariantCulture), min: min, max: max);
        static int Read(EditField field) => int.Parse(field.Value, CultureInfo.InvariantCulture);
        EditField Choose(string label, int value, Dictionary<string, int> pool, string? name = null, string? text = null)
        {
            var options = pool.Keys.ToList();
            if (name != null)
            {
                string original = "DLC 默认 · " + name;
                options.Insert(0, original);
                choices.Hints[original] = text!;
            }
            return new(label, value == 0 && name != null ? options[0] : pool.Single(p => p.Value == value).Key, options)
                { InlineChoice = name == null, OptionHints = name == null ? null : choices.Hints };
        }
    }
}
