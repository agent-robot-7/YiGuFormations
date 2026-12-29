using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.InputSystem;
using TaleWorlds.MountAndBlade;
using YiGuFormations;

internal static partial class Simulation
{
    private static void Commands()
    {
        Input.Orders = true; Tick(true); Input.Orders = false;
    }

    private static void ChooseSeveral(params string[] names)
    {
        var next = list;
        list = null;
        var selected = names.Select(name => next.InquiryElements.Single(e => e.Title.StartsWith(name))).ToList();
        Expect(selected.Count <= next.MaxSelectableOptionCount, "multiselect allowed");
        next.AffirmativeAction(selected);
        Tick();
    }

    private static void DirectOrder(int number, string label)
    {
        Commands();
        string name = "第 " + number + " 队";
        if (!list.InquiryElements.Any(i => i.Title.StartsWith(name))) Choose("跨页查找");
        Choose(name);
        Choose(label);
    }

    private static void OpenExtra(string count)
    {
        Tick(true); Choose("西凉长枪卫"); Type(count);
    }

    private static void TestExtraUI()
    {
        Reset();
        Commands(); Expect(list == null && last.Contains("尚无"), "no extra entries before split");
        for (int i = 0; i < 4; i++) Add(1);
        for (int i = 0; i < 60; i++) Add(2);
        for (int i = 3; i <= 10; ++i) Add(i, "fixed", "留守部队");
        Agent general = slots[8].Units.Single(), guard = slots[9].Units.Single();
        var full = mission.PlayerTeam.FormationsIncludingSpecialAndEmpty;
        mission.PlayerTeam.PlayerOrderController.SelectFormation(slots[0]);
        OpenExtra("10"); Choose("第 9 队");
        Expect(full.Count == 11 && full[10].CountOfUnits == 10 && slots[0].CountOfUnits == 0 &&
               slots[1].CountOfUnits == 54, "real roster across multiple sources");
        Expect(!mission.PlayerTeam.PlayerOrderController.SelectedFormations.Any(), "empty source deselected");
        var a = full[10];
        Expect(a.PlayerOwner == mission.MainAgent && a.Move.Name == "move", "ownership and initial move");

        OpenExtra("8"); Choose("指定扩展队号");
        foreach (var s in new [] { "", "0", "-9", "8", "9", "nine", "9.9", "999999999999" })
            Expect(!text.TextCondition(s).Item1, "deny duplicate and invalid number");
        Type("１７"); var b = full[11];
        OpenExtra("6"); Choose("指定扩展队号"); Type("49"); var c = full[12];
        Expect(full.Count == 13 && a != b && b != c && b.CountOfUnits == 8 && c.CountOfUnits == 6,
               "sparse IDs, no preallocation");
        Expect(full.Take(10).SequenceEqual(slots) && mission.PlayerTeam.FormationsIncludingEmpty.SequenceEqual(slots.Take(8))
               && slots[8].Units.Single() == general && slots[9].Units.Single() == guard, "unchanged native slots");
        Commands(); Expect(list.InquiryElements.Any(e => e.Title.StartsWith("第 49 队")), "opens latest page");
        Choose("下一页"); Choose("第 9 队"); Choose("跟随我");
        Expect(a.Move.Leader == mission.MainAgent && b.Move.Name == "move" && c.Move.Name == "move", "independent follow");
        Commands(); Choose("下一页"); Choose("第 17 队"); Choose("冲锋");
        Expect(b.Move.Name == "charge" && a.Move.Name == "follow", "other page retained command");
        Commands(); Choose("上一页"); Choose("跨页查找");
        ChooseSeveral("第 9 队", "第 49 队"); Choose("盾墙");
        Expect(a.Shape == ArrangementOrder.ArrangementOrderShieldWall && c.Shape == a.Shape &&
               b.Shape != a.Shape && b.Move.Name == "charge" && a.Move.Name == "follow", "cross-page order scope");
        Tick(true); Choose("指挥扩展队"); Choose("全部扩展队"); Choose("停止射击");
        Expect(full.Skip(10).All(f => f.FiringOrder == FiringOrder.FiringOrderHoldYourFire), "all extended fire orders");
        Expect(slots.All(f => f.FiringOrder == FiringOrder.FiringOrderFireAtWill), "native selection untouched");
        mission.Scene.Hit = false; DirectOrder(17, "移至准星");
        Expect(b.Move.Name == "charge" && last.Contains("不可通行"), "no terrain hit");
        mission.Scene.Hit = true; mission.CanMove = false; DirectOrder(17, "移至准星");
        Expect(b.Move.Name == "charge" && last.Contains("不可通行"), "blocked aim");
        mission.CanMove = true; DirectOrder(17, "移至准星");
        Expect(b.Move.Name == "move" && b.Move.Target.Point.x == 20f, "valid aim");
        DirectOrder(49, "移至我的位置");
        Expect(c.Move.Target.Point.x == 1f, "move to player");
        DirectOrder(49, "原地停止"); Expect(c.Move.Name == "hold", "hold");
        DirectOrder(49, "向敌推进"); Expect(c.Move.Name == "advance", "advance");
        DirectOrder(49, "后退"); Expect(c.Move.Name == "back", "fall back");

        Tick(true); Choose("从指定队伍"); Choose("第 17 队"); Choose("西凉长枪卫"); Type("2"); Choose("第 10 队");
        Expect(b.CountOfUnits == 6 && full[13].CountOfUnits == 2, "split an extra");
        var d = full[13];
        Commands(); Choose("本页全选"); Choose("圆阵");
        Expect(a.Shape == ArrangementOrder.ArrangementOrderCircle && d.Shape == a.Shape &&
               b.Shape != a.Shape && c.Shape != a.Shape, "page only");
        Tick(true); Choose("从指定队伍"); Choose("第 10 队"); Choose("西凉长枪卫"); Type("*"); Choose("第 1 队");
        Expect(slots[0].CountOfUnits == 2 && !full.Contains(d), "split into empty original");
        DirectOrder(49, "并回原版队"); Choose("第 3 队");
        Expect(slots[2].CountOfUnits == 7 && !full.Contains(c) && full.Contains(a) && full.Contains(b), "merge with occupied");
        Commands(); Choose("全部扩展队"); Choose("并回原版队"); Choose("第 2 队");
        Expect(full.SequenceEqual(slots) && slots[1].CountOfUnits == 56, "all return and free slots");
        Expect(slots.Sum(f => f.CountOfUnits) == 72, "no troops lost or duplicated");
        OpenExtra("1"); Choose("第 9 队");
        Expect(full.Count == 11 && full.Last().CountOfUnits == 1, "released number reusable");
    }

