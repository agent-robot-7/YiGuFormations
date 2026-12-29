using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace YiGuFormations
{
    // A displayed number belongs to this mission only. It is never passed to
    // Agent.SetNativeFormationNo, used as an array length, or cast to FormationClass.
    internal sealed class Squad
    {
        public readonly int Number;
        public readonly string Label;
        public readonly Formation Form;
        internal string TroopId,CultureId;
        internal int Tier=-1;
        internal Role Mask;
        internal readonly List<Detail> Parts=new List<Detail>();
        internal int InitialCount;
        internal string Position="原地";
        public string LastMove = "就地列阵";
        public string LastShape="", LastFire="";
        public string OrderText
        {
            get {return LastMove+(LastShape.Length==0?"":" · "+LastShape)+(LastFire.Length==0?"":" · "+LastFire);}
        }

        public Squad(int number, string label, Formation form)
        {
            Number = number;
            Label = label;
            Form = form;
        }

        public int Page { get { return (Number - 1) / 8; } }
        public string Title
        {
            get { return "第 " + Number + " 队  ·  " + Label + " × " + Form.CountOfUnits + "  ·  " + LastMove; }
        }
    }

    internal sealed partial class BattleOrders
    {
        private const int BuiltIn = (int)FormationClass.NumberOfAllFormations;
        private readonly SortedDictionary<int, Squad> squads = new SortedDictionary<int, Squad>();
        private readonly Dictionary<Formation, Squad> byForm = new Dictionary<Formation, Squad>();
        public bool HasSquads { get { return squads.Count > 0; } }
        internal Formation Native(int n) {return team.GetFormation((FormationClass)(n-1));}

        private bool IsRegular(Formation f)
        {
            return f != null && f.Team == team && f.Index >= 0 && f.Index < Slots &&
                   team.GetFormation((FormationClass)f.Index) == f;
        }

        private bool IsExtended(Formation f)
        {
            return f != null && byForm.ContainsKey(f) && team.FormationsIncludingSpecialAndEmpty.Contains(f);
        }

        // Keep the first ten entries and the regular order bar intact. Do not share
        // the tail with another expansion that might reorder it while we are active.
        public bool LayoutOK()
        {
            var all = team.FormationsIncludingSpecialAndEmpty;
            var normal = team.FormationsIncludingEmpty;
            if (Slots != 8 || BuiltIn != 10 || all == null || normal == null ||
                all.Count != BuiltIn + squads.Count || normal.Count != Slots) return false;
            for (int i = 0; i < BuiltIn; ++i)
                if (all[i] == null || all[i].Team != team || all[i].Index != i ||
                    (i < Slots && all[i] != normal[i])) return false;
            for (int i = BuiltIn; i < all.Count; ++i)
                if (!byForm.ContainsKey(all[i])) return false;
            return true;
        }

        public List<Squad> ActiveSquads()
        {
            return squads.Values.Where(s => s.Form.CountOfUnits > 0 && IsExtended(s.Form)).ToList();
        }

        public bool CanOrder(Squad squad)
        {
            Squad live;
            if (squad == null || !squads.TryGetValue(squad.Number, out live) || live != squad) return false;
            var f = squad.Form;
            return IsExtended(f) && f.Team == team && f.CountOfUnits > 0 && f.PlayerOwner == player &&
                   !f.IsAIControlled && team.IsPlayerGeneral && orders.Owner == player;
        }

        public int NextNumber()
        {
            int n = Slots + 1;
            while (squads.ContainsKey(n)) ++n;
            return n;
        }

        public bool Available(int n) { return n > Slots && !squads.ContainsKey(n); }

        private void Forget(Squad squad)
        {
            if (squad.Form.CountOfUnits != 0) return;
            if(orders.SelectedFormations.Contains(squad.Form))orders.DeselectFormation(squad.Form);
            var all = team.FormationsIncludingSpecialAndEmpty;
            int index = all.IndexOf(squad.Form);
            if (index >= BuiltIn) all.RemoveAt(index);
            else if (index >= 0) return;
            separated.Remove(squad.Form);
            byForm.Remove(squad.Form);
            squads.Remove(squad.Number);
        }

        // Called on the mission thread, outside Team.Tick and unit callbacks.
        public void CollectEmpty()
        {
            if (!HasSquads || !LayoutOK()) return;
            foreach (var gone in squads.Values.Where(s => s.Form.CountOfUnits == 0).ToList()) Forget(gone);
        }

        // ResetMission invokes OnClearScene after deleting the agents, before
        // Team.Reset. Never query deleted agents here and never remove foreign entries.
        public void ClearScene()
        {
            var all = team.FormationsIncludingSpecialAndEmpty;
            if (all != null)
                for (int i = all.Count - 1; i >= BuiltIn; --i)
                    if (all[i] != null && byForm.ContainsKey(all[i])) all.RemoveAt(i);
            squads.Clear();
            heroHomes.Clear();
            byForm.Clear();
            separated.Clear();
        }

        public bool LostCommand(Team actingTeam, Agent main)
        {
            return main != player || team != actingTeam || !player.IsActive() ||
                   !team.IsPlayerGeneral || orders.Owner != player;
        }

        // On incapacitation or a change of commander, fold the ordinary survivors
        // back into the parent's regular formation. Do not reassign a siege crew.
        public void HandOver()
        {
            foreach (var squad in ActiveSquads())
            {
                var f = squad.Form;
                var parent = team.GetFormation(f.FormationIndex);
                if (!IsRegular(parent)) continue;
                var survivors = new List<Agent>();
                f.ApplyActionOnEachUnit(a =>
                {
                    if (a.IsActive() && a.Team == team && a.Formation == f &&
                        !a.IsDetachedFromFormation && !a.IsUsingGameObject) survivors.Add(a);
                });
                if (f.Captain != null && survivors.Contains(f.Captain)) f.Captain = null;
                foreach (var a in survivors) a.Formation = parent;
                if (f.CountOfUnits > 0 && f.PlayerOwner == player) f.PlayerOwner = null;
                if (survivors.Count > 0) team.TriggerOnFormationsChanged(parent);
            }
            CollectEmpty();
        }

        public string SplitExtra(Formation from, Filter filter, int count, int number)
        {
            if (!LayoutOK()) return "编队列表与预期不同，已停用新建扩展队。请检查其他编队模组。";
            if (!Available(number)) return "该队号已被占用或小于 9，已取消。";
            if (count < 1 || count > filter.Available) return "人数超出范围。";
            var chosen = Choose(from, filter, count);
            if (chosen.Count != count)
                return "当前仅剩 " + chosen.Count + " 名符合条件的士兵，已取消编组。";
            return SplitChosen(chosen,filter,number);
        }

        private string SplitChosen(List<Soldier> chosen,Filter filter,int number,List<Detail> parts=null)
        {
            if(chosen.Count==0 || !Available(number) || !LayoutOK() ||
               chosen.Any(x=>x.Unit.Formation!=x.Source))return "编组条件已变化。";

            // A distinct managed formation owns its roster, arrangement, movement and
            // orders. Preserve the source's valid native tag (0..7). Team.Tick and
            // enemy queries enumerate the full list. The 8 HUD entries stay untouched.
            var unit = new Formation(team, chosen[0].Source.Index);
            unit.PlayerOwner = player;
            string label=filter.Label;
            var original=new List<Detail>();
            if(parts!=null && parts.Count>0)
            {
                var byType=chosen.ToLookup(s=>s.Id);
                foreach(var p in parts)
                {
                    var entry=p.PartCopy(p.Count);
                    entry.InitialCount=byType[p.Id].Count();
                    original.Add(entry);
                }
                var present=original.Where(p=>p.InitialCount>0).ToList();
                label=present.Count==1?present[0].Label:"混编 · "+present.Count+" 种";
            }
            var squad = new Squad(number, label, unit){TroopId=filter.TroopId,Mask=filter.RoleMask,
                Tier=filter.Tier,CultureId=filter.CultureId,InitialCount=chosen.Count};
            squad.Parts.AddRange(original);
            team.FormationsIncludingSpecialAndEmpty.Add(unit);
            squads.Add(number, squad);
            byForm.Add(unit, squad);
            separated.Add(unit);
            try
            {
                return TransferExact(chosen.Select(s => s.Unit).ToList(), unit);
            }
            finally
            {
                CollectEmpty();
            }
        }

        public List<Formation> ReturnTargets()
        {
            var result = new List<Formation>();
            for (int i = 0; i < Slots; ++i)
            {
                var f = team.GetFormation((FormationClass)i);
                if (IsRegular(f) && (TargetAllowed(f) || SourceAllowed(f))) result.Add(f);
            }
            return result;
        }

        public string ReturnToNative(List<Squad> selection, Formation destination)
        {
            if (selection == null || selection.Count == 0 || !selection.All(CanOrder) ||
                !ReturnTargets().Contains(destination)) return "编队或指挥权有变化，已取消归队。";
            var units = new List<Agent>();
            foreach (var squad in selection.Distinct())
            {
                if (!SourceAllowed(squad.Form)) return "暂时无法调动第 " + squad.Number + " 队。";
                squad.Form.ApplyActionOnEachUnit(a => units.Add(a));
            }
            return TransferExact(units, destination, true);
        }

        // Using the stock order controller on an off-bar formation would refresh
        // the unrelated HUD card with the same engine tag. Instead, change the exact
        // agents inside the engine's mass-transfer brackets and refresh regular cards.
        private string TransferExact(List<Agent> units, Formation target,bool returning=false)
        {
            if (units.Count == 0 || !LayoutOK() || (!IsRegular(target) && !IsExtended(target)) ||
                (target.CountOfUnits > 0 ? !SourceAllowed(target) : !TargetAllowed(target)))
                return "目标队暂时无法接收，已取消。";
            var origins = units.Select(a => a.Formation).ToArray();
            var sources = origins.Distinct().ToList();
            var leaders=sources.Where(f=>f.Captain!=null).ToDictionary(f=>f,f=>f.Captain);
            Func<Agent,Formation,bool> movable=(a,f)=>Eligible(a,f)||
                (returning && IsExtended(f) && EligibleHero(a,f));
            if (sources.Contains(target) || units.Distinct().Count() != units.Count ||
                sources.Any(s => !SourceAllowed(s)) || units.Any(a => !movable(a, a.Formation)))
                return "有人已离队、溃逃或在使用器械，暂时无法整队调动。";

            var oldOwner = target.PlayerOwner;
            bool oldAI = target.IsAIControlled;
            int before = target.CountOfUnits;
            var started = new List<Formation>();
            bool returned = false;
            bool endFailed = false;
            try
            {
                if (before == 0)
                {
                    var position = units[0].GetWorldPosition();
                    if (!position.IsValid) return "无法确定队伍位置，已取消。";
                    target.PlayerOwner = player;
                    target.SetPositioning(position, origins[0].Direction, origins[0].UnitSpacing);
                    target.SetFiringOrder(origins[0].FiringOrder);
                    target.SetRidingOrder(origins[0].RidingOrder);
                    target.SetFacingOrder(FacingOrder.FacingOrderLookAtEnemy);
                    target.SetMovementOrder(MovementOrder.MovementOrderMove(position));
                }
                foreach (var f in sources.Concat(new[] { target }))
                {
                    f.OnMassUnitTransferStart();
                    started.Add(f);
                }
                for (int i = 0; i < units.Count; ++i)
                {
                    if (!movable(units[i], origins[i])) throw new InvalidOperationException("Roster changed");
                    if(returning && origins[i].Captain==units[i])origins[i].Captain=null;
                    units[i].Formation = target;
                }
                if (target.CountOfUnits != before + units.Count || units.Any(a => a.Formation != target))
                    throw new InvalidOperationException("Unexpected formation roster");
            }
            catch (Exception ex)
            {
                TaleWorlds.Library.Debug.Print("[YiGuFormations] Transfer failed: " + ex);
                for (int i = units.Count - 1; i >= 0; --i)
                {
                    Agent a = units[i];
                    if (a.Formation == target && a.IsActive() && a.Team == team)
                    {
                        try { a.Formation = origins[i]; }
                        catch (Exception err) { TaleWorlds.Library.Debug.Print("[YiGuFormations] Return failed: " + err); }
                    }
                }
                returned = true;
                if(returning)foreach(var item in leaders)
                    if(item.Value.Formation==item.Key && item.Value.IsActive())item.Key.Captain=item.Value;
            }
            finally
            {
                for (int i = started.Count - 1; i >= 0; --i)
                {
                    try { started[i].OnMassUnitTransferEnd(); }
                    catch (Exception err)
                    {
                        endFailed = true;
                        TaleWorlds.Library.Debug.Print("[YiGuFormations] End transfer: " + err);
                    }
                }
                if (target.CountOfUnits == 0)
                {
                    if (target.PlayerOwner != oldOwner) target.PlayerOwner = oldOwner;
                    if (target.IsAIControlled != oldAI) target.SetControlledByAI(oldAI, false);
                }
                else if (target.PlayerOwner == player && target.IsAIControlled)
                    target.SetControlledByAI(false, false);
                // Vanilla delegates an emptied source. Restore manual control on rollback.
                if (returned)
                    foreach (var f in sources)
                        if (f.CountOfUnits > 0 && f.PlayerOwner == player && f.IsAIControlled)
                            f.SetControlledByAI(false, false);
                foreach (var f in started.Where(IsRegular))
                {
                    if (f.CountOfUnits == 0 && orders.SelectedFormations.Contains(f)) orders.DeselectFormation(f);
                    team.TriggerOnFormationsChanged(f);
                }
                CollectEmpty();
            }
            if (endFailed) return "队形刷新失败，请检查各队人数与位置。";
            if (returned) return units.Where((a, i) => a.Formation != origins[i]).Any()
                    ? "调兵中断，部分士兵未能返回，请检查各队人数。" : "调兵中断，士兵仍在原队。";
            return null;
        }
    }
}
