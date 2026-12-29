using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Library;

namespace YiGuFormations
{
    public sealed class PlanLineVM:ViewModel
    {
        private readonly Action select,other,browse;
        [DataSourceProperty] public string CountText {get;private set;}
        [DataSourceProperty] public bool CanBrowse {get{return browse!=null;}}
        [DataSourceProperty] public bool IsExact {get{return browse==null;}}
        [DataSourceProperty] public bool Five {get;private set;}
        public void ExecuteBrowse(){if(browse!=null)browse();}
        [DataSourceProperty] public string Title {get;private set;}
        [DataSourceProperty] public string DetailText {get;private set;}
        [DataSourceProperty] public bool Active {get;private set;}
        [DataSourceProperty] public bool Enabled {get;private set;}
        [DataSourceProperty] public bool Leader {get;private set;}
        [DataSourceProperty] public bool Member {get;private set;}
        internal PlanLineVM(string title,string text,bool active,Action select,bool enabled=true,Action other=null,bool lead=false,bool member=false,string count="",Action browse=null,bool five=false)
        {
            Title=title;DetailText=text;Active=active;this.select=select;Enabled=enabled;
            this.other=other;Leader=lead;Member=member;this.browse=browse;CountText=count;Five=five&&enabled;
        }
        public void ExecutePick(){if(Enabled&&select!=null)select();}
        public void ExecuteMember(){if(Enabled&&other!=null)other();}
    }

