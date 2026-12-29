using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace YiGuFormations
{
    // Work on the preview's actual soldiers. Neither the draft nor the battle
    // changes until the player confirms the corresponding screen.
    public sealed partial class PlanVM
    {
        private const int CrewPageSize=8;
        private List<Soldier> crewPool=new List<Soldier>();
        private readonly HashSet<Agent> crew=new HashSet<Agent>(), original=new HashSet<Agent>();
        private int insidePage,outsidePage,insideLast,outsideLast;
        private bool crewOpen,byKind;
        private string crewQuery="";
        [DataSourceProperty] public MBBindingList<PlanLineVM> Members {get;private set;}
        [DataSourceProperty] public MBBindingList<PlanLineVM> Recruits {get;private set;}
        [DataSourceProperty] public bool CrewOpen {get{return crewOpen;}}
        [DataSourceProperty] public bool MainPlan {get{return !crewOpen;}}
        [DataSourceProperty] public bool CrewNames {get{return !byKind;}}
        [DataSourceProperty] public bool CrewKinds {get{return byKind;}}
        [DataSourceProperty] public bool CrewFiltered {get{return crewQuery.Length!=0;}}
        [DataSourceProperty] public string CrewQuery
        {
            get{return crewQuery;}
            set{if(!crewOpen||crewQuery==(value??""))return;crewQuery=value??"";ResetCrew();}
        }
        [DataSourceProperty] public string CrewTitle {get{return selected==null?"队员":"第 "+selected.Number+" 队  ·  "+(Editable?"点兵":"现役");}}
        [DataSourceProperty] public string CrewHint {get{return byKind?"查找兵种、文化或阶数":"查找姓名、军籍号、称号或兵种";}}
        [DataSourceProperty] public string CrewFooter
        {
            get
            {
                if(!Editable)return "现役队仅可查看当前可调士兵。调整兵力请使用 Ctrl + M。";
                if(crew.Count==0)return "当前为空队，可在右侧编入士兵。空队需补兵或移除后才能部署。";
                return "点名仅限本场，预设保留兵种和人数。未入册的士兵以本场编号区分。";
            }
        }
        [DataSourceProperty] public string CrewSummary {get;private set;}
        [DataSourceProperty] public string MemberTotal {get;private set;}
        [DataSourceProperty] public string RecruitTotal {get;private set;}
        [DataSourceProperty] public string MemberPage {get{return (insidePage+1)+" / "+(insideLast+1);}}
        [DataSourceProperty] public string RecruitPage {get{return (outsidePage+1)+" / "+(outsideLast+1);}}
        [DataSourceProperty] public bool MemberPrev {get{return insidePage>0;}}
        [DataSourceProperty] public bool MemberNext {get{return insidePage<insideLast;}}
        [DataSourceProperty] public bool RecruitPrev {get{return outsidePage>0;}}
        [DataSourceProperty] public bool RecruitNext {get{return outsidePage<outsideLast;}}
        [DataSourceProperty] public bool MemberEmpty {get{return Members.Count==0;}}
        [DataSourceProperty] public bool RecruitEmpty {get{return Recruits.Count==0;}}
        [DataSourceProperty] public string MemberNote {get{return CrewFiltered?"本队没有匹配的士兵":"尚无队员";}}
        [DataSourceProperty] public string RecruitNote {get{return !Editable?"现役队只可查阅":CrewFiltered?"未找到可编入的士兵":"暂无闲置士兵";}}
        [DataSourceProperty] public bool CanResetCrew {get{return Editable&&!original.SetEquals(crew);}}
        [DataSourceProperty] public string CrewDone {get{return Editable?"确定名单":"返回";}}
        [DataSourceProperty] public string CrewButton {get{return Editable?"查看队员  ·  增减":"查看队员";}}
        private void CrewNotify(params string[] names){foreach(string name in names)Raise(name);}
        public void ExecuteCrew()
        {
            if(crewOpen||finished||selected==null)return;
            if(selected.Number<9||Draft.Rows.Any(x=>x!=selected&&x.Number==selected.Number))
            {Message("请先填写不重复的队号，从 9 开始。");return;}
            var preview=assignments.First(a=>a.Row==selected);
            crew.Clear();original.Clear();
            if(selected.Existing)
            {
                crewPool=battle.ReadRoster().Where(s=>s.GroupNumber==selected.Number).ToList();
                crew.UnionWith(crewPool.Select(s=>s.Unit));
            }
            else
            {
                var occupied=new HashSet<Agent>(assignments.Where(a=>a.Row!=selected).SelectMany(a=>a.Troops).Select(t=>t.Unit));
                foreach(var d in Draft.Rows.Where(x=>x!=selected))occupied.UnionWith(d.Pins.Keys);
                crewPool=pool.Where(s=>!occupied.Contains(s.Unit)).ToList();
                crew.UnionWith(preview.Troops.Select(s=>s.Unit));
            }
            original.UnionWith(crew);
            crewPool=crewPool.OrderBy(t=>t.ServiceNo>0?t.ServiceNo:Int32.MaxValue).ThenBy(t=>t.Unit.Index).ToList();
            byKind=false;crewOpen=true;crewQuery="";ask="";
            ResetCrew();CrewNotify("CrewTitle","CrewOpen","MainPlan","CrewDone");
        }
        public void ExecuteCrewKinds(){ChangeCrewTab(true);}
        public void ExecuteCrewNames(){ChangeCrewTab(false);}
        private void ChangeCrewTab(bool kinds)
        {
            if(!crewOpen||byKind==kinds)return;
            byKind=kinds;crewQuery="";ResetCrew();
        }
        public void ExecuteClearCrew(){CrewQuery="";}
        public void ExecuteRestoreCrew()
        {
            if(!crewOpen||!Editable)return;
            crew.Clear();crew.UnionWith(original);ResetCrew();
        }
        private void ResetCrew()
        {
            insidePage=outsidePage=0;
            CrewNotify("CrewNames","CrewKinds","CrewHint","CrewQuery","CrewFiltered");
            ShowCrew();
        }
        private static string RecordNo(Soldier s)
        {
            return s.ServiceNo>0?"军籍 "+s.ServiceNo.ToString("D4"):"本场 "+s.Unit.Index.ToString("D4");
        }
        private static string PersonalName(Soldier s)
        {
            return s.ServiceNo>0&&!String.IsNullOrWhiteSpace(s.ServiceName)?s.ServiceName:"未入册";
        }
        private bool CrewMatch(Soldier s,string word)
        {
            if(word.Length==0||ContainsWord(s.Name,word)||(byKind&&(ContainsWord(s.CultureName,word)||ContainsWord(Rank(s.Tier),word))))return true;
            return !byKind&&(ContainsWord(PersonalName(s),word)||ContainsWord(s.ServiceTitle,word)||ContainsWord(RecordNo(s),word));
        }
        private void ShowCrew()
        {
            if(!crewOpen)return;
            var current=crewPool.Where(s=>crew.Contains(s.Unit)).ToList();
            var free=crewPool.Where(s=>!crew.Contains(s.Unit)).ToList();
            CrewSummary="本队 "+current.Count+" 人 · "+current.Select(s=>s.Id).Distinct().Count()+" 种兵 · 在册 "+current.Count(s=>s.ServiceNo>0)+" 人";
            MemberTotal=FillCrew(current,true,Members,ref insidePage,out insideLast);
            RecruitTotal=FillCrew(free,false,Recruits,ref outsidePage,out outsideLast);
            CrewNotify("CrewSummary","MemberTotal","RecruitTotal","MemberPage","RecruitPage","MemberPrev",
                "MemberNext","RecruitPrev","RecruitNext","MemberEmpty","RecruitEmpty","MemberNote",
                "RecruitNote","CrewFooter","CanResetCrew");
        }
        private string FillCrew(List<Soldier> soldiers,bool inside,MBBindingList<PlanLineVM> lines,ref int pageNow,out int maxPage)
        {
            lines.Clear();string word=Fold(crewQuery);
            var filtered=soldiers.Where(t=>CrewMatch(t,word)).ToList();
            var groups=byKind?filtered.GroupBy(s=>s.Id).OrderBy(g=>g.First().Name).ThenBy(g=>g.Key,StringComparer.Ordinal)
                .Select(g=>g.ToList()).ToList():filtered.Select(s=>new List<Soldier>{s}).ToList();
            maxPage=Math.Max(0,(groups.Count-1)/CrewPageSize);pageNow=Math.Max(0,Math.Min(pageNow,maxPage));
            foreach(var list in groups.Skip(pageNow*CrewPageSize).Take(CrewPageSize))
            {
                var part=list;var s=part[0];
                string tag=byKind?s.CultureName+"   ·   "+Rank(s.Tier):s.Name+"   ·   "+Rank(s.Tier);
                string title=byKind?s.Name:PersonalName(s);
                if(!byKind&&!String.IsNullOrWhiteSpace(s.ServiceTitle))title+="    "+s.ServiceTitle;
                if(byKind&&groups.Count(g=>g[0].Name==s.Name)>1)tag+="   ·   "+s.Id;
                lines.Add(new PlanLineVM(title,tag,false,()=>MoveCrew(part,inside,1),Editable,
                    ()=>MoveCrew(part,inside,5),byKind,!byKind,byKind?part.Count+" 人":RecordNo(s),
                    byKind?(Action)(()=>MoveCrew(part,inside,part.Count)):null,part.Count>=5));
            }
            return (CrewFiltered?"匹配 "+filtered.Count+" / ":"")+soldiers.Count+" 人";
        }
        private void MoveCrew(List<Soldier> from,bool inside,int count)
        {
            if(!crewOpen||!Editable||finished||from.Count<count)return;
            // Bulk removal starts at the high end of the displayed service numbers.
            foreach(var s in (inside?from.AsEnumerable().Reverse():from).Take(count))
                if(inside)crew.Remove(s.Unit);else crew.Add(s.Unit);
            ShowCrew();
        }
        public void ExecuteMemberBack(){if(MemberPrev){insidePage--;ShowCrew();}}
        public void ExecuteMemberNext(){if(MemberNext){insidePage++;ShowCrew();}}
        public void ExecuteRecruitBack(){if(RecruitPrev){outsidePage--;ShowCrew();}}
        public void ExecuteRecruitNext(){if(RecruitNext){outsidePage++;ShowCrew();}}
        public void ExecuteCrewCancel()
        {
            crewOpen=false;CrewNotify("CrewOpen","MainPlan");
            crew.Clear();original.Clear();crewPool.Clear();Members.Clear();Recruits.Clear();
        }
        public void ExecuteCrewDone()
        {
            if(!crewOpen||finished)return;
            // A simple visit is read-only. Pressing Done with an unchanged list
            // leaves even an under-filled or group-wide rule exactly as it was.
            if(CanResetCrew)
            {
                var chosen=crewPool.Where(t=>crew.Contains(t.Unit)).ToList();
                var parts=new List<Detail>();
                foreach(var group in chosen.GroupBy(t=>t.Id))
                {
                    var old=selected.Mixed?selected.Parts.FirstOrDefault(d=>d.Id==group.Key):selected;
                    var part=new Detail{Id=group.Key,Label=group.First().Name,Count=group.Count()};
                    if(old!=null&&group.All(old.Filter.Matches))
                    {part.Mask=old.Mask;part.Tier=old.Tier;part.CultureId=old.CultureId;}
                    parts.Add(part);
                }
                selected.SetParts(parts);
                selected.Pins.Clear();selected.Excluded.Clear();
                foreach(var s in chosen)selected.Pins.Add(s.Unit,s.ServiceNo);
                selected.Excluded.UnionWith(original.Where(a=>!crew.Contains(a)));
                Choose(selected);
            }
            ExecuteCrewCancel();
        }
        internal override bool Back()
        {
            if(!crewOpen)return base.Back();
            ExecuteCrewCancel();return true;
        }
    }
}