    private static void TestMany()
    {
        Reset();
        var original = new List<Agent>();
        for (int i = 0; i < 200; ++i) original.Add(Add(1));
        var orders = new BattleOrders(mission.PlayerTeam, mission.MainAgent);
        var exact = Filter.Build(orders.ReadRoster()).First(f => f.TroopId != null);
        for (int n = 9; n <= 80; ++n)
        {
            string problem = orders.SplitExtra(null, exact, 2, n);
            Expect(problem == null && orders.NextNumber() == n + 1, "dynamic creation " + n);
        }
        var active = orders.ActiveSquads();
        var full = mission.PlayerTeam.FormationsIncludingSpecialAndEmpty;
        Expect(active.Count == 72 && active.Select(s => s.Page).Distinct().Count() == 9, "72 extras, 9 pages");
        Expect(active.All(s => s.Form.CountOfUnits == 2 && s.Form.PlayerOwner == mission.MainAgent &&
               s.Form.Index == 0 && s.Form.TransferDepth == 0), "shared engine tags, independent rosters");
        Expect(active.Select(s => s.Form).Distinct().Count() == 72, "no hash identity mixups");
        Expect(orders.InScope(orders.ReadRoster(), null).Count == 56, "skip already separated");
        Expect(full.SelectMany(f => f.Units).Distinct().Count() == 200 && full.Sum(f => f.CountOfUnits) == 200, "conservation");
        Expect(orders.SplitExtra(null, exact, 1, 17) != null && full.Count == 82, "reject reuse of live slot");
        var stale = active.Single(s => s.Number == 18);
        foreach (var a in stale.Form.Units.ToList()) { a.Active = false; a.Formation = null; }
        orders.CollectEmpty();
        Expect(orders.NextNumber() == 18 && !orders.CanOrder(stale) && !full.Contains(stale.Form), "prune killed squad");
        Expect(orders.SplitExtra(null, exact, 1, 18) == null && !orders.CanOrder(stale), "no stale selection after reuse");
        Expect(orders.SplitExtra(null, exact, 1, Int32.MaxValue) == null && full.Count == 83, "sparse identifier");
        orders.HandOver();
        Expect(full.SequenceEqual(slots) && slots[0].CountOfUnits == 198, "survivors after command loss");
    }

