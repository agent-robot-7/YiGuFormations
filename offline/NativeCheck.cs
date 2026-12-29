using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.Serialization;

internal static class NativeCheck
{
    static BindingFlags Old=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static object Bare(Type t){return FormatterServices.GetUninitializedObject(t);}
    static object tapped;
    // The probe stops at the real card callback, before the game requests
    // mouse/keyboard input or tries to dispatch to live agents.
    static bool ObserveCard(object __0){tapped=__0;return false;}
    static int Main(string[] args)
    {
        string[] dirs=args.Skip(1).ToArray();
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            string name=new AssemblyName(e.Name).Name;
            if(name!="0Harmony" && !name.StartsWith("TaleWorlds.") && !name.StartsWith("System."))return null;
            foreach(var dir in dirs)
            {
                var path=Path.Combine(dir,name+".dll");
                if(File.Exists(path))return Assembly.LoadFrom(path);
            }
            return null;
        };
        try
        {
            var mod=Assembly.LoadFrom(args[0]);
            var type=mod.GetType("YiGuFormations.NativeOrders",true);
            type.GetMethod("Install",Old).Invoke(null,null);
            var harmony=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="0Harmony").GetType("HarmonyLib.Harmony");
            var targets=((IEnumerable)harmony.GetMethod("GetAllPatchedMethods",Old).Invoke(null,null)).Cast<MethodBase>().ToList();
            Console.WriteLine("Harmony "+harmony.Assembly.GetName().Version+" installed "+targets.Count+" native hooks.");
            foreach(var p in targets)Console.WriteLine(p.DeclaringType.Name+"."+p.Name);
            if(!(bool)type.GetProperty("Ready",Old).GetValue(null,null)||targets.Count!=18)throw new Exception("Hooks incomplete");
            if(targets.Any(m=>m.DeclaringType.Assembly.GetName().Name!="TaleWorlds.MountAndBlade.ViewModelCollection"))
                throw new Exception("Unexpected non-UI patch");
            if(!targets.Any(m=>m.Name=="OpenToggleOrder")||!targets.Any(m=>m.DeclaringType.Name=="OrderItemVM" && m.Name=="OnExecuteAction"))
                throw new Exception("Missing command guards");
            var troop=targets.Single(p=>p.Name=="UpdateTroops").DeclaringType;
            var card=targets.Single(p=>p.Name=="UpdateSelectionKeyInfo").DeclaringType;
            // Use the actual eight VM bindings with no running game or native agents.
            var listprop=troop.GetProperty("TroopList",Old);
            var bar=Bare(troop);var list=Activator.CreateInstance(listprop.PropertyType);
            listprop.SetValue(bar,list,null);
            foreach(int idx in new int[]{0,1,5,7})
            {
                var c=Bare(card);card.GetField("_formationIndex",Old).SetValue(c,idx);
                list.GetType().GetMethod("Add",Old,null,new Type[]{card},null).Invoke(list,new[]{c});
            }
            troop.GetMethod("RefreshTroopItemBindings",Old).Invoke(bar,null);
            foreach(int i in Enumerable.Range(0,8))
            {
                var c=troop.GetProperty("TroopItem"+i,Old).GetValue(bar,null);
                bool populated=i==0||i==1||i==5||i==7;
                if((c!=null)!=populated||populated&&(int)card.GetProperty("FormationIndex").GetValue(c,null)!=i)
                    throw new Exception("binding "+i);
            }
            var session=Bare(type);
            var original=Array.CreateInstance(card,2);
            for(int j=0;j<2;j++)
            {
                var item=Bare(card);
                card.GetField("_formationIndex",Old).SetValue(item,2+4*j);
                original.SetValue(item,j);
            }
            type.GetField("ui",Old).SetValue(session,bar);
            type.GetField("regular",Old).SetValue(session,original);
            var cards=type.GetField("cards",Old);
            var temporary=(IList)Activator.CreateInstance(cards.FieldType);
            foreach(var c in (IEnumerable)list)
            {
                card.GetProperty("IsSelectable",Old).SetValue(c,true,null);
                temporary.Add(c);
            }
            cards.SetValue(session,temporary);
            type.GetField("number",Old).SetValue(session,2);
            type.GetField("active",Old).SetValue(null,session);
            var probeId="yigu.tests.isolated.card.observer";
            var probe=Activator.CreateInstance(harmony,new object[]{probeId});
            var hook=harmony.Assembly.GetType("HarmonyLib.HarmonyMethod");
            var observer=Activator.CreateInstance(hook,new object[]{typeof(NativeCheck).GetMethod("ObserveCard",Old)});
            var number=troop.GetMethod("OnSelectFormationWithIndex",Old);
            var selected=troop.GetMethod("OnSelectFormation",Old);
            harmony.GetMethod("Patch",Old).Invoke(probe,new object[]{selected,observer,null,null,null});
            try
            {
                for(int i=0;i<8;i++)
                {
                    tapped=null;number.Invoke(bar,new object[]{i});
                    var expected=troop.GetProperty("TroopItem"+i,Old).GetValue(bar,null);
                    if(!Object.ReferenceEquals(tapped,expected))throw new Exception("key to card mismatch "+i);
                }
                card.GetProperty("IsSelectable",Old).SetValue(temporary[0],false,null);
                tapped=null;number.Invoke(bar,new object[]{0});
                if(tapped!=null)throw new Exception("unavailable card selected");
                Console.WriteLine("PASS: actual native index handler routed 8 slots including gaps and ignored a disabled card.");
            }
            finally{harmony.GetMethod("UnpatchAll",Old).Invoke(probe,new object[]{probeId});}
            type.GetMethod("Reset",Old).Invoke(null,new object[]{false});
            if(temporary.Count!=0 || (int)type.GetProperty("Page",Old).GetValue(null,null)!=0 ||
               !((IEnumerable)list).Cast<object>().SequenceEqual(original.Cast<object>()))
                throw new Exception("native list restoration failed");
            for(int i=0;i<8;i++)
            {
                var item=troop.GetProperty("TroopItem"+i,Old).GetValue(bar,null);
                var expected=i==2?original.GetValue(0):i==6?original.GetValue(1):null;
                if(!Object.ReferenceEquals(item,expected))throw new Exception("stale binding "+i);
            }
            Console.WriteLine("PASS: actual eight native slots bound with gaps, then restored without stale bindings; no game started.");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
