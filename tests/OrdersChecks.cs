using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using YiGuFormations;

internal static partial class Simulation
{
    // The modal creates a request first. Only the later callback on the
    // mission thread may mutate the simulated formations or issue orders.
    private sealed class OrdersHarness
    {
        internal readonly BattleOrders Battle;
        private readonly FormationMenu menu;
        private readonly List<bool> ended = new List<bool>();
        private OrdersVM panel;

        internal OrdersHarness()
        {
            Battle = new BattleOrders(mission.PlayerTeam, mission.MainAgent);
            menu = (FormationMenu)mission.Behavior;
            typeof(FormationMenu).GetField("battle", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(menu, Battle);
        }

        internal OrdersVM Open(bool command = false, params int[] previous)
        {
            ended.Clear();
            panel = new OrdersVM(Battle, command, previous, commit => ended.Add(commit), null);
            return panel;
        }

        internal void Pending(string operation)
        {
            Expect(ended.Count == 0 && panel.Apply == null, operation + " stays open");
        }

        internal void Cancel()
        {
            panel.ExecuteClose();
            Expect(ended.SequenceEqual(new[] { false }) && panel.Apply == null, "cancel emits no order");
        }

        internal void Commit()
        {
            Expect(ended.SequenceEqual(new[] { true }) && panel.Apply != null, "one completed request");
            panel.Apply(menu);
        }

        internal void Seed(int count)
        {
            var exact = Filter.Build(Battle.ReadRoster()).Single(s => s.TroopId == "xiliang");
            for (int i = 0; i < count; i++)
                Expect(Battle.SplitExtra(null, exact, 2, 9 + i) == null, "prepare squad " + (9 + i));
        }
    }

    private static void CheckOrdersUI()
    {
        int before = checks;
        CheckUiLists();
        CheckUiSplit();
        CheckUiValidation();
        CheckUiOrders();
        CheckUiKeys();
        Console.WriteLine("PASS: " + (checks-before) + " checks through the new formation view model and simulated mission.");
    }

    private static void CheckUiLists()
    {
        Reset();
        var empty = new OrdersHarness();
        var vm = empty.Open();
        Expect(vm.Troops.Count == 0 && !vm.CanSubmit, "no eligible troops");
        vm.ExecuteSubmit();
        empty.Pending("empty selection");
        empty.Cancel();

        Reset();
        for (int i = 0; i < 17; ++i) Add(1, "infantry" + i, "近卫" + i.ToString("D2"));
        Add(1, "twinA", "同名");
        Add(1, "twinB", "同名");
        var hold = Add(2, "captain", "校尉");
        slots[1].Captain = hold;
        Add(2, "hero", "武将").IsHero = true;
        var test = new OrdersHarness();
        vm = test.Open();
        var first = vm.Troops.Select(s => s.Title).ToArray();
        Expect(first.Length == 7 && first.Distinct().Count() == 7, "first seven troop rows");
        vm.ExecuteNext();
        var next = vm.Troops.Select(s => s.Title).ToArray();
        Expect(next.Length == 7 && !next.Intersect(first).Any(), "troop pagination");
        vm.ExecuteNext();
        Expect(vm.Troops.Count == 5, "last page excludes captain and hero");
        vm.ExecutePrevious();
        Expect(next.SequenceEqual(vm.Troops.Select(s => s.Title)), "previous troop page");
        vm.SearchText = "同名";
        Expect(vm.Troops.Count == 2 && vm.Troops[0].Title != vm.Troops[1].Title, "identifiers distinguish namesakes");
        vm.Troops[1].ExecuteChoose();
        vm.Targets.Single(t => t.Number == 5).ExecuteChoose();
        vm.ExecuteAll();
        Expect(vm.CanSubmit && vm.Amount == "1", "namesake filtered by actual character id");
        vm.SearchText = "无此编制";
        Expect(vm.Troops.Count == 0 && !vm.CanSubmit, "hidden troop cannot be submitted after search");
        vm.SearchText = "";
        vm.ExecuteTypes();
        var spears = vm.Troops.Single(t => t.Title.Contains("枪矛步兵"));
        spears.ExecuteChoose();
        vm.ExecuteAll();
        Expect(vm.Amount == "19", "equipment category aggregates eligible units only");
        test.Cancel();
        Expect(slots[0].CountOfUnits == 19 && slots[4].CountOfUnits == 0 &&
            mission.PlayerTeam.PlayerOrderController.Calls == 0, "cancel never transfers any unit");
    }

