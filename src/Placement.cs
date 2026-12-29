using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.Engine;

namespace YiGuFormations
{
    internal sealed class Officer
    {
        internal Agent Unit;
        internal HeroChoice Identity;
        internal int Source;
        internal bool Locked;
    }
    internal sealed class Assignment
    {
        internal Detail Row;
        internal List<Soldier> Troops;
        internal readonly List<Officer> Heroes=new List<Officer>();
        internal int Missing;
        internal Squad Target;
        internal bool Available {get{return Target!=null||Troops.Count>0;}}
    }

    internal sealed partial class BattleOrders
    {
        readonly Dictionary<Agent,Formation> heroHomes=new Dictionary<Agent,Formation>();

        internal List<Soldier> PlanPool(bool deploying)
        {
            if(!deploying)return ReadRoster().Where(s=>IsRegular(s.Source)&&!IsSeparate(s.Source)).ToList();
            var result=new List<Soldier>();
            for(int n=1;n<=8;n++)
            {
                var f=Native(n);
                if(IsRegular(f) && f.CountOfUnits>0)ReadUnits(f,n,result);
            }
            return result;
        }

        private bool EligibleHero(Agent a,Formation f,bool previewUnassigned=false)
        {
            return a!=null && (f!=null||previewUnassigned) && a!=player && a!=team.GeneralAgent && a.IsHero &&
                a.Team==team && a.Formation==f && a.IsActive() && a.IsHuman && a.IsAIControlled &&
                !a.IsPlayerUnit && !a.IsPlayerControlled && !a.IsDetachedFromFormation &&
                !a.IsUsingGameObject && !a.IsRunningAway && !a.IsRetreating() &&
                a.Banner==null && a.Character!=null && !String.IsNullOrEmpty(a.Character.StringId);
        }
        internal List<Officer> Officers(bool deploying)
        {
            var result=new List<Officer>();
            var fixedLeaders=new HashSet<Agent>(team.FormationsIncludingSpecialAndEmpty
                 .Where(f=>f!=null&&!byForm.ContainsKey(f)&&f.Captain!=null).Select(f=>f.Captain));
            Action<Agent,int,bool> add=(a,number,controlled)=>{
                var label=a.Character.Name==null?"":a.Character.Name.ToString();
                if(!String.IsNullOrWhiteSpace(label))
                    result.Add(new Officer{Unit=a,Identity=new HeroChoice(a.Character.StringId,label),
                        Source=number,Locked=!controlled||fixedLeaders.Contains(a)});
            };
            // OOB can leave a hero unassigned until Start Battle. Recheck their
            // actual formation and player control after vanilla assigns them.
            if(deploying)
                foreach(var a in team.ActiveAgents)
                    if(EligibleHero(a,null,true))add(a,0,true);
            foreach(var f in team.FormationsIncludingSpecialAndEmpty)
            {
                if(!IsRegular(f)&&!IsExtended(f))continue;
                if(f.CountOfUnits==0)continue;
                bool controlled=deploying || SourceAllowed(f);
                int number=IsRegular(f)?f.Index+1:byForm[f].Number;
                f.ApplyActionOnEachUnit(a=>{
                    if(EligibleHero(a,f))add(a,number,controlled);
                });
            }
            foreach(var pair in result.GroupBy(a=>a.Identity.Id).Where(g=>g.Count()>1))
                foreach(var o in pair)o.Locked=true;
            return result.OrderBy(o=>o.Locked).ThenBy(o=>o.Identity.Name).ToList();
        }

