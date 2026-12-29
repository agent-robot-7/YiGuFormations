using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.Library;
using YiGuFormations;

internal static partial class Simulation
{
    private static Agent OfficerAt(int slot,string id,string name)
    {
        var a=Add(slot,id,name);a.IsHero=true;return a;
    }
    private static BattleOrders CurrentBattle(){return new BattleOrders(mission.PlayerTeam,mission.MainAgent);}
    private static Detail TroopDetail(int n,int count)
    {
        return new Detail{Number=n,Count=count,Id="xiliang",Label="西凉长枪卫"};
    }
    private static void PlanChecks()
    {
        var first=checks;
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"plan-test-"+Guid.NewGuid().ToString("N"));
        var store=new PlanStore(path);
        Reset(); mission.Mode=MissionMode.Deployment;
        for(int i=0;i<18;i++)Add(1);
        var cap=OfficerAt(1,"ma","马超");
        var guard=OfficerAt(2,"li","李严");
        var protectedAgent=OfficerAt(1,"protected","原队长");
        slots[0].Captain=protectedAgent;
        var special=OfficerAt(9,"general","将军");
        var reserve=OfficerAt(10,"bodyguard","亲卫");
        var roster=CurrentBattle();
        bool? accepted=null;
        var vm=new PlanVM(roster,true,null,store,1,v=>accepted=v);
        Expect(vm.Editable&&vm.Number=="9"&&vm.Draft.Rows.Count==1,"deployment initializes");
        vm.ExecuteAccept();Expect(!accepted.HasValue,"reject blank");
        vm.Number="*";vm.Amount="全部";
        Expect(vm.Draft.Rows[0].Number==0&&vm.Draft.Rows[0].Count==0,"reject nonnumeric requests");
        vm.Number="９";
        vm.ExecuteName();vm.TroopSearch="西凉";vm.Types.Single().ExecutePick();vm.Amount="１０";vm.ExecutePosition();
        Expect(vm.Draft.Rows[0].Count==10&&vm.Draft.Rows[0].Position=="左翼","count/position");
        vm.People.Single(x=>x.Title=="马超").ExecutePick();
        vm.People.Single(x=>x.Title=="李严").ExecuteMember();
        Expect(vm.People.Single(x=>x.Title=="原队长").Enabled==false && vm.People.Count==3,"lock captain, ignore special");
        vm.ExecuteAdd();vm.Number="10";vm.Types.Single().ExecutePick();
        Expect(vm.Amount=="8","subtract reserved");
        vm.Amount="5";vm.People.Single(x=>x.Title=="李严").ExecutePick();
        Expect(vm.Draft.Rows[0].Escorts.Count==0&&vm.Draft.Rows[1].Captain.Id=="li","one role only");
        vm.Units[0].ExecutePick();vm.People.Single(x=>x.Title=="李严").ExecuteMember();
        vm.Units[1].ExecutePick();
        vm.Number="9";vm.ExecuteSave();Expect(!store.Exists(1),"refuse duplicate slot");
        vm.Number="10";vm.ExecuteSave();Expect(store.Exists(1),"persist deployment");
        vm.Amount="6";vm.ExecuteSave();Expect(store.Load(1).Rows[1].Count==5,"protect existing preset");
        vm.ExecuteSave();Expect(store.Load(1).Rows[1].Count==6,"confirm overwrite");
        vm.ExecuteSlotNext();vm.ExecuteLoad();Expect(vm.Slot==2&&vm.Draft.Rows.Count==2&&!store.Exists(2),"empty slot keeps draft");
        vm.ExecuteSlotBack();vm.ExecuteLoad();vm.ExecuteAccept();Expect(accepted==true,"plan accepted");
        var menu=(FormationMenu)mission.Behavior;
        mission.IsTeleportingAgents=true;
        Expect(menu.PlanningValid(),"native field deployment keeps spawn positioning enabled");
        mission.IsFieldBattle=false;mission.IsSiegeBattle=true;
        Expect(menu.PlanningValid(),"siege planning during spawn positioning");
        mission.PlayerTeam.IsPlayerGeneral=false;
        Expect(!menu.PlanningValid(),"do not show planner when serving as a soldier");
        mission.PlayerTeam.IsPlayerGeneral=true;mission.IsFieldBattle=true;mission.IsSiegeBattle=false;
        menu.QueuePlan(vm.Draft);vm.Draft.Rows[0].Count=1;
        Expect(!menu.CommitPlan(.1f)&&slots[0].CountOfUnits==20&&slots[1].CountOfUnits==1,"no deployment leaks");
        mission.Mode=MissionMode.Battle;
        Expect(!menu.PlanningValid(),"close planning tab after deployment");
        mission.IsTeleportingAgents=true;
        Expect(menu.CommitPlan(.25f)&&slots[0].CountOfUnits==20,"wait for spawn");
        slots[0].Direction=new Vec2(0,1);mission.IsTeleportingAgents=false;
        Expect(menu.CommitPlan(.1f)&&!menu.CommitPlan(.1f),"apply exactly once");
        var full=mission.PlayerTeam.FormationsIncludingSpecialAndEmpty;
        Expect(full.Count==12&&full[10].CountOfUnits==12&&full[11].CountOfUnits==6&&slots[0].CountOfUnits==3,"10+2,6 separated");
        Expect(full[10].Captain==cap&&cap.Formation==full[10]&&guard.Formation==full[10],"captain plus hero");
        Expect(full[11].Captain==null && slots[0].Captain==protectedAgent && special.Formation==slots[8]&&reserve.Formation==slots[9],"preserve commander & reserved formations");
        Expect(full[10].Move.Target.AsVec2.x<0,"left flank destination");
        Reset();
        for(int i=0;i<14;i++)Add(1);
        var replacement=OfficerAt(2,"ma","马超");
        var wrong=OfficerAt(2,"li","同编号的其他人");
        var namesake=OfficerAt(2,"other","李严");
        var battle=CurrentBattle();accepted=null;
        var preview=new PlanVM(battle,false,null,store,1,v=>accepted=v);
        preview.ExecuteLoad();
        Expect(preview.Status.Contains("李严")&&preview.Units[1].DetailText.Contains("4/6"),"shortage and identity conflict");
        preview.ExecuteAccept();Expect(!accepted.HasValue,"short read requires approval");
        preview.ExecuteAccept();Expect(accepted==true,"partial plan accepted");
        bool ok;
        string reply=battle.ApplyPlan(preview.Draft,out ok);
        Expect(!ok&&reply.Contains("缺2人")&&reply.Contains("缺1名武将"),"shortage reported");
        var a=battle.Visible(1)[0];var b=battle.Visible(1)[1];
        Expect(a.Form.Captain==replacement&&a.Form.CountOfUnits==11&&b.Form.CountOfUnits==4,"new mission, fresh agent identity");
        Expect(wrong.Formation==slots[1]&&namesake.Formation==slots[1],"never substitute wrong hero");
        Expect(battle.Snapshot().Rows[0].Count==10,"do not double count hero");
        var edit=new PlanVM(battle,false,null,store,2,v=>accepted=v);
        edit.ExecuteSave();Expect(store.Load(2).Rows[0].Captain.Id=="ma"&&store.Load(2).Rows[0].Count==10,"save live plan");
        edit.Units[1].ExecutePick();edit.People.Single(p=>p.Title=="马超").ExecutePick();
        battle.ApplyPlan(edit.Draft,out ok);
        Expect(ok&&a.Form.Captain==null&&b.Form.Captain==replacement&&replacement.Formation==b.Form,"captain reassignment");
        edit=new PlanVM(battle,false,null,store,2,v=>accepted=v);
        edit.Units[1].ExecutePick();edit.ExecuteClearHeroes();
        battle.ApplyPlan(edit.Draft,out ok);
        Expect(ok&&b.Form.Captain==null&&replacement.Formation==slots[1],"return hero to source");
        var followup=battle.Snapshot();
        followup.Rows[0].Captain=new HeroChoice("ma","马超");
        followup.Rows[0].Escorts.Add(new HeroChoice("other","李严"));namesake.RejectTransfer=true;
        battle.ApplyPlan(followup,out ok);
        Expect(!ok&&a.Form.Captain==null&&replacement.Formation==slots[1]&&namesake.Formation==slots[1],"rollback if hero failed");
        namesake.RejectTransfer=false;battle.ApplyPlan(followup,out ok);
        Expect(ok&&a.Form.Captain==replacement&&namesake.Formation==a.Form,"successful retry");
        var parentCaptain=OfficerAt(1,"new","新队长");slots[0].Captain=parentCaptain;
        Expect(slots[0].IsAIControlled&&battle.ReturnToNative(new List<Squad>{a},slots[0])!=null,
            "reject a delegated destination even for a squad with a captain");
        slots[0].SetControlledByAI(false,false);
        Expect(battle.ReturnToNative(new List<Squad>{a},slots[0])==null&&replacement.Formation==slots[0]&&
             namesake.Formation==slots[0]&&slots[0].Captain==parentCaptain&&a.Form.Captain==null,"merge with heroes");
        var invalidText=new[]{"<broken","<!DOCTYPE test [<!ENTITY a 'bad'>]><test/>",
           "<YiGuFormations schema='1'><Squad number='9' count='-1' label='x' troop='t' category='None' position='原地'/></YiGuFormations>"};
        foreach(var text in invalidText)
        {
            File.WriteAllText(store.PathOf(3),text);
            var bad=new PlanVM(battle,false,null,store,3,v=>accepted=v);
            var original=bad.Draft;bad.ExecuteLoad();
            Expect(bad.Draft==original&&bad.Status.Contains("失败"),"malformed preset ignored");
        }
        Reset();
        var pure=CurrentBattle();
        for(int i=0;i<5;i++)Add(1).HasShieldCached=true;
        var rolePlan=new Lineup();rolePlan.Rows.Add(new Detail{Mask=Role.Spear,Label="长枪",Count=3,Number=9});
        rolePlan.Rows.Add(new Detail{Mask=Role.Shield,Label="盾兵",Count=5,Number=10});
        store.Save(4,rolePlan,false);
        var overlap=pure.Preview(store.Load(4),pure.PlanPool(false),pure.Officers(false));
        Expect(overlap[0].Troops.Count==3&&overlap[1].Troops.Count==2&&overlap.SelectMany(x=>x.Troops).Distinct().Count()==5,"overlapping roles reserved once");
        var stale=new Lineup();stale.Rows.Add(TroopDetail(17,2));stale.Rows[0].Captain=new HeroChoice("a","张辽");
        var later=OfficerAt(1,"a","张辽");slots[0].Captain=later;
        pure.ApplyPlan(stale,out ok);Expect(!ok&&slots[0].Captain==later&&pure.Visible(2).Single().Form.Captain==null,"native captain reserved at execution");
        Reset();Add(1);mission.Mode=MissionMode.Deployment;
        menu=(FormationMenu)mission.Behavior;menu.QueuePlan(stale);mission.Mode=MissionMode.Battle;mission.PlayerTeam.IsPlayerGeneral=false;
        Expect(menu.CommitPlan(6)&&!menu.CommitPlan(1)&&slots[0].CountOfUnits==1,"no command, no mutations");
        Reset();for(int i=0;i<50;i++)Add(1);
        var same=CurrentBattle();var lineup=new Lineup();
        foreach(int n in new[]{9,10,16,17,35,Int32.MaxValue})lineup.Rows.Add(TroopDetail(n,4));
        same.ApplyPlan(lineup,out ok);Expect(ok&&same.ActiveSquads().Count==6,"create sparse with common native index");
        var firstPage=same.Visible(1);
        Expect(same.NextPage(0,1)==1&&same.NextPage(1,1)==2&&same.NextPage(2,1)==4&&same.NextPage(4,-1)==2,"page number gaps");
        Expect(same.NextPage(0,-1)==(Int32.MaxValue-1)/8&&same.NextPage((Int32.MaxValue-1)/8,1)==0,"sparse wrap");
        var controller=same.Controller;controller.SelectFormation(slots[0]);
        Expect(same.PickOnPage(firstPage,0,false)&&controller.SelectedFormations.Single()==firstPage[0].Form,"select squad 9 instead of native 1");
        Expect(same.PickOnPage(firstPage,1,false)&&controller.SelectedFormations.Single()==firstPage[1].Form,"select 10 with same tag");
        Expect(!same.PickOnPage(firstPage,2,false)&&controller.SelectedFormations.Single()==firstPage[1].Form,"gap does not select parent");
        same.PickOnPage(firstPage,7,true);Expect(controller.SelectedFormations.Count==2&&controller.SelectedFormations.Contains(firstPage[2].Form),"Ctrl-add 16");
        same.PickOnPage(firstPage,1,true);Expect(controller.SelectedFormations.Single()==firstPage[2].Form,"Ctrl-drop 10");
        same.PickOnPage(firstPage,100,false);Expect(controller.SelectedFormations.Count==3&&!controller.SelectedFormations.Contains(slots[0]),"select page only");
        // The game normally falls back to selecting the whole army on opening.
        // Exercise the exact page repair used by the UI before that can happen.
        controller.ClearSelectedFormations();
        Expect(!same.SelectionOnPage(firstPage),"no implicit order targets while dispatching");
        Expect(same.PreparePageSelection(firstPage)&&controller.SelectedFormations.SequenceEqual(firstPage.Select(s=>s.Form)),"reopen empty pick selects this page only");
        same.PickOnPage(firstPage,1,false);
        Expect(same.PreparePageSelection(firstPage)&&controller.SelectedFormations.Single()==firstPage[1].Form,"reopen preserves squad 10");
        same.PickOnPage(firstPage,7,true);
        controller.SelectFormation(slots[0]);
        controller.SelectFormation(same.Visible(2).Single().Form);
        Expect(!same.SelectionOnPage(firstPage)&&controller.SelectedFormations.Count==4,"reject mixed selection before dispatch without changing targets");
        Expect(same.PreparePageSelection(firstPage)&&controller.SelectedFormations.SequenceEqual(new[]{firstPage[1].Form,firstPage[2].Form}),"reopen drops native and cross-page picks only");
        firstPage[2].Form.IsAIControlled=true;
        Expect(!same.SelectionOnPage(firstPage)&&same.PreparePageSelection(firstPage)&&controller.SelectedFormations.Single()==firstPage[1].Form,"remove non-commandable squad");
        firstPage[2].Form.IsAIControlled=false;
        mission.PlayerTeam.IsPlayerGeneral=false;
        Expect(!same.PreparePageSelection(firstPage)&&!same.SelectionOnPage(firstPage)&&controller.SelectedFormations.Single()==firstPage[1].Form,"page repair does not touch selections after command loss");
        mission.PlayerTeam.IsPlayerGeneral=true;
        Expect(!same.PreparePageSelection(new List<Squad>())&&controller.SelectedFormations.Single()==firstPage[1].Form,"empty page never falls through to the whole army");
        same.PickOnPage(same.Visible(2),0,false);Expect(controller.SelectedFormations.Single()==same.Visible(2)[0].Form,"next page squad 17");
        var wiped=same.Visible(2).Single();
        foreach(var soldier in wiped.Form.Units.ToList())soldier.Formation=null;
        same.CollectEmpty();Expect(!controller.SelectedFormations.Any()&&same.NextPage(1,1)==4,"cleanup removes stale selection");
        Expect(!same.PickOnPage(new List<Squad>{wiped},0,false),"cannot order empty/stale");
        Expect(!same.PreparePageSelection(new List<Squad>{wiped})&&!controller.SelectedFormations.Any(),"wiped page cannot reopen or select native units");
        Add(3);
        same.PickOnPage(firstPage,1,false);
        same.RestoreRegular(new[]{slots[0],slots[1],slots[2],firstPage[1].Form,slots[0],null});
        Expect(controller.SelectedFormations.SequenceEqual(new[]{slots[0],slots[2]}),"restore prior regular picks without stale, duplicate or special units");
        var oldOwner=controller.Owner;controller.Owner=null;
        same.RestoreRegular(new[]{slots[0]});
        Expect(controller.SelectedFormations.Count==2,"do not alter selection after owner change");
        controller.Owner=oldOwner;var h=OfficerAt(3,"ho","副将");h.Formation=firstPage[1].Form;
        firstPage[1].Form.Captain=h;same.HandOver();
        Expect(h.Formation==slots[0] && firstPage[1].Form.Captain==null,"release extension captain during handover");
        Reset();
        for(int i=0;i<10;i++)Add(1);
        var badSpot=CurrentBattle();mission.CanMove=false;slots[0].Direction=new Vec2(0,1);
        var fallback=new Lineup();var f=TroopDetail(9,6);f.Position="后列";fallback.Rows.Add(f);
        string msg=badSpot.ApplyPlan(fallback,out ok);
        Expect(!ok&&msg.Contains("原地列阵")&&badSpot.Visible(1).Single().Form.Move.Target.AsVec2.x==1,"invalid offset falls back in place");
        Reset();
        mission.Mode=MissionMode.Deployment;Add(1);Add(1);
        var undecided=OfficerAt(1,"hero1","待分配");
        undecided.Formation=null;
        var duplicate=OfficerAt(1,"hero2","临时队长");
        var third=OfficerAt(1,"hero3","第三人");
        var lastMan=CurrentBattle();
        var early=new PlanVM(lastMan,true,null,store,5,v=>accepted=v);
        early.ExecuteName();early.TroopSearch="西凉";early.Types.Single().ExecutePick();early.Amount="1";
        Expect(early.People.Single(o=>o.Title=="待分配").DetailText.Contains("待分配"),"unassigned during deployment");
        early.People.Single(o=>o.Title=="待分配").ExecutePick();
        early.People.Single(o=>o.Title=="临时队长").ExecuteMember();
        early.People.Single(o=>o.Title=="第三人").ExecuteMember();
        Expect(early.Draft.Rows.Single().Escorts.Count==2,"several escorts in one squad");
        undecided.Formation=slots[0];mission.Mode=MissionMode.Battle;
        lastMan.ApplyPlan(early.Draft,out ok);var small=lastMan.Visible(1).Single().Form;
        Expect(ok&&small.Captain==undecided&&small.CountOfUnits==4&&third.Formation==small&&duplicate.Formation==small,"captain from vanilla deployment plus two escorts");
        small.Units.Single(u=>!u.IsHero).Formation=null;
        var reduced=new PlanVM(lastMan,false,null,store,5,v=>accepted=v);
        Expect(reduced.Draft.IsValid()&&reduced.Draft.Rows[0].Count==0,"depleted squad can still adjust heroes");
        reduced.ExecuteSave();
        Expect(store.Load(5).Rows[0].Count==1 && store.Load(5).Rows[0].Escorts.Count==2,"save initial count for hero-only survivor squad");
        reduced.ExecuteClearHeroes();lastMan.ApplyPlan(reduced.Draft,out ok);
        lastMan.CollectEmpty();
        Expect(ok&&lastMan.ActiveSquads().Count==0&&undecided.Formation==slots[0]&&third.Formation==slots[0],"hero-only squad returns to home");
        foreach(int i in Enumerable.Range(1,5))if(File.Exists(store.PathOf(i)))File.Delete(store.PathOf(i));
        Directory.Delete(path,false);
        Console.WriteLine("PASS: "+(checks-first)+" deployment, officer, page-selection, and isolated preset checks.");
    }
}
