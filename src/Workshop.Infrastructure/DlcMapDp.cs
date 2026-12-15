using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>沿用端游的成就编号、进度、事件及奖励。只读取已核实的目标和数字，不加载手游规则脚本。</summary>
internal static class DlcMapDp
{
    private const string Native = "端游原条件";
    private const string Clear = "通关指定层";
    private const string Reach = "到达指定层";
    private const string Mechanic = "触发地图机制";
    private const string Boss = "击败首领";
    private const string Kill = "击败任意敌人";
    private const string Target = "击败指定怪物";

    private static readonly Regex Row = new(
        """\{\["id"\]=(\d+),\["sort_priority"\]=\d+,\["icon"\]=[^,]*,\["dp"\]=(\d+),\["dungeon_id"\]=(\d+),""" +
        """[^}]*?\["rule"\]="(\w+)",\["rule_arg"\]=(.*?),\["progress"\]=(\d+),""");
    private static readonly Regex Descriptions = new("""\["achievement_(\d+)_1"\]="([^"]+)""");
    private static readonly Regex Numbers = new("[0-9]+");
    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    internal static EditEntry[] Entries(string root, int id, string? mobileRoot, EditEntry[] enemies)
    {
        var map = DlcMapData.Catalog.Single(m => m.Id == id);
        var native = DlcMapData.Native(root, "csv/achievement",
            "7cb7490ffcf0ea024fb255a95ffb6626734974701163490d45e533f17c5c3964");
        DlcMapData.Native(root, "csv/achievement_bonus",
            "0736f0e9a5f2884a6ed4de07321910591193bdaee8e260f07d920f18f6acbe8d");
        var table = map.Native ? native : DlcMapData.Mobile(mobileRoot!, "csv/achievement.lua",
            "488f24c1fbbf6990b5d37d892c55d64e166ad217491bd3ab619d43f13e39dcfc");
        var words = map.Native ? DlcMapData.Native(root, "loc/csv_loc_zh",
            "581113ffe81cbe662e5c654a2647cb34ac5a1b5333d27dfcfa1a36ab07031a09") :
            DlcMapData.Mobile(mobileRoot!, "loc/csv_loc_zh.lua",
                "b295853e1be20d1551650ea991e936b50b0fc1dd438c0959fb69ed9f8a1a5dc1");
        var names = Descriptions.Matches(words).ToDictionary(m => Number(m.Groups[1].Value), m => m.Groups[2].Value.Trim());
        HashSet<int> available = map.Native ? [] : DlcMapEnemies.Bases(enemies).ToHashSet();
        var entries = new SortedDictionary<int, EditEntry>();
        var milestones = new HashSet<(string Mode, int Layer, int Count)>();
        int itemIndex = 0;
        foreach (Match row in Row.Matches(table))
        {
            var g = row.Groups;
            if (Number(g[3].Value) != id) continue;
            int key = Number(g[1].Value), points = Number(g[2].Value), count = Number(g[6].Value);
            string rule = g[4].Value, args = g[5].Value, name = names[key];
            int layer = Argument("layer") ?? 100;
            name = name.Replace("{0}", layer.ToString(CultureInfo.InvariantCulture))
                .Replace("{count}", Argument("count")?.ToString(CultureInfo.InvariantCulture));
            if (map.Native)
            {
                // 端游删去四项飞艇任务时调整了同图若干分值。补回改编项后恢复每图 80 DP。
                points = key switch
                {
                    1318 or 1319 or 1206 or 1604 or 1628 => 2,
                    1329 or 1330 or 1331 or 1332 or 1636 => 1,
                    1337 => 3,
                    _ => points
                };
                // 四图的隐藏角色都不在端游角色表中。独立 DLC 队员也不会触发原生招募事件。
                if (rule == "get_hidden_slime")
                    Add(key, name, points, id switch { 1003 => 3, 1011 => 1, _ => 2 }, Clear, 100);
                else
                    Add(key, name, points, count, Native, layer);
                continue;
            }

            // 原图专用掉落、建筑、剧情等无法触发时，按各图实际生效的机制及探索里程计数。
            string mode;
            int[] targets = [];
            switch (rule)
            {
                case "kill_monster":
                    targets = Numbers.Matches(args).Select(n => Number(n.Value)).Where(available.Contains)
                        .Select(n => n + 30000).Distinct().ToArray();
                    mode = targets.Length > 0 ? Target : Kill;
                    break;
                case "kill_boss": mode = Boss; break;
                case "to_layer" when !args.Contains("condition"): mode = Reach; break;
                case "to_layer": mode = Clear; layer = Argument("continuous") ?? layer; break;
                case "item_bonus": mode = Clear; layer = 10 * ++itemIndex; break;
                case "pass_instance": mode = Clear; count = (count + 4) / 5; break;
                case "get_hidden_slime" or "mop_up": mode = Clear; break;
                case "employer_kill_monster": mode = Kill; break;
                default: mode = Mechanic; break;
            }
            if (mode is Clear or Mechanic)
                while (!milestones.Add((mode, layer, count))) ++count;
            Add(key, name, points, count, mode, layer, targets);

            int? Argument(string field)
            {
                var match = Regex.Match(args, "\\[\"" + field + "\"\\]=(\\d+)");
                return match.Success ? Number(match.Groups[1].Value) : null;
            }
        }
        if (id == 1003)
        {
            Add(1320, "飞艇协同", 2, 1, Clear, 100);
            Add(1338, "飞艇对决", 3, 2, Clear, 100);
        }
        if (id == 1004) Add(1224, "飞艇增援", 2, 1, Clear, 100);
        if (id == 1008) Add(1632, "飞艇反卫星", 3, 1, Clear, 100);
        if (entries.Values.Sum(e => Number(e.Fields[3].Value)) != 80)
            throw new InvalidDataException($"「{map.Name}」的 DP 表不完整。");
        return entries.Values.ToArray();

        void Add(int key, string name, int points, int count, string mode, int layer, int[]? targets = null)
        {
            var modes = new List<string> { Clear, Reach, Boss, Kill };
            if (!map.Native) modes.Add(Mechanic);
            if (mode is Native or Target) modes.Insert(0, mode);
            string summary = $"DP {key}" + (targets?.Length > 0 ? $" · 怪物 {string.Join("、", targets)}" : "");
            var origin = mode switch
            {
                Native => "保留端游条件与已有进度。",
                Target or Boss or Reach => "沿用原图目标，按导入的怪物、首领或楼层计数。",
                _ => "原任务依赖当前地图不具备的内容，已改编。"
            };
            entries.Add(key, new($"{map.Name}  ·  DP {key}  ·  {name}",
                $"{origin}目标层只用于通关或到达指定层。通关须走出该层，每局最多计一次。" +
                "修改条件不清空旧进度。全图不足 80 DP 时无法领取末档奖励。",
                [
                    new("达成条件", mode, modes) { InlineChoice = true },
                    new("目标层", layer.ToString(CultureInfo.InvariantCulture), min: 2, max: 100),
                    new("累计次数", count.ToString(CultureInfo.InvariantCulture), min: 1, max: 255),
                    new("完成所得 DP", points.ToString(CultureInfo.InvariantCulture), min: 1, max: 5)
                ]) { Summary = summary });
        }
    }

