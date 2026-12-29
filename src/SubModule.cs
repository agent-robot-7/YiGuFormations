using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyTitle("YiGuFormations")]
[assembly: AssemblyVersion("3.1.0.0")]

namespace YiGuFormations
{
    public sealed class SubModule : MBSubModuleBase
    {
#if !SIMULATION
        protected override void OnGameStart(Game game,IGameStarter starter)
        {
            base.OnGameStart(game,starter);
            if(!GameNetwork.IsMultiplayerOrReplay)NativeOrders.Install();
        }
        protected override void OnApplicationTick(float dt)
        {
            OrdersWindow.Pump();
            var mission=Mission.Current;
            if(mission!=null)
            {
                var menu=mission.GetMissionBehavior<FormationMenu>();
                if(menu!=null)menu.PumpDeployment();
            }
        }
#endif
        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            if (mission != null && !GameNetwork.IsMultiplayerOrReplay &&
                mission.GetMissionBehavior<FormationMenu>() == null)
            {
#if !SIMULATION
                NativeOrders.Install();
#endif
                mission.AddMissionBehavior(new FormationMenu());
            }
        }
    }

    internal sealed partial class FormationMenu : MissionLogic
    {
        private BattleOrders battle;
        private Action pending;
        private bool closed;
        private float hintDelay = 3f;
        private static bool hintShown;

        private static void Notify(string message, Color color)
        {
            InformationManager.DisplayMessage(new InformationMessage("【精细编组】" + message, color));
        }

        private bool CanCommand()
        {
            Agent main = Mission.MainAgent;
            Team team = Mission.PlayerTeam;
            return Mission.Mode == MissionMode.Battle && !Mission.IsTeleportingAgents &&
                   (Mission.IsFieldBattle || Mission.IsSiegeBattle || Mission.IsSallyOutBattle) &&
                   !Mission.IsNavalBattle && !Mission.IsNavalRaidBattle &&
                   main != null && main.IsActive() && main.IsPlayerControlled &&
                   team != null && main.Team == team && team.IsPlayerGeneral &&
                   team.PlayerOrderController != null && team.PlayerOrderController.Owner == main;
        }

        public override void OnMissionTick(float dt)
        {
            if (closed) return;
#if !SIMULATION
            if(board!=null)return;
#endif
            try
            {
                bool ctrl = Input.IsKeyDown(InputKey.LeftControl) || Input.IsKeyDown(InputKey.RightControl);
                bool commandKey = ctrl && Input.IsKeyPressed(InputKey.N);
                bool hotkey = commandKey || (ctrl && Input.IsKeyPressed(InputKey.M));
                if (battle != null && battle.HasSquads) MaintainSquads(dt);
#if !SIMULATION
                if(SpecialTick(ctrl,hotkey,dt))return;
#endif
                if (pending == null && !hotkey && hintShown) return;
                if (Mission == null || Mission != Mission.Current || Mission.IsMissionEnding ||
                    Mission.MissionIsEnding || GameNetwork.IsMultiplayerOrReplay)
                {
                    pending = null;
                    return;
                }
                if (pending == null && !hotkey)
                {
                    if (hintDelay > 0f) { hintDelay -= dt; return; }
                    hintDelay = 2f;
                    if (CanCommand() && !InformationManager.IsAnyInquiryActive())
                    {
                        hintShown = true;
                        Notify("Ctrl + M 分队，Ctrl + P 选将与预设，PageDown 切换扩展队。", Colors.Cyan);
                    }
                    return;
                }
                if (InformationManager.IsAnyInquiryActive()) return;
#if !SIMULATION
                var focus=TaleWorlds.ScreenSystem.ScreenManager.FocusedLayer;
                if(pending==null && focus!=null && focus.IsFocusedOnInput())return;
#endif
                // Native inquiry callbacks may run before their screen closes.
                // Open the next dialog or issue orders on a subsequent mission tick.
                Action next = pending;
                pending = null;
                if (!CanCommand())
                {
                    Notify("请在部署结束后、由你指挥全军的陆战中使用。", Colors.Yellow);
                    return;
                }
                if (next != null)
                {
                    if (battle != null && battle.IsCurrent(Mission.PlayerTeam, Mission.MainAgent)) next();
                    else Notify("指挥权已变化，已取消编组。", Colors.Yellow);
                    return;
                }
                if (battle == null || !battle.IsCurrent(Mission.PlayerTeam, Mission.MainAgent))
                {
                    if (battle != null && battle.HasSquads) battle.HandOver();
                    battle = new BattleOrders(Mission.PlayerTeam, Mission.MainAgent);
                    page = 1;
                }
                hintShown = true;
                battle.CollectEmpty();
#if !SIMULATION
                if(OpenBoard(commandKey))return;
#endif
                if (commandKey) OpenSquads(false);
                else StartMenu();
            }
            catch (Exception ex)
            {
                pending = null;
                Debug.Print("[YiGuFormations] " + ex);
                Notify("操作已中止，请检查队伍状态。错误类型 " + ex.GetType().Name, Colors.Yellow);
            }
        }

        public override void OnRemoveBehavior()
        {
#if !SIMULATION
            EndLineup();
#endif
            DisposeBoard();
            closed = true;
            pending = null;
            battle = null;
            base.OnRemoveBehavior();
        }

        public override void OnClearScene()
        {
#if !SIMULATION
            EndLineup();
#endif
            DisposeBoard();
            pending = null;
            if (battle != null) battle.ClearScene();
            battle = null;
            page = 1;
            maintenanceDelay = 0f;
            base.OnClearScene();
        }

        private void Pick(string title, string description, List<InquiryElement> rows,
                          bool search, string button, Action<object> selected)
        {
            MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                title, description, rows, true, 1, 1, button, "取消",
                answers =>
                {
                    if (closed || answers == null || answers.Count != 1) return;
                    object id = answers[0].Identifier;
                    pending = () => selected(id);
                }, ignored => { pending = null; }, "", search), true);
        }

        private void StartMenu()
        {
            if (!battle.LayoutOK() && battle.EmptySlots().Count == 0)
            {
                Notify("原版队已满，其他模组改动了编队列表，无法新增扩展队。", Colors.Yellow);
                return;
            }
            var roster = battle.ReadRoster();
            if (battle.HasSquads && battle.InScope(roster, null).Count == 0)
            {
                var rows = new List<InquiryElement> { CommandRow() };
                if (roster.Count > 0)
                    rows.Add(new InquiryElement("source", "从指定队伍选兵…", null));
                Pick("精细编组", "已分队伍可继续拆分，也可以直接下令。", rows, false, "下一步",
                    id => { if ((string)id == "orders") OpenSquads(false); else PickSource(roster); });
                return;
            }
            if (roster.Count == 0)
            {
                Notify("没有可调普通士兵。请先收回委托指挥，或等士兵离开器械。", Colors.Yellow);
                return;
            }
            if (battle.InScope(roster, null).Count == 0) PickSource(roster);
            else PickType(roster, null);
        }

        private void PickSource(List<Soldier> roster)
        {
            var rows = new List<InquiryElement>();
            foreach (var group in roster.GroupBy(s => s.Source).OrderBy(g => g.First().GroupNumber))
            {
                var f = group.Key;
                string label = "第 " + group.First().GroupNumber + " 队  ·  " + group.Count() + " 人";
                if (battle.IsSeparate(f)) label += "  ·  已分队";
                string hint = String.Join("、", group.GroupBy(s => s.Name)
                               .Select(g => g.Key + " × " + g.Count()).Take(10));
                rows.Add(new InquiryElement(f, label, null, true, hint));
            }
            Pick("选择来源队", "只从指定队中挑人，也可以再次拆分已分出的队伍。", rows,
                 true, "选兵", id => PickType(roster, (Formation)id));
        }

        private void PickType(List<Soldier> roster, Formation from)
        {
            var pool = battle.InScope(roster, from);
            var rows = new List<InquiryElement>();
            if (from == null && battle.HasSquads) rows.Add(CommandRow());
            bool canChooseSource = from == null && roster.Any(s => s.Source != roster[0].Source);
            if (canChooseSource)
                rows.Add(new InquiryElement("source", "从指定队伍选兵…", null, true, "可选之前分出的队伍"));
            foreach (Filter filter in Filter.Build(pool))
            {
                string text = (filter.TroopId == null ? "【分类】" : "") +
                              filter.Label + "  ·  " + filter.Available + " 人";
                rows.Add(new InquiryElement(filter, text, null, true, filter.Hint));
            }
            string description = from == null ? "默认跳过已分出的队伍。可搜索兵种全名或选择分类。"
                                              : "只从第 " + pool[0].GroupNumber + " 队选兵。可搜索兵种名。";
            Pick("精细编组 · 选兵", description, rows, true, "下一步", id =>
            {
                var filter = id as Filter;
                if (id as string == "orders") OpenSquads(false);
                else if (filter == null) PickSource(roster);
                else EnterCount(from, filter);
            });
        }

        private void EnterCount(Formation from, Filter filter)
        {
            string range = "1 至 " + filter.Available;
            InformationManager.ShowTextInquiry(new TextInquiryData(
                "精细编组 · 人数", filter.Label + "  ·  请输入 " + range + "，或输入 * 选全部。",
                true, true, "选择空队", "取消", input =>
                {
                    int n;
                    if (closed) return;
                    if (Filter.ParseCount(input, filter.Available, out n))
                        pending = () => PickSlot(from, filter, n);
                    else pending = () => EnterCount(from, filter);
                }, () => { pending = null; }, false, input =>
                {
                    int n;
                    bool valid = Filter.ParseCount(input, filter.Available, out n);
                    return Tuple.Create(valid, valid ? "" : "请输入 " + range + " 的整数，或 *");
                }), true);
        }

        private void PickSlot(Formation from, Filter filter, int count)
        {
            var slots = battle.EmptySlots();
            if (slots.Count == 0 && !battle.LayoutOK())
            {
                Notify("已没有可用空队，取消编组。", Colors.Yellow);
                return;
            }
            var rows = slots.Select(f => new InquiryElement(f, "第 " + (f.Index + 1) +
                         " 队  ·  空位", null, true, "分队后按数字键 " + (f.Index + 1) + " 选中")).ToList();
            if (battle.LayoutOK())
            {
                int next = battle.NextNumber();
                rows.Add(new InquiryElement(next, "第 " + next + " 队  ·  新建扩展队", null, true,
                    "单独列阵，PageDown 切页指挥"));
                rows.Add(new InquiryElement("custom", "指定扩展队号…", null, true, "输入任意未用的队号，从 9 开始"));
            }
            Pick("精细编组 · 分入空队", filter.Label + " × " + count +
                 "   PageDown 切至扩展队，Home 回原版。", rows, false, "确认编组", id =>
            {
                if (id is string) { AskNumber(from, filter, count); return; }
                if (id is int) { CreateSquad(from, filter, count, (int)id); return; }
                Formation target = (Formation)id;
                string error = battle.Execute(from, filter, count, target);
                if (error != null) Notify(error, Colors.Yellow);
                else
                {
                    int key = target.Index + 1;
                    Notify(filter.Label + " × " + count + " 已编入第 " + key +
                           " 队。按 " + key + " 选中后下令。", Colors.Green);
                }
            });
        }
    }
}