    private static void CheckUiSplit()
    {
        Reset();
        for (int i = 0; i < 5; ++i) Add(1);
        for (int i = 0; i < 4; ++i) Add(2);
        Add(1, "bow", "持弓卫").Equipment[0] = Weapon("bow", WeaponClass.Bow);
        slots[3].Captain = new Agent();
        slots[5].IsConvenientForTransfer = false;
        var test = new OrdersHarness();
        var vm = test.Open();
        Expect(vm.Targets.Count == 8 && vm.Targets.Select(t => t.Number).OrderBy(n => n)
            .SequenceEqual(Enumerable.Range(1, 8)), "eight native targets including disabled slots");
        Expect(vm.Targets.Where(t => !t.Enabled).Select(t => t.Number).OrderBy(n => n)
            .SequenceEqual(new[] {1,2,4,6}), "occupied, reserved and ineligible slots locked");
        vm.Troops.Single(t => t.Title.Contains("西凉长枪卫")).ExecuteChoose();
        vm.Targets.Single(t => t.Number == 5).ExecuteChoose();
        vm.ExecuteAll();
        Expect(vm.Amount == "9", "all exact troops from both native sources");
        vm.ExecuteHalf(); Expect(vm.Amount == "5", "half rounds up");
        vm.ExecuteLess(); Expect(vm.Amount == "4", "minus one");
        vm.ExecuteMore(); Expect(vm.Amount == "5", "plus one");
        vm.ExecuteMoreTen(); Expect(vm.Amount == "9", "increase by ten limited to available count");
        vm.ExecuteLessTen(); Expect(vm.Amount == "1", "decrease by ten never goes below one");
        foreach (var invalid in new[] { "", "0", "-1", "10", "5.5", "abc", "2147483648" })
        {
            vm.Amount = invalid;
            Expect(!vm.CanSubmit, "invalid count blocked " + invalid);
            vm.ExecuteSubmit();
            test.Pending("invalid count " + invalid);
        }
        vm.Amount = "６";
        Expect(vm.CanSubmit, "full-width count accepted");
        vm.ExecuteSubmit();
        Expect(slots[4].CountOfUnits == 0, "split queued before committing");
        test.Commit();
        Expect(slots[4].CountOfUnits == 6 && slots[4].Units.All(a => a.Character.StringId == "xiliang") &&
               slots[0].Units.Single().Character.StringId == "bow" && slots[1].CountOfUnits == 3,
               "native split ignores other types and respects exact count");

        vm = test.Open();
        vm.Troops.Single(t => t.Title.Contains("西凉长枪卫")).ExecuteChoose();
        vm.ExecuteAll();
        Expect(vm.Amount == "3", "separated units excluded from default pool");
        vm.Sources.Single(t => t.Number == 5).ExecuteChoose();
        vm.Troops.Single(t => t.Title.Contains("西凉长枪卫")).ExecuteChoose();
        vm.ExecuteAll();
        Expect(vm.Amount == "6", "explicitly split an already separated native squad");
        vm.Amount = "2";
        vm.ExecuteExtra();
        foreach (var invalid in new[] { "0", "8", "10.5", "2147483648" })
        {
            vm.ExtraNumber = invalid;
            Expect(!vm.CanSubmit, "invalid extension number blocked " + invalid);
        }
        vm.ExtraNumber = "２５";
        Expect(vm.CanSubmit, "sparse full-width extension number");
        vm.ExecuteSubmit();
        test.Commit();
        var squad = test.Battle.ActiveSquads().Single();
        Expect(squad.Number == 25 && squad.Form.CountOfUnits == 2 && slots[4].CountOfUnits == 4 &&
            slots[1].CountOfUnits == 3, "source and custom id carried through commit");
        vm = test.Open();
        vm.Sources.Single(t => t.Number == 25).ExecuteChoose();
        vm.Troops.Single().ExecuteChoose();
        vm.Amount = "1";
        vm.ExecuteExtra();
        vm.ExtraNumber = "25";
        Expect(!vm.CanSubmit, "existing extension number blocked");
        vm.ExtraNumber = "9";
        vm.ExecuteSubmit();
        test.Commit();
        Expect(test.Battle.ActiveSquads().Count == 2 && squad.Form.CountOfUnits == 1,
            "split from an extension squad into another");
    }

