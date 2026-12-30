using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.InputSystem;
using YiGuFormations;

internal static class SimulationEntry
{
    private static int Main(string[] args)
    {
        string path = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string name = new AssemblyName(e.Name).Name;
            if (!name.StartsWith("TaleWorlds.", StringComparison.Ordinal) && name != "System.Numerics.Vectors") return null;
            string file = Path.Combine(path, name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        try { Simulation.Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}

internal static partial class Simulation
{
    private static Mission mission;
    private static Formation[] slots;
    private static MultiSelectionInquiryData list;
    private static TextInquiryData text;
    private static string last;
    private static int serial, checks;
    private static bool pendingUI;

    private static void Expect(bool pass, string name)
    {
        if (!pass) throw new Exception(name + " failed. Last notice: " + last);
        checks++;
    }

    private static void Reset()
    {
        list = null;
        text = null;
        last = null;
        pendingUI = false;
        mission = Mission.Current = new Mission();
        slots = mission.PlayerTeam.Slots;
        var module = new SubModule();
        module.OnMissionBehaviorInitialize(mission);
        module.OnMissionBehaviorInitialize(mission);
    }
    private static void Tick(bool hotkey = false)
    {
        Input.Press = hotkey;
        mission.Behavior.OnMissionTick(0.02f);
        Input.Press = false;
    }
    private static MissionWeapon Weapon(string name, params WeaponClass[] classes)
    {
        return new MissionWeapon { Item = new Description { StringId = name, Name = name }, Usages = classes };
    }
    private static Agent Add(int slot, string id = "xiliang", string name = "西凉长枪卫")
    {
        var f = slots[slot - 1];
        var a = new Agent { Team = f.Team, Formation = f, Index = ++serial,
            Character = new Description { StringId = id, Name = name } };
        a.Equipment[0] = Weapon("lz201_liangzhou_inf_spear_04", WeaponClass.TwoHandedPolearm);
        f.Team.ActiveAgents.Add(a);
        return a;
    }
    private static void Choose(string prefix)
    {
        Expect(list != null && list.InquiryElements.Any(e => e.Title.StartsWith(prefix)), "option " + prefix);
        var next = list;
        list = null;
        pendingUI = true;
        next.AffirmativeAction(new List<InquiryElement> { next.InquiryElements.First(e => e.Title.StartsWith(prefix)) });
        Tick();
        Expect(list == null && text == null, "deferred callback while dialog active");
        pendingUI = false;
        Tick();
    }
    private static void Type(string value)
    {
        Expect(text != null && text.TextCondition(value).Item1, "input " + value);
        var next = text;
        text = null;
        next.AffirmativeAction(value);
        Tick();
    }
    private static void CheckMenu()
    {
        Reset();
        for (int i = 0; i < 24; i++) Add(1);
        for (int i = 0; i < 12; i++) Add(2);
        var different = Add(1, "spear2", "西凉枪兵");
        var hero = Add(1); hero.IsHero = true;
        var flag = Add(1); flag.Banner = new object();
        var loose = Add(1); loose.IsDetachedFromFormation = true;
        var operatorAgent = Add(2); operatorAgent.IsUsingGameObject = true;
        var retired = Add(2); retired.Retreat = true;
        var enemy = Add(2); enemy.Team = new Team();
        var captain = Add(2); slots[1].Captain = captain;
        Add(9); Add(10);
        slots[4].PlayerOwner = null;
        var orders = mission.PlayerTeam.PlayerOrderController;
        orders.SelectFormation(slots[0]); orders.SelectFormation(slots[1]);
        Tick(true);
        Expect(list.IsSeachAvailable && list.MinSelectableOptionCount == 1 && list.MaxSelectableOptionCount == 1, "search and single select");
        Expect(list.InquiryElements.Any(e => e.Title == "西凉长枪卫  ·  36 人"), "eligible exact count");
        Expect(list.InquiryElements.Any(e => e.Title == "【分类】长杆步兵  ·  37 人"), "category count");
        Choose("西凉长枪卫");
        foreach (var s in new [] { null, "", "0", "-1", "3.5", "1a", "37", "999999999999999999" })
            Expect(!text.TextCondition(s).Item1, "reject " + s);
        foreach (var s in new [] { "1", "36", "全部", "*", " ３０ " })
            Expect(text.TextCondition(s).Item1, "accept " + s);
        Type("３０");
        Expect(list.InquiryElements.Count(e => e.Identifier is Formation) == 6 && list.InquiryElements[0].Title.StartsWith("第 5 队"), "empty slots");
        Choose("第 5 队");
        Expect(slots[4].CountOfUnits == 30 && slots[4].Units.All(a => a.Character.StringId == "xiliang" &&
               !a.IsHero && a.Banner == null && !a.IsDetachedFromFormation && !a.IsUsingGameObject &&
               !a.Retreat && a.Team == mission.PlayerTeam && a != captain), "exact 30 from two sources");
        Expect(orders.Calls == 2 && orders.SelectedFormations.SequenceEqual(slots.Take(2)), "orders restored");
        Expect(slots[4].PlayerOwner == mission.MainAgent && different.Formation == slots[0], "player owns target");
        Tick(true);
        Expect(list.InquiryElements.Any(e => e.Title == "西凉长枪卫  ·  6 人"), "previous split stays isolated");
        Choose("西凉长枪卫");
        Type("*"); Choose("第 6 队");
        Expect(slots[5].CountOfUnits == 6 && slots[4].CountOfUnits == 30, "split remaining");
        Tick(true); Choose("从指定队伍"); Choose("第 5 队"); Choose("【分类】长杆步兵");
        Type("7"); Choose("第 7 队");
        Expect(slots[4].CountOfUnits == 23 && slots[6].CountOfUnits == 7, "explicit resplit");
        Tick(true);
        list.NegativeAction(new List<InquiryElement>()); list = null;
        Tick();
        Expect(list == null && text == null && orders.Calls == 4, "cancel");
    }

    private static void CheckSafety()
    {
        Reset(); Add(1); var a = Add(1);
        Tick(true); Choose("西凉长枪卫"); Type("2");
        a.Active = false; Choose("第 5 队");
        Expect(slots[4].CountOfUnits == 0 && last.Contains("仅剩"), "loss before confirmation");
        a.Active = true; Tick(true); Choose("西凉长枪卫"); Type("2");
        Add(5, "other", "已到援军"); Choose("第 5 队");
        Expect(slots[4].CountOfUnits == 1 && slots[0].CountOfUnits == 2 && last.Contains("不可用"), "slot changed");
        Tick(true); Choose("西凉长枪卫"); Type("2");
        mission.PlayerTeam.IsPlayerGeneral = false;
        Choose("第 6 队");
        Expect(mission.PlayerTeam.PlayerOrderController.Calls == 0 && slots[5].CountOfUnits == 0, "authority lost");
        Tick(true); Expect(list == null, "soldier");
        Reset(); Add(1);
        mission.Mode = MissionMode.Deployment;
        Tick(true); Expect(list == null, "deployment");
        mission.Mode = MissionMode.Battle;
        mission.IsNavalBattle = true;
        Tick(true); Expect(list == null, "naval");
        mission.IsNavalBattle = false;
        slots[0].IsAIControlled = true;
        Tick(true); Expect(list == null && last.Contains("没有可调"), "delegated");
        slots[0].IsAIControlled = false;
        slots[0].PlayerOwner = new Agent();
        Tick(true); Expect(list == null, "other commander");
        Reset(); for (int i = 1; i <= 8; ++i) Add(i);
        Tick(true); Choose("西凉长枪卫"); Type("1");
        Expect(!list.InquiryElements.Any(e => e.Identifier is Formation) &&
               list.InquiryElements.Any(e => e.Title.StartsWith("第 9 队")), "only extra slots when eight occupied");
        Choose("第 9 队");
        Reset(); Add(1);
        slots[4].Captain = new Agent(); slots[5].PlayerOwner = new Agent(); slots[6].IsConvenientForTransfer = false;
        Tick(true); Choose("西凉长枪卫"); Type("*");
        Expect(list.InquiryElements.Count(e => e.Identifier is Formation) == 4 && list.InquiryElements[0].Title.StartsWith("第 8 队"), "reserved targets");
        mission.Behavior.OnRemoveBehavior(); Choose("第 8 队");
        Expect(slots[7].CountOfUnits == 0, "late callback after end");
        GameNetwork.IsMultiplayerOrReplay = true;
        Reset(); Expect(mission.Behavior == null, "multiplayer/replay");
        GameNetwork.IsMultiplayerOrReplay = false;
    }
    private static void CheckRoles()
    {
        Reset();
        var mounted = Add(1); mounted.HasMount = true;
        var archer = Add(1); archer.Equipment[1] = Weapon("bow", WeaponClass.Bow);
        var thrown = Add(1); thrown.Equipment[0] = Weapon("javelin", WeaponClass.Javelin, WeaponClass.OneHandedPolearm);
        var halberd = Add(1, "ji", "戟兵"); halberd.Equipment[0] = Weapon("ji", WeaponClass.TwoHandedPolearm);
        var named = Add(1, "wu", "吴枪阵武卫"); named.Equipment[0] = halberd.Equipment[0];
        var plain = Add(1, "low", "西凉徒兵"); plain.HasShieldCached = true;
        var d1 = Add(1, "a", "同名"); var d2 = Add(1, "b", "同名");
        var battle = new BattleOrders(mission.PlayerTeam, mission.MainAgent);
        var roster = battle.ReadRoster();
        var filters = Filter.Build(roster);
        Expect(roster.Count(t=>(t.Roles&Role.Spear)!=0) == 4, "real weapon, not javelin or horse");
        Expect(filters.Single(f => f.Label == "长杆步兵").Available == 5, "includes halberds");
        Expect(roster.Count(t=>(t.Roles&Role.Shield)!=0) == 1, "legacy shield");
        Expect(Filter.Roles(roster).Count==9 && Filter.Roles(roster).Sum(r=>r.Available)==roster.Count &&
               roster.All(x=>Filter.Roles(roster).Count(r=>r.Matches(x))==1),"one training branch per soldier");
        var exact = filters.Single(f => f.Label == "同名 · 2");
        Expect(battle.Execute(null, exact, 1, slots[4]) == null && d1.Formation == slots[0] && d2.Formation == slots[4], "ID, not shared name");
    }
    public static void Run()
    {
        InformationManager.DisplayMessageInternal += info => last = info.Information;
        InformationManager.IsAnyInquiryActiveInternal = () => pendingUI;
        MBInformationManager.OnShowMultiSelectionInquiry += (dialog, pause, force) =>
        {
            Expect(pause && list == null && text == null, "list pause");
            list = dialog;
        };
        InformationManager.OnShowTextInquiry += (dialog, pause, force) =>
        {
            Expect(pause && list == null && text == null, "text pause");
            text = dialog;
        };
        CheckMenu();
        CheckSafety();
        CheckRoles();
        CheckExtended();
        CheckOrdersUI();
        PlanChecks();
        RuleChecks();
        CrewChecks();
        Console.WriteLine("PASS: " + checks + " checks with native inquiry events and a simulated battle.");
    }
}