        internal Lineup Snapshot()
        {
            var result=new Lineup();var people=Officers(false);
            foreach(var s in ActiveSquads())
            {
                int count=0;
                var remaining=s.Parts.ToDictionary(p=>p.Id,p=>0);
                s.Form.ApplyActionOnEachUnit(a=>{
                    if(!a.IsActive() || a.IsHero)return;
                    count++;
                    if(remaining.Count==0 || a.Character==null)return;
                    var id=a.Character.StringId;
                    if(id!=null && remaining.ContainsKey(id))remaining[id]++;
                });
                var d=new Detail{Number=s.Number,Label=s.Label,Count=count,Id=s.TroopId,
                                 Tier=s.Tier,CultureId=s.CultureId,
                                 Mask=s.Mask,Existing=true,Position=s.Position,InitialCount=s.InitialCount};
                if(s.Parts.Count!=0)
                {
                    // A captain left alone still needs a reusable preset. In this
                    // case restore only the soldiers actually present at deployment.
                    d.SetLiveParts(s.Parts,s.Parts.Select(p=>p.PartCopy(count==0?p.InitialCount:remaining[p.Id])));
                    d.Count=count;
                }
                foreach(var a in people.Where(o=>o.Source==s.Number))
                {
                    if(a.Unit==s.Form.Captain)d.Captain=a.Identity;
                    else d.Escorts.Add(a.Identity);
                }
                result.Rows.Add(d);
            }
            return result;
        }
        private static void FillRow(Assignment x,IEnumerable<Soldier> candidates,HashSet<Agent> reserved,
                                    HashSet<int> claimedIds=null)
        {
            var d=x.Row;
            Func<Soldier,bool> claim=s=>!d.Excluded.Contains(s.Unit) && !reserved.Contains(s.Unit) &&
                (claimedIds==null || s.ServiceNo<=0 || claimedIds.Add(s.ServiceNo)) && reserved.Add(s.Unit);
            if(!d.Mixed)
            {
                x.Troops.AddRange(candidates.Where(d.Filter.Matches).Where(claim).Take(d.Count));
                return;
            }
            var byType=candidates.ToLookup(s=>s.Id);
            foreach(var p in d.Parts)
                x.Troops.AddRange(byType[p.Id].Where(p.Filter.Matches).Where(claim).Take(p.Count));
        }

        // Claim named soldiers before filling any other row, regardless of row order.
        // Even an invalid pin must not silently fall through to a different squad.
        internal List<Assignment> Preview(Lineup plan,List<Soldier> pool,List<Officer> people)
        {
            var result=plan.Rows.Select(d=>new Assignment{Row=d,Troops=new List<Soldier>()}).ToList();
            var reserved=new HashSet<Agent>();
            var peopleById=people.Where(x=>!x.Locked).ToDictionary(x=>x.Identity.Id);
            var ordered=pool.OrderBy(s=>s.GroupNumber).ThenBy(s=>s.Unit.Index).ToList();
            if(plan.Rows.Any(d=>d.Pins.Count!=0))
            {
                var claimedIds=new HashSet<int>();
                var byUnit=ordered.ToLookup(s=>s.Unit);
                foreach(var x in result)
                {
                    var d=x.Row;
                    if(d.Pins.Count==0 || d.Existing || !Available(d.Number) || !d.Ready)continue;
                    var named=d.Pins.SelectMany(pin=>byUnit[pin.Key].Where(s=>ReferenceEquals(s.Unit,pin.Key)
                        && (pin.Value==0 || (pin.Value>0 && pin.Value==s.ServiceNo))));
                    FillRow(x,named,reserved,claimedIds);
                }
                foreach(var d in plan.Rows)reserved.UnionWith(d.Pins.Keys);
                ordered.RemoveAll(s=>s.ServiceNo>0 && claimedIds.Contains(s.ServiceNo));
            }
            foreach(var x in result)
            {
                var d=x.Row;
                if(d.Existing)
                {
                    Squad squad;
                    if(squads.TryGetValue(d.Number,out squad)&&d.SameRule(squad)&&CanOrder(squad))x.Target=squad;
                }
                else if(d.Pins.Count==0 && Available(d.Number) && d.Ready)
                    FillRow(x,ordered,reserved);
                foreach(var h in d.Heroes)
                {
                    Officer o;
                    if(peopleById.TryGetValue(h.Id,out o)&&h.Same(o.Identity)&&reserved.Add(o.Unit))x.Heroes.Add(o);
                    else x.Missing++;
                }
            }
            return result;
        }

