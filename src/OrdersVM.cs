using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TaleWorlds.MountAndBlade;
using TaleWorlds.Library;

namespace YiGuFormations
{
    public sealed class OrderRowVM: ViewModel
    {
        readonly Action<OrderRowVM> choose;
        internal readonly object Value;
        bool active,focused;
        [DataSourceProperty] public int Number {get;private set;}
        [DataSourceProperty] public string Title {get;private set;}
        [DataSourceProperty] public string Detail {get;private set;}
        [DataSourceProperty] public string Count {get;private set;}
        [DataSourceProperty] public string Key {get;private set;}
        [DataSourceProperty] public string Art {get;private set;}
        [DataSourceProperty] public string Mark {get;private set;}
        [DataSourceProperty] public bool ShowMark {get{return Art.Length==0;}}
        [DataSourceProperty] public bool Enabled {get;private set;}
        [DataSourceProperty] public bool Locked {get{return !Enabled;}}
        [DataSourceProperty] public bool Active
        {
            get{return active;}
            internal set{if(active!=value){active=value;OnPropertyChangedWithValue(value,"Active");}}
        }
        [DataSourceProperty] public bool Focused
        {
            get{return focused;}
            internal set{if(focused!=value){focused=value;OnPropertyChangedWithValue(value,"Focused");}}
        }
        internal OrderRowVM(int n,string title,string detail,string count,object value,Action<OrderRowVM> action,
            bool enabled=true,string key="",string art="",string mark="")
        {
            Number=n;Title=title;Detail=detail;Count=count;Value=value;choose=action;
            Enabled=enabled;Key=key;Art=art??"";Mark=mark;
        }
        public void ExecuteChoose(){if(Enabled)choose(this);}
    }