    private static void TestFailures()
    {
        Reset(); var a = Add(1); var b = Add(1); Add(1);
        var full = mission.PlayerTeam.FormationsIncludingSpecialAndEmpty;
        OpenExtra("3"); b.Active = false; Choose("第 9 队");
        Expect(full.Count == 10 && last.Contains("仅剩"), "casualty on confirmation");
        b.Active = true;
        OpenExtra("2"); b.RejectTransfer = true; Choose("第 9 队");
        Expect(a.Formation == slots[0] && b.Formation == slots[0] && slots[0].CountOfUnits == 3 &&
               slots[0].TransferDepth == 0 && full.Count == 10, "partial transfer rolled back");
        b.RejectTransfer = false;
        OpenExtra("3"); Choose("第 9 队");
        Tick(true); Choose("从指定队伍"); Choose("第 9 队"); Choose("西凉长枪卫"); Type("1"); Choose("第 10 队");
        Expect(full[10].CountOfUnits == 2 && full[11].CountOfUnits == 1, "all soldiers off bar");
        Commands(); Choose("第 9 队"); full[10].IsAIControlled = true; Choose("冲锋");
        Expect(full[10].Move.Name == "move" && last.Contains("变化"), "stale ownership rejected");
        full[10].IsAIControlled = false;
        mission.MainAgent.Active = false;
        mission.Behavior.OnMissionTick(2f);
        Expect(full.Count == 10 && slots[0].CountOfUnits == 3, "player incapacitated");
        Reset(); Add(1);
        var foreign = new Formation(mission.PlayerTeam, 2);
        mission.PlayerTeam.FormationsIncludingSpecialAndEmpty.Add(foreign);
        OpenExtra("1");
        Expect(list.InquiryElements.All(e => e.Identifier is Formation), "foreign extension guarded");
        Choose("第 5 队");
        Expect(slots[4].CountOfUnits == 1 && mission.PlayerTeam.FormationsIncludingSpecialAndEmpty.Last() == foreign,
               "vanilla fallback");
        Reset(); Add(1); OpenExtra("1"); Choose("第 9 队"); Commands();
        Expect(list.InquiryElements.Single().Title.StartsWith("第 9 队"), "single option");
        Choose("第 9 队"); Choose("并回原版队"); Choose("第 1 队");
        Expect(slots[0].CountOfUnits == 1, "single squad returns to empty native slot");
        Reset(); a = Add(1); b = Add(2); b.RejectTransfer = true;
        OpenExtra("2"); Choose("第 9 队");
        Expect(a.Formation == slots[0] && !slots[0].IsAIControlled && b.Formation == slots[1],
               "rollback restores emptied source ownership");
        b.RejectTransfer = false;
        OpenExtra("1"); Choose("第 9 队");
        var registry = mission.PlayerTeam.FormationsIncludingSpecialAndEmpty;
        var foreignTail = new Formation(mission.PlayerTeam, 3);
        registry.Add(foreignTail);
        mission.Behavior.OnClearScene();
        Expect(registry.Count == 11 && registry.Last() == foreignTail && registry.Take(10).SequenceEqual(slots),
               "scene reset removes only owned groups");
    }

    private static void CheckExtended()
    {
        TestExtraUI();
        TestMany();
        TestFailures();
    }
}