    private static void CheckUiValidation()
    {
        Reset();
        Add(1);
        var wounded = Add(1);
        var test = new OrdersHarness();
        var vm = test.Open();
        vm.Troops.Single().ExecuteChoose();
        vm.Targets.Single(t => t.Number == 5).ExecuteChoose();
        vm.ExecuteAll();
        vm.ExecuteSubmit();
        wounded.Active = false;
        test.Commit();
        Expect(slots[4].CountOfUnits == 0 && mission.PlayerTeam.PlayerOrderController.Calls == 0,
               "casualty between submit and callback prevents partial transfer");
        wounded.Active = true;
        vm = test.Open();
        vm.ExecuteAll();
        vm.Targets.Single(t => t.Number == 5).ExecuteChoose();
        vm.ExecuteSubmit();
        var reinforcement = Add(5, "reinforcement", "援军");
        test.Commit();
        Expect(slots[4].Units.Single() == reinforcement && slots[0].CountOfUnits == 2,
               "target occupied between submit and callback preserved");

        Reset();
        for (int i = 1; i <= 8; ++i) Add(i);
        test = new OrdersHarness();
        vm = test.Open();
        Expect(vm.Targets.All(t => !t.Enabled), "no native targets available");
        vm.Amount = "1";
        vm.ExecuteExtra();
        vm.ExtraNumber = "9";
        Expect(vm.CanSubmit, "extension available when native slots occupied");
        vm.ExecuteSubmit();
        test.Commit();
        Expect(test.Battle.ActiveSquads().Single().Number == 9, "new extension with full native roster");
    }