        // The game's captain setter refreshes each soldier's agent properties.
        // No campaign role, item, banner or hero template is rewritten.
        private bool SetOfficers(List<Assignment> ready,List<Officer> people)
        {
            var moves=new Dictionary<Agent,Formation>();
            var targets=new HashSet<Formation>(ready.Select(x=>x.Target.Form));
            var origins=new Dictionary<Agent,Formation>();
            var oldCaptains=targets.ToDictionary(f=>f,f=>f.Captain);
            foreach(var x in ready)
                foreach(var a in x.Heroes)
                    if(!a.Locked)moves.Add(a.Unit,x.Target.Form);
            foreach(var a in people)
            {
                var f=a.Unit.Formation;
                if(!targets.Contains(f)||a.Locked||moves.ContainsKey(a.Unit))continue;
                Formation home;
                if(!heroHomes.TryGetValue(a.Unit,out home)||!IsRegular(home))home=Native(f.Index+1);
                if((home.CountOfUnits==0?TargetAllowed(home):SourceAllowed(home)))moves.Add(a.Unit,home);
                else return false;
            }
            foreach(var pair in moves)
            {
                var f=pair.Key.Formation;
                if(!EligibleHero(pair.Key,f) || (!targets.Contains(f) && !IsRegular(f)) ||
                   !SourceAllowed(f) || (IsRegular(f)&&f.Captain==pair.Key))return false;
                if(f!=pair.Value)origins.Add(pair.Key,f);
            }
            var idle=origins.Keys.Select(a=>moves[a]).Where(f=>f.CountOfUnits==0).Distinct().ToList();
            var oldOwners=idle.ToDictionary(f=>f,f=>f.PlayerOwner);
            var control=idle.Concat(origins.Values).Distinct().ToDictionary(f=>f,f=>f.IsAIControlled);
            bool committed=false;
            try
            {
                foreach(var f in idle)
                {
                    var a=origins.Keys.First(u=>moves[u]==f);var point=a.GetWorldPosition();
                    if(!point.IsValid)return false;
                    f.PlayerOwner=player; f.SetPositioning(point,a.Formation.Direction,a.Formation.UnitSpacing);
                    f.SetMovementOrder(MovementOrder.MovementOrderMove(point));
                }
                foreach(var x in ready)
                {
                    var f=x.Target.Form;
                    if(f.Captain!=null && !moves.ContainsKey(f.Captain))continue;
                    if(f.Captain!=null)f.Captain=null;
                }
                foreach(var a in origins.Keys)
                {
                    var target=moves[a];
                    a.Formation=target;
                    if(a.Formation!=target)throw new InvalidOperationException("Hero transfer failed");
                }
                foreach(var x in ready)
                {
                    var leader=x.Heroes.FirstOrDefault(o=>o.Identity.Same(x.Row.Captain));
                    if(leader==null)continue;
                    var f=x.Target.Form;
                    if(leader.Unit.Formation!=f||f.Captain!=null)throw new InvalidOperationException("Captain busy");
                    f.Captain=leader.Unit;
                    if(f.Captain!=leader.Unit)throw new InvalidOperationException("Captain rejected");
                }
                foreach(var pair in origins)
                    if(IsRegular(pair.Value))heroHomes[pair.Key]=pair.Value;
                committed=true;return true;
            }
            catch(Exception ex){Debug.Print("[YiGuFormations] Officers "+ex);return false;}
            finally
            {
                if(!committed)
                {
                    foreach(var f in targets)if(f.Captain!=oldCaptains[f])f.Captain=null;
                    foreach(var pair in origins)
                        if(pair.Key.IsActive()&&pair.Key.Formation!=pair.Value)
                            try{pair.Key.Formation=pair.Value;}catch(Exception ex){Debug.Print("[YiGuFormations] Rollback "+ex);}
                    foreach(var pair in oldCaptains)
                        if(pair.Value!=null&&pair.Value.IsActive()&&pair.Value.Formation==pair.Key)
                            pair.Key.Captain=pair.Value;
                    foreach(var f in idle)if(f.CountOfUnits==0)f.PlayerOwner=oldOwners[f];
                    foreach(var c in control)if(c.Key.IsAIControlled!=c.Value)c.Key.SetControlledByAI(c.Value,false);
                }
                foreach(var f in origins.Values.Concat(idle).Where(IsRegular).Distinct())
                {
                    if(f.CountOfUnits==0&&orders.SelectedFormations.Contains(f))orders.DeselectFormation(f);
                    team.TriggerOnFormationsChanged(f);
                }
            }
        }

