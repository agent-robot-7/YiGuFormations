using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace YiGuFormations
{
    internal sealed partial class FormationMenu
    {
        private int page = 1;
        private float maintenanceDelay;
        private enum PageAction { Previous, Next, All, ThisPage, Search, Back }

        private void MaintainSquads(float dt)
        {
            maintenanceDelay -= dt;
            if (maintenanceDelay > 0f) return;
            maintenanceDelay = 1f;
            if (Mission == null || Mission != Mission.Current || Mission.MissionIsEnding ||
                Mission.IsMissionEnding || Mission.IsTeleportingAgents || Mission.Mode != MissionMode.Battle ||
                GameNetwork.IsMultiplayerOrReplay) return;
            battle.CollectEmpty();
            if (battle.LostCommand(Mission.PlayerTeam, Mission.MainAgent))
            {
                pending = null;
                battle.HandOver();
            }
        }

        private static InquiryElement CommandRow()
        {
            return new InquiryElement("orders", "指挥扩展队  ·  Ctrl + N", null, true, "下令、跨页多选或并回原版队");
        }

        private bool ReadNumber(string value, out int n)
        {
            string clean = (value ?? "").Trim().Normalize(NormalizationForm.FormKC);
            return Int32.TryParse(clean, NumberStyles.None, CultureInfo.InvariantCulture, out n)
                   && battle.Available(n);
        }

        private void AskNumber(Formation from, Filter filter, int count)
        {
            InformationManager.ShowTextInquiry(new TextInquiryData(
                "指定扩展队号", filter.Label + " × " + count + "  ·  请输入 9 以上的空闲编号（含 9）。",
                true, true, "确认编组", "取消", input =>
                {
                    int n;
                    if (closed) return;
                    if (ReadNumber(input, out n)) pending = () => CreateSquad(from, filter, count, n);
                    else pending = () => Notify("编号无效或已被占用，已取消。", Colors.Yellow);
                }, () => { pending = null; }, false, input =>
                {
                    int n;
                    bool ok = ReadNumber(input, out n);
                    return Tuple.Create(ok, ok ? "" : "请输入尚未使用的整数队号，从 9 开始");
                }), true);
        }

        private void CreateSquad(Formation from, Filter filter, int count, int number)
        {
            string error = battle.SplitExtra(from, filter, count, number);
            if (error != null) { Notify(error, Colors.Yellow); return; }
            page = (number - 1) / 8;
            Notify(filter.Label + " × " + count + " 已编入第 " + number +
                   " 队。按 PageDown 切页，或用 Ctrl + N 下令。", Colors.Green);
        }

        private void OpenSquads(bool search)
        {
            var active = battle.ActiveSquads();
            if (active.Count == 0)
            {
                Notify("尚无扩展队。按 Ctrl + M 选兵，分入第 9 队或更高队号。", Colors.Yellow);
                return;
            }
            var pages = active.Select(s => s.Page).Distinct().ToList();
            if (!pages.Contains(page)) page = pages[0];
            int current = pages.IndexOf(page);
            var here = active.Where(s => s.Page == page).ToList();
            var visible = search ? active : here;
            var rows = new List<InquiryElement>();
            foreach (var s in visible)
            {
                bool ready = battle.CanOrder(s);
                rows.Add(new InquiryElement(s, s.Title, null, ready, ready ?
                    "显示当前人数与上次移动命令。可同时选择多支队伍。" : "当前无法指挥"));
            }
            if (pages.Count > 1 && !search)
            {
                rows.Add(new InquiryElement(PageAction.Next, "下一页  〉", null));
                rows.Add(new InquiryElement(PageAction.Previous, "上一页  〈", null));
                rows.Add(new InquiryElement(PageAction.Search, "跨页查找与多选…", null));
            }
            if (search) rows.Add(new InquiryElement(PageAction.Back, "回到分页列表", null));
            if (!search && here.Count > 1) rows.Add(new InquiryElement(PageAction.ThisPage, "本页全选", null));
            if (active.Count > 1) rows.Add(new InquiryElement(PageAction.All, "全部扩展队", null));
            // Only occupied pages are materialized, even for a manually entered large ID.
            string title = search ? "扩展队 · 跨页多选" :
                "扩展队 · 第 " + (page * 8L + 1) + " 至 " + Math.Min(Int32.MaxValue, page * 8L + 8) + " 队";
            string description = (search ? "" : (current + 1) + "/" + pages.Count + " 页  ·  ") +
                "共 " + active.Count + " 队，" + active.Sum(s => s.Form.CountOfUnits) +
                " 人。可多选，翻页项请单选。";
            MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                title, description, rows, true, 1, rows.Count, "下一步", "取消", answers =>
                {
                    if (closed || answers == null || answers.Count == 0) return;
                    var choices = answers.Select(a => a.Identifier).ToList();
                    pending = () =>
                    {
                        if (choices.All(id => id is Squad))
                        {
                            ChooseCommand(choices.Cast<Squad>().Distinct().ToList());
                            return;
                        }
                        if (choices.Count != 1)
                        {
                            Notify("翻页、全选与返回请单独选择。", Colors.Yellow);
                            OpenSquads(search);
                            return;
                        }
                        var nav = (PageAction)choices[0];
                        if (nav == PageAction.All || nav == PageAction.ThisPage)
                        {
                            ChooseCommand((nav == PageAction.All ? active : here).Where(battle.CanOrder).ToList());
                            return;
                        }
                        if (nav == PageAction.Next) page = pages[(current + 1) % pages.Count];
                        if (nav == PageAction.Previous) page = pages[(current + pages.Count - 1) % pages.Count];
                        OpenSquads(nav == PageAction.Search);
                    };
                }, ignored => { pending = null; }, "", true), true);
        }

        private static string Who(List<Squad> selection)
        {
            return selection.Count == 1 ? "第 " + selection[0].Number + " 队" : selection.Count + " 支扩展队";
        }

        private bool ValidSelection(List<Squad> selection)
        {
            if (selection.Count > 0 && selection.All(battle.CanOrder) && battle.LayoutOK()) return true;
            Notify("队伍已变化或失去指挥权，请重新选队。", Colors.Yellow);
            return false;
        }

        private void ChooseCommand(List<Squad> selection)
        {
            if (!ValidSelection(selection)) return;
            var rows = new List<InquiryElement>();
            Action<string, string> add = (name, help) => rows.Add(new InquiryElement(name, name, null, true, help));
            add("移至准星", "先将视野中心对准地面，再按 Ctrl + N。落点无效时保留原命令。");
            add("跟随我", "跟随当前主角移动");
            add("冲锋", "自由追击敌人");
            add("原地停止", "停止前进");
            add("移至我的位置", "到达我当前所在的位置后停下");
            add("向敌推进", "保持队形接近敌人");
            add("后退", "与敌人拉开距离");
            add("自由射击", "允许远程攻击");
            add("停止射击", "节约弹药");
            add("横队", "列成横队");
            add("盾墙", "集结盾牌防御");
            add("疏散", "拉开间距");
            add("方阵", "结成方阵");
            add("圆阵", "结成圆阵");
            add("面向敌人", "自动朝向敌人");
            add("并回原版队…", "将所选士兵并入第 1 至 8 队之一，重新使用数字键指挥");
            add("重新选队", "回到扩展队列表");
            Pick(Who(selection) + " · 下令", "已选 " + selection.Sum(s => s.Form.CountOfUnits) +
                 " 人。移动命令会替换之前的行军指令。", rows, false, "执行", id =>
            {
                string name = (string)id;
                if (name == "重新选队") { OpenSquads(false); return; }
                if (!ValidSelection(selection)) return;
                if (name == "并回原版队…") { PickReturn(selection); return; }
                Issue(selection, name);
            });
        }

        private void PickReturn(List<Squad> selection)
        {
            var targets = battle.ReturnTargets();
            if (targets.Count == 0)
            {
                Notify("当前没有可接收士兵的原版队。", Colors.Yellow);
                return;
            }
            var rows = targets.Select(f => new InquiryElement(f, "第 " + (f.Index + 1) + " 队  ·  " +
                       (f.CountOfUnits == 0 ? "空位" : "已有 " + f.CountOfUnits + " 人"), null)).ToList();
            Pick("选择原版队", "将" + Who(selection) + "的士兵全部调入。已有士兵的队伍保留原命令。",
                rows, false, "确认合并", id =>
            {
                var f = (Formation)id;
                int n = selection.Sum(s => s.Form.CountOfUnits);
                string error = battle.ReturnToNative(selection, f);
                if (error != null) Notify(error, Colors.Yellow);
                else Notify(n + " 人已并入第 " + (f.Index + 1) + " 队。", Colors.Green);
            });
        }

        private bool TryAim(out WorldPosition point)
        {
            point = WorldPosition.Invalid;
            var camera = Mission.GetCameraFrame();
            var start = camera.origin;
            var end = start - camera.rotation.u * 1200f;
            float distance;
            Vec3 hit;
            if (!Mission.Scene.RayCastForClosestEntityOrTerrain(start, end, out distance, out hit) ||
                distance < 1f || !hit.IsValid) return false;
            point = new WorldPosition(Mission.Scene, hit);
            return point.IsValid && Mission.IsOrderPositionAvailable(ref point, Mission.PlayerTeam);
        }

        private void Issue(List<Squad> selection, string name)
        {
            WorldPosition point = WorldPosition.Invalid;
            if (name == "移至准星" && !TryAim(out point))
            {
                Notify("准星落点不可通行。请对准可行走的地面再按 Ctrl + N。", Colors.Yellow);
                return;
            }
            if (name == "移至我的位置")
            {
                point = Mission.MainAgent.GetWorldPosition();
                if (!point.IsValid || !Mission.IsOrderPositionAvailable(ref point, Mission.PlayerTeam))
                {
                    Notify("当前脚下位置不可通行，请换个位置。", Colors.Yellow);
                    return;
                }
            }
            foreach (var squad in selection)
            {
                Formation f = squad.Form;
                bool movement = true;
                switch (name)
                {
                    case "移至准星":
                    case "移至我的位置": f.SetMovementOrder(MovementOrder.MovementOrderMove(point)); break;
                    case "跟随我": f.SetMovementOrder(MovementOrder.MovementOrderFollow(Mission.MainAgent)); break;
                    case "冲锋": f.SetMovementOrder(MovementOrder.MovementOrderCharge); break;
                    case "原地停止": f.SetMovementOrder(MovementOrder.MovementOrderStop); break;
                    case "向敌推进": f.SetMovementOrder(MovementOrder.MovementOrderAdvance); break;
                    case "后退": f.SetMovementOrder(MovementOrder.MovementOrderFallBack); break;
                    default: movement = false; break;
                }
                if (movement) { squad.LastMove = name; continue; }
                switch (name)
                {
                    case "自由射击": f.SetFiringOrder(FiringOrder.FiringOrderFireAtWill); break;
                    case "停止射击": f.SetFiringOrder(FiringOrder.FiringOrderHoldYourFire); break;
                    case "横队": f.SetArrangementOrder(ArrangementOrder.ArrangementOrderLine); break;
                    case "盾墙": f.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall); break;
                    case "疏散": f.SetArrangementOrder(ArrangementOrder.ArrangementOrderLoose); break;
                    case "方阵": f.SetArrangementOrder(ArrangementOrder.ArrangementOrderSquare); break;
                    case "圆阵": f.SetArrangementOrder(ArrangementOrder.ArrangementOrderCircle); break;
                    case "面向敌人": f.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy); break;
                    default: throw new InvalidOperationException("Unknown group order");
                }
                if(name=="自由射击" || name=="停止射击")squad.LastFire=name;
                else if(name!="面向敌人")squad.LastShape=name;
            }
            Notify(Who(selection) + "已接令 · " + name, Colors.Green);
        }
    }
}