    private static void CheckUiKeys()
    {
        Reset();
        for (int i = 0; i < 27; ++i) Add(1);
        var test = new OrdersHarness();
        test.Seed(9);
        var squads = test.Battle.ActiveSquads();
        var a = squads[0];
        var b = squads[1];
        var vm = test.Open(true);
        vm.Key("W");
        test.Pending("no order with no selection");
        vm.Key("D1");
        Expect(vm.SelectedNumbers.SequenceEqual(new[] {9}) && vm.Squads[0].Active, "1 selects first visible row");
        vm.Key("W");
        vm.Key("Q");
        test.Commit();
        Expect(a.Form.Move.Name == "charge" && b.Form.Move.Name == "move", "W issues exactly one charge");
        vm = test.Open(true, 9);
        vm.Key("D2");
        Expect(vm.SelectedNumbers.SequenceEqual(new[] {10}), "explicit selection replaces recalled squad");
        vm.Key("Q");
        test.Commit();
        Expect(b.Form.Move.Leader == mission.MainAgent && a.Form.Move.Name == "charge", "Q follows player");

        vm = test.Open(true);
        vm.Key("PageDown");
        vm.Key("D8");
        Expect(vm.SelectedNumbers.Length == 0, "key for absent row does not select a hidden squad");
        vm.Key("D1");
        Expect(vm.SelectedNumbers.SequenceEqual(new[] {17}), "1 is relative to current page");
        vm.Key("X");
        test.Commit();
        Expect(squads.Last().Form.Shape == ArrangementOrder.ArrangementOrderShieldWall &&
               a.Form.Shape != ArrangementOrder.ArrangementOrderShieldWall, "X shield wall on current page");
        vm = test.Open(true, 9);
        vm.Key("H");
        test.Commit();
        Expect(a.Form.FiringOrder == FiringOrder.FiringOrderHoldYourFire, "H holds fire");
        vm = test.Open(true, 9);
        vm.Key("G");
        test.Commit();
        Expect(a.Form.FiringOrder == FiringOrder.FiringOrderFireAtWill, "G permits fire");

        vm=test.Open(true,9,10);
        vm.Key("D1");
        Expect(vm.SelectedNumbers.SequenceEqual(new[]{9}),"replace remembered selection explicitly");
        vm.Key("D0");
        Expect(vm.SelectedNumbers.Length==9,"zero selects all extended units");
        vm.Key("BackSpace");
        Expect(vm.SelectedNumbers.Length==0,"clear without issuing orders");
        test.Cancel();
        vm = test.Open(true, 9, 10);
        vm.Key("T");
        Expect(vm.IsCombo && !vm.CanSend, "empty order set cannot be dispatched");
        vm.ExecuteDispatch();
        test.Pending("empty order set");
        vm.Key("W"); vm.Key("Q");
        vm.Key("V"); vm.Key("X");
        vm.Key("G"); vm.Key("H");
        vm.Key("D");
        Expect(vm.CanSend && vm.Commands.Where(r => r.Active).Select(r => r.Key).OrderBy(k => k)
            .SequenceEqual(new[] {"D", "H", "Q", "X"}), "one command per channel, last one wins");
        Expect(vm.QueueText.Contains("跟随我") && vm.QueueText.Contains("盾墙") && vm.QueueText.Contains("停止射击") &&
               !vm.QueueText.Contains("冲锋"), "queue summary reflects replacements");
        vm.Commands.Single(t => t.Title == "并回原版队").ExecuteChoose();
        Expect(!vm.IsMerge && vm.CanSend, "do not mix staged orders with a merge");
        vm.Key("X"); Expect(!vm.QueueText.Contains("盾墙"), "same key toggles one queued command off");
        vm.Key("X");
        test.Pending("staged changes");
        Expect(a.Form.Move.Name == "charge" && b.Form.Shape != ArrangementOrder.ArrangementOrderShieldWall,
            "no early effects while staging multiple commands");
        vm.ExecuteDispatch();
        test.Commit();
        Expect(squads.Take(2).All(s => s.Form.Move.Leader == mission.MainAgent &&
            s.Form.Shape == ArrangementOrder.ArrangementOrderShieldWall &&
            s.Form.FiringOrder == FiringOrder.FiringOrderHoldYourFire && s.OrderText.Contains("盾墙") &&
            s.OrderText.Contains("停止射击")), "combined order changes all selected squads");
        Expect(squads.Skip(2).All(s => s.Form.Move.Name == "move" &&
            s.Form.FiringOrder == FiringOrder.FiringOrderFireAtWill), "unselected squads unaffected");
        vm = test.Open(true, 10);
        vm.ExecuteCombo(); vm.Key("W");
        test.Cancel();
        Expect(b.Form.Move.Leader == mission.MainAgent, "cancelling staged charge leaves follow in effect");
        vm = test.Open(true, 9, 10);
        vm.ExecuteCombo(); vm.Key("E"); vm.Key("Enter");
        test.Commit();
        Expect(a.Form.Move.Name == "hold" && b.Form.Move.Name == "hold", "Enter commits combination");
        vm = test.Open();
        vm.Key("Left"); vm.Key("PageDown");
        Expect(vm.Sources[0].Focused && vm.Sources[0].Number > 8, "left keyboard column pages extended sources");
        vm.Key("Space");
        Expect(vm.Sources[0].Active && vm.Amount == "2", "keyboard picks source");
        vm.Key("N");
        Expect(vm.IsGrid, "keyboard opens orders");
        vm.Key("M");
        Expect(vm.IsSplit, "keyboard opens split");
        test.Cancel();
    }

