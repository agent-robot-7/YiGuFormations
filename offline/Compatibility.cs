// Runs in a disposable process, without a campaign, characters, or a live mission.
// Uses YiGu's own target classification read-only. Never changes YiGu's patches.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Remoting.Messaging;
using System.IO;
using HarmonyLib;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order.Visual;
using TaleWorlds.Localization;
using TaleWorlds.Library;
using TaleWorlds.Core;

internal static class Entry
{
    static int Main(string[] args)
    {
        var folders=new[]{args[0],args[1],@"Modules\YiGuThreeKingdoms",@"Modules\Native",
            @"Modules\SandBox",@"Modules\Bannerlord.ButterLib",@"Modules\Bannerlord.UIExtenderEx",
            @"Modules\Bannerlord.MBOptionScreen"}.Select(x=>Path.Combine(args[0],x,@"bin\Win64_Shipping_Client")).ToArray();
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            var file=new AssemblyName(e.Name).Name+".dll";
            foreach(string f in folders){
                string p=Path.Combine(f,file);
                if(File.Exists(p))return Assembly.LoadFrom(p);
            }
            return null;
        };
        try{Probe.Run(args);return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
internal static class Probe
{
    static void Check(bool ok,string label){if(!ok)throw new Exception("FAILED: "+label);}
    static readonly string[] conflict={"OrderController.SelectAllFormations","OrderController.SetOrder"};
    static string Target(MethodBase m){return m.DeclaringType.Name+"."+m.Name;}
    static object Empty(Type type){return FormatterServices.GetUninitializedObject(type);}
    static void Put(object value,string field,object data){AccessTools.Field(value.GetType(),field).SetValue(value,data);}

    // Agent's static constructor looks up animation names. Only this disposable
    // test process lacks a native animation server. No DLLs are changed.
    sealed class Animations:RealProxy
    {
        internal Animations(Type type):base(type){}
        public override IMessage Invoke(IMessage message)
        {
            var call=(IMethodCallMessage)message;
            if(call.MethodName!="GetActionCodeWithName")throw new InvalidOperationException(call.MethodName);
            return new ReturnMessage(1,null,0,call.LogicalCallContext,call);
        }
    }

    internal static void Run(string[] args)
    {
        bool legacy=args[3]=="old";
        string expected=legacy?"3.0.0.0":"3.1.1.0";
        var yigu=Assembly.LoadFrom(Path.Combine(args[0],@"Modules\YiGuThreeKingdoms\bin\Win64_Shipping_Client\Yigu.ThreeKingdoms.dll"));
        var mod=Assembly.LoadFrom(Path.Combine(args[2],@"bin\Win64_Shipping_Client\YiGuFormations.dll"));
        Check(mod.GetName().Version.ToString()==expected,"wrong build under test");
        var ui=mod.GetType("YiGuFormations.NativeOrders",true);
        var guard=yigu.GetType("YiGu.ThreeKingdoms.Modules.ModConflictGuard.HarmonyTargetGuard",true);
        var classify=AccessTools.Method(guard,"ProtectedFeature");
        Check(classify!=null,"missing classifier");
        var sentinels=new[]{
            AccessTools.Method(typeof(OrderController),"SetOrder",new[]{typeof(OrderType)}),
            AccessTools.Method(typeof(OrderController),"SelectAllFormations",new[]{typeof(Agent),typeof(bool)})};
        foreach(var method in sentinels)
            Check(method!=null&&classify.Invoke(null,new object[]{method,new List<Patch>()})!=null,"expected guarded battle targets");
        var harmony=new Harmony("yigu.formations.orderpages.v3");
        try
        {
            AccessTools.Method(ui,"Install").Invoke(null,null);
            AccessTools.Method(ui,"Install").Invoke(null,null);
            var own=harmony.GetPatchedMethods().ToArray();
            Check(own.Length==18,"18 targets including command handling");
            var blocked=new List<string>();
            foreach(var target in own)
            {
                var pi=Harmony.GetPatchInfo(target);
                var patchList=pi.Prefixes.Concat(pi.Postfixes).Concat(pi.Finalizers).Concat(pi.Transpilers).ToList();
                Check(patchList.Count(p=>p.owner==harmony.Id)==1,"duplicate patch "+Target(target));
                var affected=classify.Invoke(null,new object[]{target,patchList});
                if(affected!=null)blocked.Add(Target(target));
                if(!legacy)Check(target.DeclaringType.Assembly==typeof(MissionOrderVM).Assembly,"non-UI target "+target);
            }
            Console.WriteLine("Classified "+own.Length+" actual patches for "+expected+". Protected: "+blocked.Count+" "+String.Join(", ",blocked.OrderBy(x=>x)));
            if(legacy)Check(blocked.OrderBy(x=>x).SequenceEqual(conflict),"baseline must reproduce both reported conflicts");
            else
            {
                Check(blocked.Count==0,"protected targets");
                foreach(var sentinel in sentinels)Check(!own.Contains(sentinel),"controller patched");
                Check(own.Any(x=>Target(x)=="MissionOrderVM.OpenToggleOrder") && own.Any(x=>Target(x)=="OrderItemVM.OnExecuteAction"),"UI action handling");
                TestAction(ui,mod);
            }
            Console.WriteLine("PASS YiGu classifier and expected order targets for "+expected);
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            Check(!harmony.GetPatchedMethods().Any(),"probe cleanup");
        }
    }

    // A harmless visual order stands in for the native renderer. The game VM
    // and its real ExecuteAction dispatch, instance field and prefix are exercised.
    private sealed class SampleOrder:VisualOrder
    {
        public int Calls;
        public SampleOrder(string id):base(id){}
        public override bool IsTargeted(){return false;}
        public override TextObject GetName(OrderController controller){return null;}
        public override void ExecuteOrder(OrderController controller,VisualOrderExecutionParameters p){Calls++;}
        protected override bool? OnGetFormationHasOrder(Formation formation){return false;}
    }
    static void Send(OrderController controller,VisualOrder command)
    {
        var item=(OrderItemVM)Empty(typeof(OrderItemVM));
        Put(item,"_orderController",controller);
        Put(item,"Order",command);
        item.ExecuteAction(default(VisualOrderExecutionParameters));
    }
    static int TryOrder(OrderController controller,string id)
    {
        var command=new SampleOrder(id);
        Send(controller,command);
        return command.Calls;
    }
    // The recorder receives the native visual order, but never calls the
    // simulation, issues movement or tries to render live battle animations.
    private sealed class Recorder:OrderController
    {
        private Recorder():base(null,null,null){}
        internal int Calls;
        internal OrderType Last;
        internal Formation[] Recipients;
        public override void SetOrder(OrderType order)
        {
            Calls++;Last=order;Recipients=SelectedFormations.ToArray();
        }
        protected override void SelectFormation(Formation formation,Agent owner)
        {
            if(IsFormationSelectable(formation))_selectedFormations.Add(formation);
        }
    }
    static Formation MakeFormation(Team team,Agent player,out Agent soldier)
    {
        var f=(Formation)Empty(typeof(Formation));
        Put(f,"Team",team);Put(f,"_playerOwner",player);
        Put(f,"_detachedUnits",new MBList<Agent>());
        var line=Empty(typeof(Formation).Assembly.GetType("TaleWorlds.MountAndBlade.LineFormation",true));
        soldier=(Agent)Empty(typeof(Agent));Put(soldier,"_health",100f);
        var units=(System.Collections.IList)Activator.CreateInstance(AccessTools.Field(line.GetType(),"_allUnits").FieldType);
        units.Add(soldier);Put(line,"_allUnits",units);Put(f,"_arrangement",line);
        team.FormationsIncludingSpecialAndEmpty.Add(f);
        return f;
    }
    static void TestRecipients(Type ui,Assembly mod,object instance,object battle,Recorder controller)
    {
        var team=(Team)Empty(typeof(Team));
        Put(team,"<FormationsIncludingSpecialAndEmpty>k__BackingField",new MBList<Formation>());
        Put(team,"<IsPlayerGeneral>k__BackingField",true);
        var player=(Agent)Empty(typeof(Agent));
        controller.Owner=player;
        Put(controller,"<simulationFormations>k__BackingField",new Dictionary<Formation,Formation>());
        Put(battle,"team",team);Put(battle,"player",player);
        var vm=(MissionOrderVM)Empty(typeof(MissionOrderVM));
        Put(instance,"vm",vm);
        var bar=(MissionOrderTroopControllerVM)Empty(typeof(MissionOrderTroopControllerVM));
        Put(bar,"<TroopList>k__BackingField",new MBList<OrderTroopItemVM>());
        Put(bar,"MissionOrder",vm);Put(vm,"_troopController",bar);Put(instance,"ui",bar);
        Put(vm,"_orderSets",new MBBindingList<OrderSetVM>());
        Put(vm,"_callbacks",new MissionOrderCallbacks{SetSuspendTroopPlacer=value=>{}});
        var page=(System.Collections.IList)AccessTools.Field(ui,"page").GetValue(instance);
        var dict=AccessTools.Field(battle.GetType(),"squads");
        var squads=(System.Collections.IDictionary)Activator.CreateInstance(dict.FieldType);
        var byForm=AccessTools.Field(battle.GetType(),"byForm");
        var lookup=(System.Collections.IDictionary)Activator.CreateInstance(byForm.FieldType);
        dict.SetValue(battle,squads);byForm.SetValue(battle,lookup);
        Agent soldier;
        var native=MakeFormation(team,player,out soldier);
        var figures=new Dictionary<int,Formation>();
        var soldiers=new Dictionary<int,Agent>();
        foreach(int id in new[]{9,10,16,17})
        {
            var f=MakeFormation(team,player,out soldier);figures.Add(id,f);soldiers.Add(id,soldier);
            var squad=Activator.CreateInstance(mod.GetType("YiGuFormations.Squad",true),new object[]{id,"枪兵",f});
            squads.Add(id,squad);lookup.Add(f,squad);
            if(id<=16)page.Add(squad);
        }
        var selected=(MBList<Formation>)controller.SelectedFormations;
        var before=AccessTools.Method(ui,"BeforeOpen");
        var view=Assembly.Load("TaleWorlds.MountAndBlade.View");
        var charge=(VisualOrder)Activator.CreateInstance(view.GetType("TaleWorlds.MountAndBlade.ViewModelCollection.Order.Visual.Default.Orders.MovementOrders.ChargeVisualOrder",true),new object[]{"order_movement_charge"});
        selected.Add(figures[9]);
        Check((bool)before.Invoke(null,new object[]{vm}) && selected.Single()==figures[9],"preserve single selection");
        Send(controller,charge);
        Check(controller.Calls==1 && controller.Last==OrderType.Charge && controller.Recipients.Single()==figures[9],"charge only ninth");
        selected.Add(figures[16]);Send(controller,charge);
        Check(controller.Calls==2 && controller.Recipients.SequenceEqual(new[]{figures[9],figures[16]}),"charge ninth and sixteenth");
        selected.Add(native);Send(controller,charge);
        Check(controller.Calls==2,"reject foreign native selection");selected.Remove(native);
        selected.Add(figures[17]);Send(controller,charge);
        Check(controller.Calls==2,"reject next page selection");selected.Clear();
        Check((bool)before.Invoke(null,new object[]{vm}) && selected.SequenceEqual(new[]{figures[9],figures[10],figures[16]}),"reopen selects page");
        Send(controller,charge);
        Check(controller.Calls==3 && controller.Recipients.SequenceEqual(selected),"charge selected page");
        selected.Clear();selected.Add(native);selected.Add(figures[17]);
        bar.OnSelectFormationWithIndex(100);
        Check(selected.SequenceEqual(new[]{figures[9],figures[10],figures[16]}),"real key zero excludes native and next page");
        selected.Clear();selected.Add(figures[10]);
        bar.OnSelectFormationWithIndex(100);
        Check(selected.SequenceEqual(new[]{figures[9],figures[10],figures[16]}),"zero reselects this page");
        Console.WriteLine("PASS actual zero-key UI route, with sparse numbers and selections from other pages.");
        Check(TryOrder(controller,"order_toggle_ai")==0 && TryOrder(controller,"order_toggle_transfer")==0,"no AI or transfer with live selection");
        Check(TryOrder(controller,"order_toggle_fire")==1 && TryOrder(controller,"order_toggle_mount")==1,"unrelated toggles pass through");
        Put(soldiers[10],"_health",0f);Send(controller,charge);
        Check(controller.Calls==3,"reject changes between selection and delivery");
        Put(soldiers[10],"_health",100f);
        Put(team,"<IsPlayerGeneral>k__BackingField",false);
        Send(controller,charge);
        Check(controller.Calls==3,"lost command");
        Console.WriteLine("PASS native ChargeVisualOrder: 9, 9+16, empty reopen -> 9+10+16, excluding native/17, no command after loss.");
    }
    static void TestAction(Type ui,Assembly mod)
    {
        var controller=(Recorder)Empty(typeof(Recorder));
        Put(controller,"_selectedFormations",new MBList<Formation>());
        var other=(OrderController)Empty(typeof(OrderController));
        var holder=AccessTools.Field(ui,"active");
        var instance=Empty(ui);
        var battle=Empty(mod.GetType("YiGuFormations.BattleOrders",true));
        Put(battle,"orders",controller);
        Put(instance,"orders",controller);
        Put(instance,"battle",battle);
        Put(instance,"page",Activator.CreateInstance(AccessTools.Field(ui,"page").FieldType));
        foreach(var id in new[]{"order_toggle_ai","order_toggle_transfer","order_movement_charge"})
            Check(TryOrder(controller,id)==1,"unmodified native page "+id);
        holder.SetValue(null,instance);
        try
        {
            Check(TryOrder(controller,"order_toggle_ai")==0,"delegation denied on extension");
            Check(TryOrder(controller,"order_toggle_transfer")==0,"wrong transfer UI denied on extension");
            Check(TryOrder(controller,"order_movement_charge")==0,"no target, no command");
            Check(TryOrder(other,"order_toggle_ai")==1,"independent controller unaffected");
            Check(TryOrder(other,"order_toggle_transfer")==1,"other controller transfer unaffected");
            var api=typeof(Agent).Assembly.GetType("TaleWorlds.MountAndBlade.MBAPI",true);
            var anim=AccessTools.Field(api,"IMBAnimation");
            Check(anim.GetValue(null)==null,"expected offline animation API");
            anim.SetValue(null,new Animations(anim.FieldType).GetTransparentProxy());
            try{TestRecipients(ui,mod,instance,battle,controller);}
            finally{anim.SetValue(null,null);}
        }
        finally{holder.SetValue(null,null);}
        Check(TryOrder(controller,"order_toggle_ai")==1,"native page restored");
        Console.WriteLine("PASS actual order item dispatch, independent controller, missing selection, AI/transfer, native page restoration.");
    }
}
