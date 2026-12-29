using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Runtime.Serialization;
using TaleWorlds.MountAndBlade;
using YiGuFormations;

static class Standalone {
  static int Main(string[] args) {
    AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
      foreach(var dir in args.Skip(1)) {
        var file=Path.Combine(dir,new AssemblyName(e.Name).Name+".dll");
        if(File.Exists(file))return Assembly.LoadFrom(file);
      }
      return null;
    };
    try { Probe.Run(args[0]);return 0; }
    catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
  }
}
static class Probe {
  const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
  static void Put(object instance,string name,object value){
    instance.GetType().GetField(name,Instance).SetValue(instance,value);
  }
  static void Read(Agent a,int expected=0,string label="",string title=""){
    int n;string value,banner;
    RosterIdentity.Read(a,out n,out value,out banner);
    if(n!=expected||value!=label||banner!=title)throw new Exception("Unexpected identity: "+n+" "+value+" "+banner+" wanted "+expected+" "+label+" "+title);
  }
  static Agent Soldier(){return (Agent)FormatterServices.GetUninitializedObject(typeof(Agent));}
  public static void Run(string path) {
    var a=Soldier();var b=Soldier();var c=Soldier();
    if(path=="none"){
      Read(a);Read(null);
      if(AppDomain.CurrentDomain.GetAssemblies().Any(x=>x.GetName().Name=="YiGuMuster"))throw new Exception("unexpected module load");
      Console.WriteLine("PASS absent module, null agent, no assembly load");
      return;
    }
    var assembly=Assembly.LoadFrom(path);
    var behavior=assembly.GetType("YiGuMuster.MusterBehavior",true);
    var live=behavior.GetProperty("Live",Static);
    if(live.GetValue(null,null)!=null)throw new Exception("expected isolated offline process");
    Read(a);
    var owner=FormatterServices.GetUninitializedObject(behavior);
    live.SetValue(null,owner,null);
    try {
      Read(a);
      var bookClass=assembly.GetType("YiGuMuster.Book",true);
      var book=Activator.CreateInstance(bookClass,Instance,null,new object[]{101},null);
      var ledgerClass=assembly.GetType("YiGuMuster.BattleLedger",true);
      var ledger=Activator.CreateInstance(ledgerClass,Instance,null,new object[]{book,123},null);
      Put(owner,"ledger",ledger);
      var group=(IList)bookClass.GetMethod("Members",Instance).Invoke(book,new object[]{"spear"});
      var personClass=assembly.GetType("YiGuMuster.Person",true);
      var person=Activator.CreateInstance(personClass,true);
      Put(person,"No",42);Put(person,"Name","李虎");Put(person,"Kind","spear");Put(person,"CustomTitle","虎牢卫士");
      group.Add(person);
      var binding=(IDictionary)ledgerClass.GetField("binding",Instance).GetValue(ledger);
      var bind=ledgerClass.GetMethod("Bind",Instance);
      Read(a);
      if(binding.Count!=0)throw new Exception("read allocated a soldier");
      bind.Invoke(ledger,new object[]{a,"spear"});
      Read(a,42,"李虎","虎牢卫士");Read(b);Read(c);
      if(binding.Count!=1)throw new Exception("read mutated the ledger");
      Put(person,"Kills",12);Put(person,"CustomTitle","");
      Read(a,42,"李虎","初露锋芒");
      Put(person,"Kills",0);Read(a,42,"李虎");
      ledgerClass.GetMethod("BeginMission",Instance).Invoke(ledger,null);
      Read(a);bind.Invoke(ledger,new object[]{b,"spear"});Read(b,42,"李虎");Read(a);Read(c);
      Put(owner,"ledger",null);Read(b);
      Put(owner,"ledger",ledger);Read(b,42,"李虎");
      Console.WriteLine("PASS "+assembly.GetName().Version+" Live -> ledger -> binding[Agent] -> No, Name, DisplayTitle (custom/automatic/none), clear/rebind, no writes");
    }finally{live.SetValue(null,null,null);}
    Read(a);Read(b);Read(c);
  }
}