    public sealed partial class OrdersVM: ViewModel
    {
        readonly BattleOrders battle;
        readonly Func<string,string> portrait;
        readonly Action<bool> end;
        readonly Dictionary<string,string> cache=new Dictionary<string,string>();
        readonly List<OrderRowVM> sourceRows=new List<OrderRowVM>();
        readonly List<Squad> active;
        readonly HashSet<Squad> selection=new HashSet<Squad>();
        List<Filter> filters=new List<Filter>(),visible=new List<Filter>();
        List<Soldier> roster;
        List<Squad> results;
        Formation source,native;
        Filter chosen;
        const int PageSize=7;
        int sourcePage,troopPage,orderPage;
        string query="",amount="",number="";
        bool command,merge,extra,types,finished,combo;
        internal Action<FormationMenu> Apply {get;private set;}
        internal int[] SelectedNumbers {get{return selection.Select(s=>s.Number).OrderBy(i=>i).ToArray();}}
        [DataSourceProperty] public MBBindingList<OrderRowVM> Sources {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> Troops {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> Targets {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> TopSlots {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> BottomSlots {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> Squads {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> Commands {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> First {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> Second {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> Third {get;private set;}
        [DataSourceProperty] public MBBindingList<OrderRowVM> Fourth {get;private set;}
        [DataSourceProperty] public bool IsSplit {get{return !command;}}
        [DataSourceProperty] public bool IsOrders {get{return command;}}
        [DataSourceProperty] public bool IsMerge {get{return command && merge;}}
        [DataSourceProperty] public bool IsGrid {get{return command&&!merge;}}
        [DataSourceProperty] public string Banner {get{return "扩展队 "+active.Count+" 支   ·   "+active.Sum(s=>s.Form.CountOfUnits)+" 人";}}
        [DataSourceProperty] public string SearchHint {get{return command?"按队号或兵种查找":"查找兵种或分类";}}
        [DataSourceProperty] public string SearchText
        {
            get{return query;}
            set
            {
                string v=value??"";if(v==query||finished)return;query=v;
                OnPropertyChangedWithValue(query,"SearchText");
                if(command)ShowSquads(0);else ShowTroops(0);
            }
        }
        [DataSourceProperty] public string Amount
        {
            get{return amount;}
            set{if(amount==(value??""))return;amount=value??"";OnPropertyChangedWithValue(amount,"Amount");Review();}
        }
        [DataSourceProperty] public string ExtraNumber
        {
            get{return number;}
            set{if(number==(value??""))return;number=value??"";OnPropertyChangedWithValue(number,"ExtraNumber");if(!command)ExecuteExtra();}
        }
        [DataSourceProperty] public string PageText
        {
            get{return command?Page(orderPage,results.Count,8):Page(troopPage,visible.Count,PageSize);}
        }
        [DataSourceProperty] public string SourcePage {get{return Page(sourcePage,sourceRows.Count,PageSize);}}
        [DataSourceProperty] public bool NoTroops {get{return Troops.Count==0;}}
        [DataSourceProperty] public bool NoSquads {get{return Squads.Count==0;}}
        [DataSourceProperty] public string SquadHint {get{return active.Count==0?"尚无扩展队。点上方「调兵分队」新建第 9 队。":"未找到队伍，试试清空搜索。";}}
        [DataSourceProperty] public string TroopHint {get{return query.Trim().Length>0?"没有匹配项，试试清空搜索。":"暂无可调兵力，请换一支来源队或收回指挥权。";}}
        [DataSourceProperty] public string FilterLabel {get{return types?"按装备分类":"按具体兵种";}}
        [DataSourceProperty] public string SwitchLabel {get{return types?"看具体兵种":"按装备分类";}}
        [DataSourceProperty] public string TroopCount {get{return "二    "+(types?"装备分类":"选择兵种")+"  "+visible.Count;}}
        [DataSourceProperty] public string ChosenName {get{return chosen==null?"待选兵种":chosen.Label;}}
        [DataSourceProperty] public string Available {get{return "可调 "+Maximum+" 人";}}
        [DataSourceProperty] public bool IsExtra {get{return extra;}}
        [DataSourceProperty] public bool CanExtend {get{return allowExtra;}}
        [DataSourceProperty] public string ReviewLine {get{int n,id;return Validate(out n,out id);}}
        [DataSourceProperty] public bool CanSubmit
        {
            get{int n,id;Validate(out n,out id);return !finished && n>0 && id>0;}
        }
        [DataSourceProperty] public string Footer
        {
            get{return tip.Length>0?tip:command?"1–8 选本页队伍     ·     0 全选扩展队     ·     退格清除     ·     滚轮翻页     ·     T 组合军令     ·     Esc 关闭":
                   "滚轮分栏翻页     ·     点击人数可直接输入     ·     原版队用数字键指挥，扩展队用 Ctrl + N     ·     Esc 关闭";}
        }
        private string tip="";
        private bool allowExtra;
        private int Maximum {get{return chosen==null?0:chosen.Available;}}
        private static int Last(int count,int size){return Math.Max(0,(count-1)/size);}
        private static string Page(int index,int count,int size){return (index+1)+" / "+(Last(count,size)+1);}
        private static bool Has(string text,string part){return text!=null&&text.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0;}
        private string Art(string id)
        {
            if(portrait==null||String.IsNullOrEmpty(id))return "";
            string image;
            if(!cache.TryGetValue(id,out image))cache[id]=image=portrait(id)??"";
            return image;
        }
        private static MBBindingList<OrderRowVM> Rows(){return new MBBindingList<OrderRowVM>();}
        internal OrdersVM(BattleOrders orders,bool openOrders,int[] previous,Action<bool> close,Func<string,string> picture)
        {
            battle=orders;end=close;portrait=picture;
            Sources=Rows();Troops=Rows();Targets=Rows();TopSlots=Rows();BottomSlots=Rows();
            Squads=Rows();Commands=Rows();First=Rows();Second=Rows();Third=Rows();Fourth=Rows();
            active=battle.ActiveSquads();results=active;
            if(previous!=null)foreach(var s in active)if(previous.Contains(s.Number)&&battle.CanOrder(s))selection.Add(s);
            allowExtra=battle.LayoutOK();
            number=battle.NextNumber().ToString();
            SetupCommands();
            if(openOrders)ExecuteOrders();else ExecuteSplit();
        }
        private void Notify(params string[] names){foreach(string n in names)OnPropertyChanged(n);}
        private void Hint(string s){tip=s;Notify("Footer");}
        private void ChangeMode(bool orders,bool returning)
        {
            command=orders;merge=returning;tip="";query="";
            Notify("IsSplit","IsOrders","IsMerge","IsGrid","SearchHint","SearchText","Footer");
            ResetFocus();
        }
        public void ExecuteResetSearch(){SearchText="";}
        public void ExecuteSplit()
        {
            if(combo)ExecuteCombo();
            ChangeMode(false,false);
            if(roster==null)
            {
                roster=battle.ReadRoster();
                var defaults=battle.InScope(roster,null);
                sourceRows.Add(new OrderRowVM(0,"未分队兵力","跳过已单独分出的队伍",defaults.Count+" 人",null,
                    ChooseSource,defaults.Count>0,"","","全"));
                foreach(var g in roster.GroupBy(s=>s.Source).OrderBy(g=>g.First().GroupNumber))
                {
                    var n=g.First().GroupNumber;
                    var main=g.GroupBy(s=>s.Name).OrderByDescending(v=>v.Count()).First();
                    sourceRows.Add(new OrderRowVM(n,"第 "+n+" 队",main.Key+(main.Count()<g.Count()?" 等":""),
                        g.Count()+" 人",g.Key,ChooseSource,true,"","",n>8?"扩":battle.IsSeparate(g.Key)?"分":"原"));
                }
                if(defaults.Count==0 && sourceRows.Count>1)source=(Formation)sourceRows[1].Value;
            }
            ShowSources(sourcePage);
            ReadTypes();
            ShowTargets();
        }
        private void ShowSources(int page)
        {
            sourcePage=Math.Max(0,Math.Min(Last(sourceRows.Count,PageSize),page));
            Sources.Clear();
            foreach(var r in sourceRows.Skip(sourcePage*PageSize).Take(PageSize))
            {r.Active=r.Enabled&&r.Value==source;Sources.Add(r);}
            Notify("SourcePage");
        }
        public void ExecuteSourceBack(){ShowSources(sourcePage-1);}
        public void ExecuteSourceNext(){ShowSources(sourcePage+1);}
        private void ChooseSource(OrderRowVM row)
        {
            source=(Formation)row.Value;
            foreach(var r in Sources)r.Active=r==row;
            ReadTypes();
        }
        private void ReadTypes()
        {
            filters=Filter.Build(battle.InScope(roster,source));
            ShowTroops(0);
        }
        public void ExecuteTypes()
        {
            types=!types;query="";Notify("SwitchLabel","SearchText");
            ShowTroops(0);
        }
        private void ShowTroops(int index)
        {
            var q=query.Trim();
            visible=filters.Where(f=>(types==(f.TroopId==null))&&(Has(f.Label,q)||Has(f.TroopId,q))).ToList();
            troopPage=Math.Max(0,Math.Min(index,Last(visible.Count,PageSize)));
            Troops.Clear();
            foreach(var f in visible.Skip(troopPage*PageSize).Take(PageSize))
            {
                var first=f.Label.Substring(0,1);
                var hint=f.Hint.Split('\n')[0];
                if(hint.Length>23)hint=hint.Substring(0,22)+"…";
                Troops.Add(new OrderRowVM(0,f.Label,hint,f.Available+" 人",f,ChooseTroop,true,"",Art(f.TroopId),first));
            }
            ChooseTroop(Troops.FirstOrDefault());
            Notify("TroopCount","PageText","NoTroops","TroopHint");
        }
        private void ChooseTroop(OrderRowVM row)
        {
            foreach(var r in Troops)r.Active=r==row;
            chosen=row==null?null:(Filter)row.Value;
            Amount=chosen==null?"":Maximum.ToString();
            Notify("ChosenName","Available");Review();
        }
        private void ShowTargets()
        {
            var available=merge?battle.ReturnTargets():battle.EmptySlots();
            native=merge?null:available.FirstOrDefault();
            extra=!merge&&native==null&&allowExtra;
            Targets.Clear();TopSlots.Clear();BottomSlots.Clear();
            for(int i=1;i<=8;i++)
            {
                var f=battle.Native(i);
                bool ok=f!=null&&available.Contains(f);
                string details=f==null?"不可用":f.CountOfUnits>0?f.CountOfUnits+" 人":ok?"空位":"保留";
                var r=new OrderRowVM(i,"第 "+i+" 队",details,"",f,ChooseTarget,ok);
                Targets.Add(r);(i<=4?TopSlots:BottomSlots).Add(r);
            }
            Review();
        }
        private void ChooseTarget(OrderRowVM r){native=(Formation)r.Value;extra=false;Review();}
        public void ExecuteExtra(){if(!command&&allowExtra){native=null;extra=true;Review();}}
        private void Review()
        {
            foreach(var r in Targets)r.Active=native!=null&&r.Value==native;
            Notify("IsExtra","ReviewLine","CanSubmit");
        }
        public void ExecuteHalf(){if(Maximum>0)Amount=(Maximum/2+Maximum%2).ToString();}
        public void ExecuteAll(){if(Maximum>0)Amount=Maximum.ToString();}
        private void Step(int delta)
        {
            if(Maximum<=0)return;
            int n;if(!Filter.ParseCount(amount,Maximum,out n))n=0;
            Amount=Math.Max(1,Math.Min(Maximum,n+delta)).ToString();
        }
        public void ExecuteLess(){Step(-1);}
        public void ExecuteMore(){Step(1);}
        public void ExecuteLessTen(){Step(-10);}
        public void ExecuteMoreTen(){Step(10);}
        private string Validate(out int n,out int id)
        {
            id=0;n=0;
            if(command)
            {
                if(!merge||selection.Count==0)return "请先选择扩展队";
                if(native==null)return "请选择一支原版队";
                n=selection.Sum(x=>x.Form.CountOfUnits);id=native.Index+1;
                return "第 "+id+" 队    "+native.CountOfUnits+" 人  →  "+(native.CountOfUnits+n)+" 人";
            }
            if(chosen==null)return "请先选择兵种";
            if(!Filter.ParseCount(amount,Maximum,out n))return "请输入 1 至 "+Maximum+" 之间的人数";
            if(extra)
            {
                int k;
                if(!Int32.TryParse(number.Trim().Normalize(NormalizationForm.FormKC),NumberStyles.None,
                    CultureInfo.InvariantCulture,out k)||!allowExtra||!battle.Available(k))
                    return "请输入未占用的扩展队号，从 9 开始";
                id=k;
            }
            else if(native!=null)id=native.Index+1;
            else return "请选择空位或新建扩展队";
            return "调出 "+n+" 人    →    第 "+id+" 队    ·    余 "+(Maximum-n)+" 人";
        }
        public void ExecuteNext()
        {
            if(command){if(orderPage<Last(results.Count,8))ShowSquads(orderPage+1);}
            else if(troopPage<Last(visible.Count,PageSize))ShowTroops(troopPage+1);
        }
        public void ExecutePrevious()
        {
            if(command){if(orderPage>0)ShowSquads(orderPage-1);}
            else if(troopPage>0)ShowTroops(troopPage-1);
        }
        public void ExecuteClose(){if(!finished){finished=true;end(false);}}
        private void Send(Action<FormationMenu> request)
        {
            if(finished)return;
            finished=true;Apply=request;end(true);
        }
        public void ExecuteClassic()
        {
            bool orders=command;
            Send(menu=>menu.ClassicPanel(orders));
        }
        public void ExecuteSubmit()
        {
            int n,id;
            if(!CanSubmit)return;
            Validate(out n,out id);
            var f=native;
            if(command)
            {
                var units=selection.ToList();
                Send(menu=>menu.CommandPanel(units,new string[0],f));
            }
            else
            {
                var start=source;var filter=chosen;
                Send(menu=>menu.SplitPanel(start,filter,n,f,id));
            }
        }
    }
}