    public sealed partial class PlanVM:TroopPickerVM
    {
        private const int Rows=7;
        private readonly BattleOrders battle;
        private readonly PlanStore store;
        private readonly bool deploying;
        private readonly Action<bool> finish;
        private readonly List<Soldier> pool;
        private readonly List<Officer> people;
        private readonly Lineup live;
        internal Lineup Draft;
        private Detail selected;
        private List<Assignment> assignments;
        private int teamPage,peoplePage,slot;
        private int teamLast,peopleLast;
        private string heroSearch="",amount="",squadId="",note="",ask="";
        private bool finished;
        internal bool ClearPending;
        internal int Slot {get{return slot;}}
        [DataSourceProperty] public MBBindingList<PlanLineVM> Units {get;private set;}
        [DataSourceProperty] public MBBindingList<PlanLineVM> Types {get;private set;}
        [DataSourceProperty] public MBBindingList<PlanLineVM> People {get;private set;}
        [DataSourceProperty] public string Caption {get{return deploying?"部署扩展队":"调整扩展队";}}
        [DataSourceProperty] public string SlotText {get{return "预设 "+slot+(store.Exists(slot)?"   已保存":"   空位");}}
        [DataSourceProperty] public string Status {get{return note;}}
        [DataSourceProperty] public string TeamPage {get{return (teamPage+1)+" / "+(teamLast+1);}}
        [DataSourceProperty] public string PeoplePage {get{return (peoplePage+1)+" / "+(peopleLast+1);}}
        [DataSourceProperty] public bool Editable {get{return selected!=null&&!selected.Existing;}}
        [DataSourceProperty] public bool InDeployment {get{return deploying;}}
        [DataSourceProperty] public string Position {get{return "开战站位    "+(selected==null?"原地":selected.Position);}}
        [DataSourceProperty] public string RoleText
        {
            get
            {
                if(selected==null)return "请先选队";
                return "队长  "+(selected.Captain==null?"未指派":selected.Captain.Name)+"      随队英雄  "+selected.Escorts.Count+" 人";
            }
        }
        [DataSourceProperty] public string ActionText {get{return deploying?"确认部署":"应用到本场";}}
        [DataSourceProperty] public string Summary {get;private set;}
        [DataSourceProperty] public string Context {get;private set;}
        [DataSourceProperty] public bool CanCount {get{return Editable&&!selected.Mixed&&selected.Pins.Count==0;}}
        [DataSourceProperty] public bool CanInspect {get{return selected!=null;}}
        [DataSourceProperty] public string HeroSearch
        {
            get{return heroSearch;}
            set{if(heroSearch==(value??""))return;heroSearch=value??"";Raise("HeroSearch");peoplePage=0;ShowHeroes();}
        }
        private static int Positive(string value)
        {
            int n;
            return Int32.TryParse(value.Trim().Normalize(System.Text.NormalizationForm.FormKC),
                System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out n) && n>0?n:0;
        }
        [DataSourceProperty] public string Amount
        {
            get{return amount;}
            set
            {
                if(!CanCount||amount==(value??""))return;
                amount=value??"";selected.Count=Positive(amount);
                Raise("Amount");Recount();
            }
        }
        [DataSourceProperty] public string Number
        {
            get{return squadId;}
            set
            {
                if(!Editable||squadId==(value??""))return;
                squadId=value??"";int n=Positive(squadId);selected.Number=n>=9?n:0;
                Raise("Number");Recount();ShowHeroes();
            }
        }
        internal PlanVM(BattleOrders battle,bool deploying,Lineup before,PlanStore store,int slot,Action<bool> close)
        {
            this.battle=battle;this.deploying=deploying;this.store=store;this.slot=slot;finish=close;
            pool=battle.PlanPool(deploying);people=battle.Officers(deploying);
            live=deploying?new Lineup():battle.Snapshot();
            Draft=(before??live).Copy();
            Units=new MBBindingList<PlanLineVM>();Types=new MBBindingList<PlanLineVM>();People=new MBBindingList<PlanLineVM>();
            Members=new MBBindingList<PlanLineVM>();Recruits=new MBBindingList<PlanLineVM>();
            SetPool(pool,Divide.Role);
            if(Draft.Rows.Count==0)ExecuteAdd();else Choose(Draft.Rows.First());
        }
        private void Raise(string property){OnPropertyChanged(property);}
        private void Message(string value){note=value;Raise("Status");}
        private bool Confirm(string key,string question)
        {
            if(ask==key){ask="";return true;}
            ask=key;Message(question);return false;
        }
        private void Choose(Detail d)
        {
            selected=d;
            Raise("CrewButton");
            if(d!=null)teamPage=Draft.Rows.IndexOf(d)/Rows;
            amount=d==null||d.Count==0?"":d.Count.ToString();
            squadId=d==null?"":d.Number.ToString();
            Raise("Amount");Raise("Number");Raise("Editable");Raise("CanCount");Raise("CanInspect");Raise("Position");
            Recount();ShowHeroes();
        }
        private void Recount()
        {
            ask="";
            assignments=battle.Preview(Draft,pool,people);
            int ordinary=assignments.Sum(x=>x.Row.Existing?x.Row.Count:x.Troops.Count);
            int missing=assignments.Sum(x=>x.Missing);
            Summary=Draft.Rows.Count+" 队    普通兵 "+ordinary+" 人    武将 "+assignments.Where(x=>x.Available).Sum(x=>x.Heroes.Count)+" 人";
            var cur=assignments.FirstOrDefault(x=>x.Row==selected);
            Context=cur==null?"请新增一队":selected.Existing?"现役队伍可调整武将，兵力请使用 Ctrl + M":
                selected.Ready?selected.TypeLabel+"    可编入 "+cur.Troops.Count+" / "+selected.Count+" 人":"请选兵种，输入正整数人数和不重复的队号";
            Raise("Summary");Raise("Context");Raise("RoleText");ShowTeams();DrawChoices();
            string unavailable=String.Join("、",assignments.SelectMany(x=>x.Row.Heroes.Where(h=>!x.Heroes.Any(o=>o.Identity.Same(h)))).Select(h=>h.Name).Take(4));
            if(!Draft.IsValid())Message("选择兵种或点「查看队员」逐人编入，队号从 9 开始。");
            else if(Short())Message("缺兵按实有人数编入，空队跳过。"+(missing>0?"武将不可用  "+unavailable:"先分配列表靠前的队伍。"));
            else if(selected!=null&&selected.Pins.Count>0)Message("本队已点名，增减请点「查看队员」。点名限本场，预设只保存兵种和人数。");
            else Message(deploying?"点确认部署，再按原版开始战斗。开战时执行，临时变动会重新核对。":"只影响本场战斗。保存预设后，下次部署可直接读取。");
        }
        private bool Short(){return assignments.Any(x=>!x.Available||x.Missing>0||(!x.Row.Existing&&x.Row.Count>x.Troops.Count));}
        private static int Last(int count){return Math.Max(0,(count-1)/Rows);}
        private void ShowTeams()
        {
            Units.Clear();teamLast=Last(assignments.Count);teamPage=Math.Min(teamLast,Math.Max(0,teamPage));
            foreach(var a in assignments.Skip(Rows*teamPage).Take(Rows))
            {
                var d=a.Row;
                string num=d.Number<9?"?":d.Number.ToString();
                string count=d.Existing?d.Count.ToString():a.Troops.Count+"/"+d.Count;
                string status=d.Existing?"在场":!a.Available?"待补兵":a.Missing>0?"缺武将":d.Position;
                Units.Add(new PlanLineVM("第 "+num+" 队    "+d.TypeLabel,
                    count+" 人    "+(d.Captain==null?"无队长":d.Captain.Name)+"    英雄 "+d.Escorts.Count+"    "+status,d==selected,()=>Choose(d)));
            }
            Raise("TeamPage");
        }
        internal override void DrawChoices()
        {
            if(assignments==null)return;
            Types.Clear();
            var used=new HashSet<TaleWorlds.MountAndBlade.Agent>(assignments.Where(a=>a.Row!=selected)
                .SelectMany(a=>a.Troops).Select(t=>t.Unit));
            foreach(var f in Choices)
            {
                var item=f;
                bool picked=selected!=null&&selected.SameRule(f)&&selected.Pins.Count==0;
                int free=pool.Count(x=>item.Matches(x)&&!used.Contains(x.Unit));
                Types.Add(new PlanLineVM(f.Label,f.Hint,picked,()=>{
                    if(!Editable||free==0)return;
                    if(picked&&selected.Count>0)return;
                    if(!CanCount&&!Confirm("replace:"+item.Label+":"+item.TroopId,
                        "再次点此项将替换本队名单。若要增减原队员，请用「查看队员」。"))return;
                    selected.Pick(item,free);Choose(selected);
                },Editable&&free>0,null,false,false,free+" 人",f.TroopId!=null?null:(Action)(()=>Browse(item))));
            }
        }
        private void ShowHeroes()
        {
            People.Clear();
            var options=people.Where(p=>p.Identity.Name.IndexOf(heroSearch.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToList();
            peopleLast=Last(options.Count);peoplePage=Math.Min(peopleLast,Math.Max(0,peoplePage));
            foreach(var o in options.Skip(Rows*peoplePage).Take(Rows))
            {
                var h=o.Identity;
                var assigned=Draft.Rows.FirstOrDefault(d=>d.Heroes.Any(i=>i.Same(h)));
                bool captain=assigned!=null&&h.Same(assigned.Captain);
                string duty=o.Locked?"原队任职或暂不可调":assigned==null?(o.Source==0?"部署中待分配":"来自第 "+o.Source+" 队"):
                    "第 "+assigned.Number+" 队"+(captain?"队长":"随队英雄");
                bool here=selected!=null&&assigned==selected;
                People.Add(new PlanLineVM(h.Name,duty,here,()=>Appoint(h,true),!o.Locked&&selected!=null,
                    ()=>Appoint(h,false),here&&captain,here&&!captain));
            }
            Raise("PeoplePage");
        }
        private void Appoint(HeroChoice h,bool captain)
        {
            if(selected==null)return;
            Draft.Appoint(selected,h,captain);Recount();ShowHeroes();
        }
        public void ExecuteAdd()
        {
            var empty=Draft.Rows.FirstOrDefault(d=>!d.Ready);
            if(empty!=null){Choose(empty);Message("请先完成这一队或移除草稿。");return;}
            var d0=new Detail{Number=Draft.NextNumber()};Draft.Rows.Add(d0);Choose(d0);
        }
        public void ExecuteDelete()
        {
            if(!Editable)return;int at=Draft.Rows.IndexOf(selected);Draft.Rows.RemoveAt(at);
            Choose(Draft.Rows.Count==0?null:Draft.Rows[Math.Min(at,Draft.Rows.Count-1)]);
        }
        public void ExecutePosition()
        {
            if(!Editable)return;
            selected.Position=Detail.Positions[(Array.IndexOf(Detail.Positions,selected.Position)+1)%Detail.Positions.Length];
            Raise("Position");Recount();
        }
        public void ExecuteClearHeroes()
        {
            if(selected==null)return;selected.Captain=null;selected.Escorts.Clear();Recount();ShowHeroes();
        }
        public void ExecuteMinus(){if(CanCount)Amount=Math.Max(1,selected.Count-1).ToString();}
        public void ExecutePlus(){if(CanCount&&selected.Count<Int32.MaxValue)Amount=(selected.Count+1).ToString();}
        public void ExecuteTeamBack(){teamPage--;ShowTeams();}
        public void ExecuteTeamNext(){teamPage++;ShowTeams();}
        public void ExecutePeopleBack(){peoplePage--;ShowHeroes();}
        public void ExecutePeopleNext(){peoplePage++;ShowHeroes();}
        private void SlotChange(int step){slot=(slot-1+step+PlanStore.Slots)%PlanStore.Slots+1;ask="";Raise("SlotText");Message("读取后先预览，确认前不会调兵。");}
        public void ExecuteSlotNext(){SlotChange(1);}
        public void ExecuteSlotBack(){SlotChange(-1);}
        public void ExecuteSave()
        {
            if(finished)return;
            if(!Draft.IsValid()){Message("有未完成的队伍或重复队号，请检查后再保存。");return;}
            try
            {
                bool exists=store.Exists(slot);
                if(exists&&!Confirm("overwrite","该位置已有预设。再次点击保存覆盖预设 "+slot+"，切换位置可保留原文件。"))return;
                store.Save(slot,Draft,exists);ask="";Raise("SlotText");Message("预设 "+slot+" 已保存，共 "+Draft.Rows.Count+" 队。"+
                    (Draft.Rows.Any(d=>d.Pins.Count!=0)?"已保留兵种和人数，个人点名仅限本场。":"")+
                    (Draft.Rows.Any(d=>d.Count==0)?"只剩武将的队伍按建队时的兵数保存。":""));
            }catch(Exception e){Message("保存失败，原预设保留。"+e.GetType().Name);}
        }
        public void ExecuteLoad()
        {
            if(finished)return;
            if(!store.Exists(slot)){Message("这个位置没有预设。");return;}
            try
            {
                var loaded=store.Load(slot);
                foreach(var d in live.Rows)
                {
                    var row=loaded.Rows.FirstOrDefault(x=>x.Number==d.Number);
                    if(row==null){loaded.Rows.Add(d.Copy());continue;}
                    if(!row.SameRule(d)){Message("第 "+d.Number+" 队已在场且兵种不同，未载入。请先用 Ctrl + N 归队。");return;}
                    row.UseLive(d);
                }
                if(!loaded.IsValid()){Message("与现有武将分配冲突，未载入。");return;}
                Draft=loaded;heroSearch="";SetPool(pool,Divide.Role);Raise("HeroSearch");
                teamPage=peoplePage=0;Choose(Draft.Rows[0]);
                if(!Short())Message("已读取预设 "+slot+"。"+(live.Rows.Count>0?"现役队保留人数及位置，只更新武将。":"确认后生效。"));
            }catch(Exception e){Message("读取失败，保留当前方案。"+e.GetType().Name);}
        }
        public void ExecuteAccept()
        {
            if(finished)return;
            if(!Draft.IsValid()){Message("请检查兵种、人数和队号。队号从 9 开始，不能重复。");return;}
            if(!assignments.Any(a=>a.Available)){Message("没有能编成的队伍，请重新选兵。");return;}
            if(Short()&&!Confirm("short","兵力或武将不足。再次确认将按实际人数分队，跳过空队和缺席武将。"))return;
            finished=true;finish(true);
        }
        public void ExecuteUndo()
        {
            if(!deploying||finished)return;ClearPending=true;finished=true;finish(true);
        }
        public void ExecuteCancel(){if(!finished){finished=true;finish(false);}}
        internal void Wheel(float x,float y,bool down)
        {
            if(y<145||y>825)return;int step=down?1:-1;
            if(crewOpen)
            {
                if(x<860){if(down)ExecuteMemberNext();else ExecuteMemberBack();}
                else if(down)ExecuteRecruitNext();else ExecuteRecruitBack();
                return;
            }
            if(x<519){teamPage+=step;ShowTeams();}
            else if(x<1091){if(down)ExecuteTypeNext();else ExecuteTypeBack();}
            else {peoplePage+=step;ShowHeroes();}
        }
    }
}