    // Summary 保留可检索的 DP 与怪物编号。只允许写入固定选项、数字和已校验的目标名。
    internal static string Fields(int id, EditEntry[] entries)
    {
        var result = new StringBuilder("{");
        foreach (var entry in entries)
        {
            var f = entry.Fields;
            var numbers = Numbers.Matches(entry.Summary).Select(m => Number(m.Value)).ToArray();
            if (f.Count != 4 || numbers.Length == 0 || f.Any(field => !field.IsValid))
                throw new InvalidDataException($"地图 {id} 的 DP 条件或数值无效。");
            var mode = f[0].Value switch
            {
                Native => "native", Clear => "clear", Reach => "reach", Boss => "kill_boss",
                Target or Kill => "kill_monster", Mechanic => "mechanic",
                _ => throw new InvalidDataException("无法识别的 DP 条件。")
            };
            result.Append(CultureInfo.InvariantCulture, $"{{id={numbers[0]},mode=\"{mode}\",layer={Number(f[1].Value)},progress={Number(f[2].Value)},points={Number(f[3].Value)}");
            if (f[0].Value == Target)
            {
                string name = entry.Title.Split("  ·  ")[^1];
                if (numbers.Length < 2 || name.Any(c => c is '"' or '\\' || char.IsControl(c)))
                    throw new InvalidDataException("无法识别的 DP 目标怪物。");
                result.Append(",targets={").AppendJoin(',', numbers.Skip(1)).Append("},name=\"").Append(name).Append('"');
            }
            result.Append("},");
        }
        return result.Append('}').ToString();
    }

