using System;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using YiGuFormations;

internal static partial class Simulation
{
    private static Agent NamedTroop(int number,string name,string troop,string kind,int tier,string region,string display)
    {
        Agent a=Add(1,troop,kind);
        a.ServiceNo=number;a.ServiceName=name;
        a.Character.Tier=tier;a.Character.CultureId=region;a.Character.CultureName=display;
        return a;
    }
    private static void CrewChecks()
    {
        int first=checks;
        Reset();mission.Mode=MissionMode.Deployment;
        var one=NamedTroop(1,"张义","x","西凉长枪卫",6,"liang","凉州");
        var twin=NamedTroop(2,"张义","x","西凉长枪卫",6,"liang","凉州");
        twin.ServiceTitle="破军";
        var h=NamedTroop(3,"吕信","y","幽州骑士",9,"you","幽州");
        NamedTroop(4,"韩平","z","幽州新兵",0,"you","幽州");
        for(int i=0;i<15;i++)
            NamedTroop(21+i,"高"+i,"u"+i,"部曲"+i,3,"c"+i,"地方"+i.ToString("D2"));
        Add(1,"levy","义勇");
        var battle=CurrentBattle();
        var store=new PlanStore(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"never-write"));
        var vm=new PlanVM(battle,true,null,store,1,ok=>{});
        var d=vm.Draft.Rows.Single();
        Expect(vm.ByRole&&vm.Types.All(x=>x.CanBrowse)&&vm.SinglePage,"only roles on the first page");
        vm.ExecuteTier();
        Expect(vm.Types.First().Title=="9 阶"&&vm.Types.Last().Title=="0 阶","extreme ranks use the actual value");
        vm.TroopSearch="第六阶";vm.Types.Single().ExecutePick();vm.Amount="1";
        Expect(d.Count==1&&d.Tier==6&&d.Id==null,"Chinese rank filter");
        vm.Types.Single().ExecuteBrowse();
        Expect(vm.Types.Single().IsExact&&vm.InGroup&&vm.TroopSearch==""&&vm.Amount=="1","browse preserves headcount");
        vm.Types.Single().ExecutePick();vm.Amount="1";
        Expect(d.Id=="x"&&d.Tier==6&&vm.Back()&&vm.TroopSearch=="第六阶","rank narrowed; parent query restored");
        vm.ExecuteCulture();vm.ExecuteTypeNext();string prior=vm.TypePage;
        vm.Types.First().ExecuteBrowse();vm.ExecuteScopeBack();
        Expect(vm.TypePage==prior&&vm.TypePrev&&vm.Amount=="1","remember culture page");
        vm.TroopSearch="幽州";vm.Types.Single().ExecuteBrowse();
        Expect(vm.Types.Count==2&&vm.Types.All(x=>x.IsExact),"culture grouping uses culture id");
        vm.ExecuteName();vm.TroopSearch="西凉";vm.ExecuteCrew();
        Expect(vm.CrewOpen&&!vm.MainPlan&&vm.CrewNames&&vm.Members.Single().CountText.Contains("0001"),"preview current list");
        Expect(vm.Recruits.Count==8&&vm.RecruitNext,"page eight recruits");
        vm.Wheel(1220,450,true);Expect(vm.RecruitPrev,"wheel on recruitment side");
        vm.CrewQuery="张义";
        Expect(vm.Members.Count==1&&vm.Recruits.Single().CountText.Contains("0002")&&!vm.RecruitPrev,"same name distinct numbers");
        vm.Members.Single().ExecutePick();vm.CrewQuery="破军";vm.Recruits.Single().ExecutePick();
        Expect(vm.MemberTotal.Contains("1 / 1")&&vm.CanResetCrew,"title search and same-size replacement");
        Expect(vm.Back()&&vm.MainPlan&&d.Pins.Count==0&&d.Count==1,"escape cancels uncommitted crew");
        vm.ExecuteCrew();vm.Members.Single().ExecutePick();vm.CrewQuery="０００２";vm.Recruits.Single().ExecutePick();
        vm.CrewQuery="吕信";vm.Recruits.Single().ExecutePick();
        vm.ExecuteCrewDone();
        Expect(d.Mixed&&d.Pins.Count==2&&d.Pins[twin]==2&&d.Pins[h]==3&&!d.Pins.ContainsKey(one),"mixed named list");
        vm.Amount="55";vm.ExecuteMinus();vm.ExecutePlus();
        Expect(d.Count==2&&vm.Amount=="2"&&!vm.CanCount,"typed count cannot damage a named list");
        vm.ExecuteCrew();vm.CrewQuery="张义";vm.Members.Single().ExecutePick();vm.ExecuteRestoreCrew();
        Expect(!vm.CanResetCrew&&vm.Members.Single().CountText.Contains("0002"),"undo by identity");
        vm.ExecuteCrewDone();vm.ExecuteAdd();vm.ExecuteCrew();vm.CrewQuery="张义";
        Expect(vm.Recruits.Single().CountText.Contains("0001"),"others cannot steal pinned troops");
        vm.CrewQuery="未入册";
        Expect(vm.Recruits.Single().CountText.Contains("本场"),"unregistered soldier has temporary number");
        vm.ExecuteCrewCancel();vm.ExecuteDelete();
        var menu=(FormationMenu)mission.Behavior;menu.QueuePlan(vm.Draft);
        d.Pins.Clear();twin.Formation=slots[1];mission.Mode=MissionMode.Battle;
        Expect(menu.CommitPlan(.1f)&&twin.Formation==h.Formation&&twin.Formation!=slots[1]&&one.Formation==slots[0],
            "commit after vanilla reshuffle respects the exact individuals in the queued copy");

        Reset();for(int i=0;i<12;i++)NamedTroop(i+1,"士兵"+i,"x","西凉长枪卫",6,"liang","凉州");
        vm=new PlanVM(CurrentBattle(),true,null,store,1,ok=>{});vm.ExecuteCrew();vm.ExecuteCrewKinds();
        vm.Recruits.Single().ExecuteMember();vm.Recruits.Single().ExecutePick();
        Expect(vm.Members.Single().CountText=="6 人"&&vm.Recruits.Single().CountText=="6 人","add five plus one");
        vm.Members.Single().ExecuteMember();vm.Members.Single().ExecutePick();
        Expect(vm.MemberEmpty&&vm.Recruits.Single().CountText=="12 人","remove five plus one");
        vm.Recruits.Single().ExecuteBrowse();vm.ExecuteCrewNames();vm.ExecuteMemberNext();
        Expect(vm.Members.Count==4&&vm.RecruitEmpty,"whole type added and paged");
        vm.ExecuteCrewDone();vm.ExecuteCrew();vm.ExecuteCrewKinds();vm.Members.Single().ExecuteBrowse();vm.ExecuteCrewDone();
        Expect(vm.Editable&&vm.Draft.Rows.Single().Pins.Count==0&&!vm.Draft.IsValid(),"cleared row must be filled or deleted");

        var orders=new OrdersHarness().Open();orders.ExecuteCulture();
        Expect(!orders.CanSubmit&&orders.Troops.Single().CanBrowse,"no whole-culture order on tab switch");
        orders.Troops.Single().ExecuteBrowse();orders.Troops.Single().ExecuteChoose();
        Expect(orders.CanSubmit&&orders.Amount=="12"&&orders.Back()&&!orders.CanSubmit,"battle culture narrowing and back");
        Console.WriteLine("PASS: "+(checks-first)+" crew editor and selector checks.");
    }
}
