// Managed exercise of the shipped XML with Gauntlet's actual widget factory.
// No display, native renderer, game state or OS keyboard needed.
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using TaleWorlds.Library;
using TaleWorlds.GauntletUI;
using TaleWorlds.GauntletUI.Data;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.GauntletUI.PrefabSystem;
using TaleWorlds.TwoDimension;
using TaleWorlds.InputSystem;
using System.Collections;
using System.Runtime.Serialization;
using Agent=TaleWorlds.MountAndBlade.Agent;
using Team=TaleWorlds.MountAndBlade.Team;

internal class MovieCheck
{
    static int width,height;
    sealed class VirtualDevice:RealProxy
    {
        internal VirtualDevice(Type t):base(t){}
        internal static T New<T>(){return (T)new VirtualDevice(typeof(T)).GetTransparentProxy();}
        public override IMessage Invoke(IMessage message)
        {
            var call=(IMethodCallMessage)message;
            var func=(MethodInfo)call.MethodBase;
            Type t=func.ReturnType;
            object result=t==typeof(void)||!t.IsValueType?null:Activator.CreateInstance(t);
            switch(func.Name)
            {
                case "get_Width":result=(float)width;break;
                case "get_ReferenceWidth":result=1920f;break;
                case "get_Height":result=(float)height;break;
                case "get_ReferenceHeight":result=1080f;break;
                case "get_ApplicationTime":result=1f;break;
                case "get_IsValid":case "IsLoaded":result=true;break;
            }
            return new ReturnMessage(result,call.Args,call.ArgCount,call.LogicalCallContext,call);
        }
    }
    static int Main(string[] args)
    {
        string bin=Path.Combine(args[0],"bin","Win64_Shipping_Client");
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            string file=new AssemblyName(e.Name).Name+".dll";
            foreach(var path in new[]{bin,Path.Combine(args[0],"Modules","Native","bin","Win64_Shipping_Client"),args[2]})
                if(File.Exists(Path.Combine(path,file)))return Assembly.LoadFrom(Path.Combine(path,file));
            return null;
        };
        try{width=Int32.Parse(args[3]);height=Int32.Parse(args[4]);Run(args[0],args[1],bin);return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static IEnumerable<Widget> Visible(Widget parent)
    {
        if(!parent.IsVisible)yield break;
        yield return parent;
        foreach(var child in parent.Children)foreach(var nested in Visible(child))yield return nested;
    }
    static void Expect(bool result,string action)
    {
        if(!result)throw new InvalidDataException("Movie check: "+action);
    }
    static void Click(Widget root,string label,Widget column=null)
    {
        var buttons=Visible(root).OfType<ButtonWidget>().Where(b=>!b.IsDisabled && Visible(b).OfType<TextWidget>().Any(t=>t.Text==label)).ToArray();
        if(column!=null)buttons=buttons.Where(b=>b.GlobalPosition.X+b.Size.X*.5f>=column.GlobalPosition.X&&
            b.GlobalPosition.X+b.Size.X*.5f<column.GlobalPosition.X+column.Size.X).ToArray();
        if(buttons.Length!=1)throw new InvalidOperationException("Button "+label+" count "+buttons.Length);
        var target=buttons[0];
        Expect(target.Size.X>0&&target.Size.Y>0&&target.GlobalPosition.X>=-.1f&&target.GlobalPosition.Y>=-.1f&&
            target.GlobalPosition.X+target.Size.X<=width+.1f&&target.GlobalPosition.Y+target.Size.Y<=height+.1f,
            "button bounds "+label+" at "+target.GlobalPosition+" size "+target.Size);
        typeof(ButtonWidget).GetMethod("HandleClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,null);
    }
    static void Run(string game,string module,string bin)
    {
        var depot=new ResourceDepot();
        depot.AddLocation(game+"\\","GUI\\GauntletUI\\");
        foreach(var path in new[]{game+"\\Modules\\Native",game+"\\Modules\\SandBox",game+"\\Modules\\YiGuThreeKingdoms",module})
            depot.AddLocation(path+"\\","GUI\\");
        depot.CollectResources();
        var sprites=new SpriteData("SpriteData");
        sprites.Load(depot);
        var fonts=new FontFactory(depot);
        fonts.LoadAllFonts(sprites);fonts.OnLanguageChange("简体中文");
        var brushes=new BrushFactory(depot,"Brushes",sprites,fonts);
        brushes.Initialize();
        var devices=new TwoDimensionContext(VirtualDevice.New<ITwoDimensionPlatform>(),VirtualDevice.New<ITwoDimensionResourceContext>(),depot);
        var names=new List<string>{"TaleWorlds.GauntletUI.dll","TaleWorlds.GauntletUI.ExtraWidgets.dll","TaleWorlds.MountAndBlade.GauntletUI.Widgets.dll"};
        foreach(var name in names)Assembly.LoadFrom(Path.Combine(bin,name));
        WidgetInfo.Refresh();
        TaleWorlds.GauntletUI.GamepadNavigation.GauntletGamepadNavigationManager.Initialize();
        var ui=new UIContext(devices,VirtualDevice.New<IInputContext>(),sprites,fonts,brushes);
        ui.Initialize();
        var factory=new WidgetFactory(depot,"Prefabs");
        factory.PrefabExtensionContext.AddExtension(new PrefabDatabindingExtension());
        factory.Initialize(names);
        var mod=Assembly.LoadFrom(Path.Combine(module,"bin","Win64_Shipping_Client","YiGuFormations.dll"));
        var api=typeof(Agent).Assembly.GetType("TaleWorlds.MountAndBlade.MBAPI",true);
        var anim=api.GetField("IMBAnimation",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);
        Expect(anim.GetValue(null)==null,"expected offline animation API");
        anim.SetValue(null,new VirtualDevice(anim.FieldType).GetTransparentProxy());
        try
        {
            Test(mod,ui,factory,true);
            Test(mod,ui,factory,false);
        }
        finally{anim.SetValue(null,null);}
    }

    const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static void Set(object obj,string field,object value){obj.GetType().GetField(field,Fields).SetValue(obj,value);}
    static void EmptyList(object obj,string name,int count)
    {
        var field=obj.GetType().GetField(name,Fields);
        var list=(IList)Activator.CreateInstance(field.FieldType);
        for(int i=0;i<count;i++)list.Add(null);
        field.SetValue(obj,list);
    }
    static object Make(Assembly mod,string name,params object[] args)
    {
        return Activator.CreateInstance(mod.GetType("YiGuFormations."+name,true),Fields,null,args,null);
    }

    // Only synthetic teams and soldiers are supplied. Both shipped constructors,
    // the shared picker, its actual row VMs and the XML command handlers run intact.
    static ViewModel Create(Assembly mod,bool plan)
    {
        var team=FormatterServices.GetUninitializedObject(typeof(Team));
        EmptyList(team,"_activeAgents",0);
        EmptyList(team,"_orderControllers",2);
        EmptyList(team,"<FormationsIncludingSpecialAndEmpty>k__BackingField",10);
        var battle=Make(mod,"BattleOrders",team,null);
        Action<bool> close=delegate{};
        var vm=(ViewModel)(plan?Make(mod,"PlanVM",battle,true,null,Make(mod,"PlanStore",AppDomain.CurrentDomain.BaseDirectory),1,close)
                                :Make(mod,"OrdersVM",battle,false,null,close,null));
        var pool=(IList)vm.GetType().GetField(plan?"pool":"roster",Fields).GetValue(vm);
        var soldier=mod.GetType("YiGuFormations.Soldier",true);
        var role=mod.GetType("YiGuFormations.Role",true);
        for(int i=0;i<17;i++)
        {
            var s=FormatterServices.GetUninitializedObject(soldier);
            var cavalry=i<2;
            Set(s,"Unit",FormatterServices.GetUninitializedObject(typeof(Agent)));
            Set(s,"GroupNumber",1);
            Set(s,"Id",cavalry?"horse":"foot"+Math.Min(10,i));
            Set(s,"Name",cavalry?"白马义从":"长枪兵"+Math.Min(10,i));
            Set(s,"Tier",cavalry?7:4);
            Set(s,"CultureId",cavalry?"youzhou":"liangzhou");
            Set(s,"CultureName",cavalry?"幽州":"凉州");
            Set(s,"Roles",Enum.Parse(role,cavalry?"MountedBow":"PolearmInfantry"));
            Set(s,"ServiceNo",i==16?0:i+1);Set(s,"ServiceName",i==16?"":"李虎"+i);Set(s,"ServiceTitle",i==0?"虎牢卫士":"");
            pool.Add(s);
        }
        var picker=vm.GetType().BaseType;
        Expect(picker.Name=="TroopPickerVM","shared base");
        var mode=Enum.Parse(mod.GetType("YiGuFormations.Divide",true),plan?"Role":"Name");
        picker.GetMethod("SetPool",Fields).Invoke(vm,new object[]{pool,mode});
        return vm;
    }
    static void Test(Assembly mod,UIContext ui,WidgetFactory factory,bool plan)
    {
        string page=plan?"YiGuLineup":"YiGuOrders";
        var vm=Create(mod,plan);
        var movie=GauntletMovie.Load(ui,factory,page,vm,true,false);
        Expect(movie!=null&&movie.IsLoaded,page+" load");
        Action tick=()=>{movie.Update();ui.Update(.016f);ui.LateUpdate(.016f);};
        tick();
        var root=movie.RootWidget.FindChild("OrdersBoard",true);
        Expect(root!=null&&root.GlobalPosition.X>=-.1f&&root.GlobalPosition.Y>=-.1f&&
            root.GlobalPosition.X+root.Size.X<=width+.1f&&root.GlobalPosition.Y+root.Size.Y<=height+.1f,page+" bounds");
        var rows=root.FindChild(plan?"TypesRows":"Soldiers",true);
        Expect(rows!=null,page+" rows");
        Func<string,bool> shows=s=>Visible(root).OfType<TextWidget>().Any(t=>t.Text==s);
        Func<string,bool> prop=s=>(bool)vm.GetType().GetProperty(s).GetValue(vm,null);
        Func<string,string> data=s=>(string)vm.GetType().GetProperty(s).GetValue(vm,null);
        Action<string> click=name=>{Click(root,name);tick();};
        try
        {
            click("类别");
            Expect(prop("ByRole")&&shows("长杆步兵")&&shows("弩骑兵")&&rows.ChildCount==9,page+" role");
            click("阶数");
            Expect(prop("ByTier")&&shows("7 阶")&&shows("4 阶"),page+" tier");
            var search=Visible(root).OfType<EditableTextWidget>().Single(t=>t.DefaultSearchText=="查找阶数");
            search.Text="第七阶";tick();
            Expect(prop("HasTroopSearch")&&shows("7 阶")&&!shows("4 阶"),page+" tier search");
            click("细选 〉");
            Expect(prop("InGroup")&&shows("〈 7 阶")&&shows("白马义从"),page+" drill down");
            click("〈 7 阶");
            Expect(prop("AtRoot")&&search.Text=="第七阶",page+" restore parent");
            click("清空");
            Expect(shows("4 阶")&&!prop("HasTroopSearch")&&search.Text==search.DefaultSearchText,page+" clear");
            click("文化");
            Expect(prop("ByCulture")&&shows("幽州")&&shows("凉州"),page+" culture");
            click("名称");
            Expect(prop("ByName")&&prop("TypeNext")&&shows("1 / 2"),page+" name");
            Click(root,"下一页",rows);tick();
            Expect(prop("TypePrev")&&shows("2 / 2"),page+" next");
            Click(root,"上一页",rows);tick();
            Expect(!prop("TypePrev")&&shows("1 / 2"),page+" previous");
            search.Text="不存在";tick();
            Expect(prop("NoTypes")&&shows(data("TypeEmpty")),page+" empty search");
            search.Text="白马";tick();
            Expect(shows("白马义从")&&shows("2 人"),page+" name search");
            click("白马义从");
            Expect(data("Amount")=="2",page+" row choice");
            if(plan)
            {
                click(data("CrewButton"));
                Expect(prop("CrewOpen")&&shows("军籍 0001")&&shows("军籍 0002")&&
                    Visible(root).OfType<TextWidget>().Any(t=>t.Text!=null&&t.Text.Contains("李虎0")&&t.Text.Contains("虎牢卫士")),
                    "crew open");
                var members=root.FindChild("MemberRows",true);
                var recruits=root.FindChild("RecruitRows",true);
                Expect(members!=null&&recruits!=null&&prop("RecruitNext"),"crew columns");
                Click(root,"下一页",recruits);tick();
                Expect(prop("RecruitPrev")&&shows("未入册"),"crew next page");
                Click(root,"上一页",recruits);tick();
                var query=Visible(root).OfType<EditableTextWidget>().Single(t=>t.DefaultSearchText==data("CrewHint"));
                query.Text="虎牢";tick();
                Expect(shows("军籍 0001")&&!shows("军籍 0002"),"crew title search");
                click("移出  〉");
                Expect(prop("CanResetCrew")&&prop("MemberEmpty")&&!prop("RecruitEmpty"),"crew remove");
                click("〈  编入");
                Expect(!prop("CanResetCrew")&&!prop("MemberEmpty")&&prop("RecruitEmpty"),"crew re-add");
                click("清空");
                click("按兵种");
                query.Text="长枪兵10";tick();
                Expect(prop("CrewKinds")&&shows("长枪兵10")&&shows("7 人"),"by kind");
                click("+5");
                Expect(shows("5 人")&&shows("2 人"),"add five");
                click("-5");
                Expect(prop("MemberEmpty")&&shows("7 人"),"remove five");
                click("全编");
                Expect(prop("RecruitEmpty")&&!prop("MemberEmpty"),"add all");
                click("全移");
                Expect(!prop("RecruitEmpty")&&prop("MemberEmpty"),"remove all");
                click("+1");
                Expect(shows("1 人")&&shows("6 人"),"add one");
                click("-1");
                Expect(prop("MemberEmpty")&&shows("7 人"),"remove one");
                click("+1");
                click("撤销名单改动");
                Expect(!prop("CanResetCrew")&&prop("MemberEmpty"),"undo");
                click("按姓名");
                query.Text="0003";tick();
                click("〈  编入");
                click("取消返回");
                Expect(!prop("CrewOpen")&&data("Amount")=="2","cancel list");
                click(data("CrewButton"));
                query.Text="0003";tick();
                click("〈  编入");
                click("确定名单");
                Expect(!prop("CrewOpen")&&data("Amount")=="3","commit mixed list");
                click(data("CrewButton"));
                Expect(shows("军籍 0003")&&data("MemberTotal")=="3 人","reopen mixed list");
                click("取消返回");
            }
            Console.WriteLine("Gauntlet {0} {1}x{2} PASS: shared picker, search, browse, page, pick{3}",page,width,height,plan?", crew":"");
        }
        catch
        {
            Console.Error.WriteLine(page+" visible: "+String.Join(" / ",Visible(root).OfType<TextWidget>().Select(t=>t.Text)));
            throw;
        }
        finally{movie.Release();vm.OnFinalize();}
    }
}