    // 专用计数借用原生到层规则的展示模块，层号 -1 保证普通换层不会重复记账。
    // NEXT_FLOOR 在端游已切换到下一层后发送。到达层数上限后退出则只收到 DUNGEON_PASS。
    internal const string Source = """
        local function countDp(m,kind,layer)
            if DungeonM.getDungeonId() ~= m.id then return end
            for _,d in ipairs(m.dp) do
                if d.mode==kind and (not layer or d.layer==layer) and not AchievementM.isCompleted(d.id) then
                    local key="workshopMapDp"..d.id
                    if not layer or not DungeonM.getDungeonMixedField(key) then
                        if layer then DungeonM.setDungeonMixedField(key,1) end
                        AchievementM.tryComplete(d.id,1)
                    end
                end
            end
        end
        local function countMechanic(m) countDp(m,"mechanic") end
        patch("achievement",function(rows)
            local index={}
            local effects={[1014]="消除一组魂芯",[1024]="击败敌人汲取自然之力",
                [1025]="点亮一颗星",[1026]="击败首领结算拍摄场次",[1027]="唤醒梦境回响"}
            for _,row in ipairs(rows) do index[row.id]=row end
            for _,m in ipairs(maps) do
                for i,d in ipairs(m.dp) do
                    local row=index[d.id]
                    if not row then
                        row={id=d.id,dungeon_id=m.id,sort_priority=i*5,icon=""}
                        rows[#rows+1]=row
                    end
                    row.dp,row.progress=d.points,d.progress
                    if d.mode~="native" then
                        row.only_main_area,row.can_release=1,0
                        if d.mode=="kill_monster" then
                            row.rule,row.rule_arg,row.desc=d.mode,{base_class_id=d.targets},d.name or "击败任意敌人"
                        elseif d.mode=="kill_boss" then
                            row.rule,row.rule_arg,row.desc=d.mode,{},"击败首领"
                        else
                            row.rule="to_layer"
                            row.rule_arg={layer=d.mode=="reach" and d.layer or -1}
                            if d.mode=="mechanic" then row.desc=effects[m.id] or "触发地图机制"
                            elseif d.mode=="clear" then row.desc="通关第"..d.layer.."层"
                            else row.desc="到达第"..d.layer.."层" end
                        end
                    end
                end
            end
            local token="WorkshopMapDp"
            EventMgr.removeAll(token)
            EventMgr.register(token,event.NEXT_FLOOR,function()
                for _,m in ipairs(maps) do countDp(m,"clear",DungeonM.currentLayer()-1) end
            end)
            EventMgr.register(token,event.DUNGEON_PASS,function()
                for _,m in ipairs(maps) do countDp(m,"clear",DungeonM.currentLayer()) end
            end)
        end)
        patch("achievement_bonus",function(rows)
            local template
            for _,row in ipairs(rows) do if row.dungeon_id==1023 then template=row end end
            for _,m in ipairs(maps) do
                if not m.native then
                    local bonus={}
                    for k,v in pairs(template.bonus) do bonus[k]=v end
                    rows[#rows+1]={dungeon_id=m.id,bonus=bonus}
                end
            end
        end)
        """;
}