        private bool Place(Assignment a,int rank)
        {
            string dir=a.Row.Position;
            if(dir=="原地"||a.Row.Existing)return true;
            var f=a.Target.Form;
            var p=a.Troops[0].Unit.GetWorldPosition();
            var axis=f.Direction;
            if(!p.IsValid||!axis.IsValid||axis.LengthSquared<0.1f)return false;
            axis.Normalize();
            var right=new Vec2(axis.y,-axis.x);
            float distance=18f+rank*15f;
            var step=dir=="前列"?axis:dir=="后列"?axis*(-1):dir=="右翼"?right:right*(-1);
            p.SetVec2(p.AsVec2+step*distance);
            if(!p.IsValid||!Mission.Current.IsOrderPositionAvailable(ref p,team))return false;
            f.SetMovementOrder(MovementOrder.MovementOrderMove(p));a.Target.LastMove="移至"+dir+"位置";
            return true;
        }

        internal string ApplyPlan(Lineup plan,out bool success)
        {
            success=false;
            if(!plan.IsValid()||!LayoutOK()||!IsCurrent(Mission.Current.PlayerTeam,Mission.Current.MainAgent)||
               LostCommand(Mission.Current.PlayerTeam,Mission.Current.MainAgent)||Mission.Current.Mode!=MissionMode.Battle)
                return "编组条件或指挥权已变化，取消执行。";
            var people=Officers(false);
            var ready=new List<Assignment>();var misses=new List<string>();
            var positions=new Dictionary<string,int>();
            var prep=Preview(plan,PlanPool(false),people);
            foreach(var x in prep)
                if(x.Row.Pins.Count!=0 && (x.Row.Pins.Count!=x.Row.Count || x.Troops.Count!=x.Row.Count))
                    return "第 "+x.Row.Number+" 队点名的士兵已变动，未执行编组。请重新点名。";
            foreach(var x in prep)
            {
                var d=x.Row;
                if(!x.Available){misses.Add(d.Number+"队跳过");continue;}
                if(x.Target==null)
                {
                    string failed=SplitChosen(x.Troops,d.Filter,d.Number,d.Parts);
                    if(failed!=null){misses.Add(d.Number+"队未完成");continue;}
                    x.Target=squads[d.Number];
                    if(d.Count>x.Troops.Count)misses.Add(d.Number+"队缺"+(d.Count-x.Troops.Count)+"人");
                    x.Target.Position=d.Position;
                    int rank;positions.TryGetValue(d.Position,out rank);positions[d.Position]=rank+1;
                    try
                    {
                        if(!Place(x,rank))misses.Add(d.Number+"队原地列阵");
                    }
                    catch(Exception e){Debug.Print("[YiGuFormations] Position "+e);misses.Add(d.Number+"队原地列阵");}
                }
                if(x.Missing>0)misses.Add(d.Number+"队缺"+x.Missing+"名武将");
                ready.Add(x);
            }
            if(ready.Count==0)return "没有可用兵力或队号，未调动武将。";
            if(!SetOfficers(ready,people))misses.Add("武将调动未完成，请复查");
            success=misses.Count==0;
            return "已编成 "+ready.Count+" 队"+(success?"。PageDown 切换扩展队":
                "，"+String.Join("，",misses.Take(5))+(misses.Count>5?" 等":""));
        }
    }
}