    private static void CheckUiOrders()
    {
        Reset();
        for (int i = 0; i < 27; ++i) Add(1);
        var test = new OrdersHarness();
        test.Seed(10);
        var squads = test.Battle.ActiveSquads();
        var first = squads[0];
        var ninth = squads[8];
        var vm = test.Open(true);
        Expect(vm.SelectedNumbers.Length == 0 && vm.Squads.Count == 8,
            "fresh command panel never pre-selects unrequested squads");
        vm.Squads.Single(t => t.Number == 9).ExecuteChoose();
        vm.ExecuteNext();
        Expect(vm.Squads.Count == 2 && vm.SelectedNumbers.SequenceEqual(new[] {9}), "selection retained across page");
        vm.Squads.Single(t => t.Number == 17).ExecuteChoose();
        Expect(vm.SelectedNumbers.SequenceEqual(new[] { 9, 17 }), "cross-page multiselect");
        vm.ExecutePrevious();
        var selected = vm.Squads.Single(t => t.Number == 9);
        Expect(selected.Active, "selected row remains active when returning");
        selected.ExecuteChoose();
        Expect(vm.SelectedNumbers.SequenceEqual(new[] {17}), "toggle deselects one squad");
        vm.Squads.Single(t => t.Number == 9).ExecuteChoose();
        vm.Commands.Single(t => t.Title == "盾墙").ExecuteChoose();
        Expect(squads.All(s => s.Form.Shape != ArrangementOrder.ArrangementOrderShieldWall),
               "squad order deferred");
        test.Commit();
        Expect(squads.Where(s => s.Form.Shape == ArrangementOrder.ArrangementOrderShieldWall)
            .Select(s => s.Number).SequenceEqual(new[] { 9, 17 }), "only selected squads receive shield wall");
        vm = test.Open(true, 9, 17, 999);
        Expect(vm.SelectedNumbers.SequenceEqual(new[] {9,17}), "preselection rejects absent squads");
        vm.ExecuteClear();
        Expect(vm.SelectedNumbers.Length == 0, "clear selections");
        vm.SearchText = "17";
        Expect(vm.Squads.Count == 1 && vm.Squads[0].Number == 17, "search squad across pages");
        vm.SearchText = "";
        vm.ExecutePage();
        Expect(vm.SelectedNumbers.SequenceEqual(vm.Squads.Where(t => t.Enabled).Select(t => t.Number)),
            "page selection limited to visible rows");
        vm.ExecuteEvery();
        Expect(vm.SelectedNumbers.SequenceEqual(Enumerable.Range(9,10)), "select all spans pages");
        test.Cancel();
        Expect(squads.All(t => t.Form.Move.Name == "move"), "cancel command does not issue movement");

        vm = test.Open(true, 9, 17);
        vm.Commands.Single(t => t.Title == "冲锋").ExecuteChoose();
        ninth.Form.IsAIControlled = true;
        test.Commit();
        Expect(first.Form.Move.Name == "move" && ninth.Form.Move.Name == "move",
            "command aborts if one selected squad became unavailable");
        vm = test.Open(true);
        vm.ExecuteEvery();
        Expect(vm.SelectedNumbers.Length == 9 && !vm.SelectedNumbers.Contains(17), "skip AI squad");
        test.Cancel();
        ninth.Form.IsAIControlled = false;
        vm = test.Open();
        vm.ExecuteOrders();
        vm.ExecuteSplit();
        Expect(vm.Troops.Count > 0, "tab switch back to split");
        vm.ExecuteOrders();
        vm.ExecuteClear();
        vm.Squads.Single(t => t.Number == 9).ExecuteChoose();
        vm.ExecuteNext();
        vm.Squads.Single(t => t.Number == 17).ExecuteChoose();
        vm.Commands.Single(t => t.Title == "并回原版队").ExecuteChoose();
        test.Pending("merge destination needed");
        vm.Targets.Single(t => t.Number == 1 && t.Enabled).ExecuteChoose();
        Expect(vm.CanSubmit, "can merge into occupied original squad");
        vm.ExecuteSubmit();
        int prior = slots[0].CountOfUnits;
        test.Commit();
        Expect(slots[0].CountOfUnits == prior + 4 && test.Battle.ActiveSquads().Count == 8 &&
               !test.Battle.CanOrder(first) && !test.Battle.CanOrder(ninth),
               "only chosen squads returned to native destination");
        var all = mission.PlayerTeam.FormationsIncludingSpecialAndEmpty.SelectMany(f => f.Units).ToList();
        Expect(all.Count == 27 && all.Distinct().Count() == 27, "no duplicates or losses through UI");
        vm = test.Open(true, 9, 17);
        Expect(vm.SelectedNumbers.Length == 0, "discard selection after squads merged");
        test.Cancel();
    }
}
