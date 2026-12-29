using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace YiGuFormations
{
    // State lives only for one mission. Never change a party roster or save data.
    internal sealed partial class BattleOrders
    {
        private readonly Team team;
        private readonly Agent player;
        private readonly OrderController orders;
        private readonly HashSet<Formation> separated = new HashSet<Formation>();
        private const int Slots = (int)FormationClass.NumberOfRegularFormations;

        public BattleOrders(Team team, Agent player)
        {
            this.team = team;
            this.player = player;
            orders = team.PlayerOrderController;
        }

        public bool IsCurrent(Team currentTeam, Agent currentPlayer)
        {
            return team == currentTeam && player == currentPlayer && orders == team.PlayerOrderController;
        }

        private bool SourceAllowed(Formation f)
        {
            return f != null && f.Team == team && f.Index >= 0 && f.Index < Slots &&
                   (IsRegular(f) || IsExtended(f)) &&
                   f.CountOfUnits > 0 && f.PlayerOwner == player && !f.IsAIControlled &&
                   f.IsConvenientForTransfer && orders.IsFormationSelectable(f);
        }

        private bool TargetAllowed(Formation f)
        {
            return f != null && f.Team == team && f.Index >= 0 && f.Index < Slots &&
                   f.CountOfUnits == 0 && f.Captain == null && !f.IsPlayerTroopInFormation &&
                   (f.PlayerOwner == null || f.PlayerOwner == player) && f.IsConvenientForTransfer;
        }

        private bool Eligible(Agent a, Formation source)
        {
            return a != null && a != player && a.IsActive() && a.Team == team &&
                   a.Formation == source && a.IsHuman && a.IsAIControlled && !a.IsPlayerUnit &&
                   !a.IsHero && a != source.Captain && a.Banner == null &&
                   !a.IsDetachedFromFormation && !a.IsUsingGameObject &&
                   !a.IsRunningAway && !a.IsRetreating() && a.Character != null &&
                   !String.IsNullOrEmpty(a.Character.StringId);
        }

        public List<Formation> EmptySlots()
        {
            var empty = new List<Formation>();
            // Prefer 5–8. Default troop classes normally arrive in 1–4.
            for (int i = 0; i < Slots; ++i)
            {
                Formation f = team.GetFormation((FormationClass)((i + 4) % Slots));
                if (TargetAllowed(f)) empty.Add(f);
            }
            return empty;
        }

        public bool IsSeparate(Formation f) { return separated.Contains(f); }

        public List<Soldier> ReadRoster()
        {
            var roster = new List<Soldier>();
            for (int i = 0; i < Slots; ++i)
            {
                Formation f = team.GetFormation((FormationClass)i);
                if (f == null) continue;
                if (f.CountOfUnits == 0) separated.Remove(f);
                if (!SourceAllowed(f)) continue;
                ReadUnits(f, i + 1, roster);
            }
            foreach (var squad in squads.Values)
            {
                if (SourceAllowed(squad.Form)) ReadUnits(squad.Form, squad.Number, roster);
            }
            return roster;
        }

        private void ReadUnits(Formation f, int groupNumber, List<Soldier> roster)
        {
            f.ApplyActionOnEachUnit(a =>
            {
                if (Eligible(a, f)) roster.Add(new Soldier(a, groupNumber));
            });
        }

        public List<Soldier> InScope(IEnumerable<Soldier> roster, Formation from)
        {
            return roster.Where(s => from == null ? !separated.Contains(s.Source) : s.Source == from)
                         .ToList();
        }

        private List<Soldier> Choose(Formation from, Filter filter, int number)
        {
            return InScope(ReadRoster(), from).Where(filter.Matches)
                .OrderBy(s => s.GroupNumber).ThenBy(s => s.Unit.Index).Take(number).ToList();
        }

        // Rebuild the live roster on confirmation. Abort before issuing any order if
        // the selected slot, command authority, or number of matching troops changed.
        public string Execute(Formation from, Filter filter, int number, Formation target)
        {
            if (!TargetAllowed(target) || team.GetFormation(target.FormationIndex) != target)
                return "目标队已不可用，请重新选择空队。";
            if (number <= 0 || number > filter.Available) return "人数超出范围。";
            var chosen = Choose(from, filter, number);
            if (chosen.Count != number)
                return "当前仅剩 " + chosen.Count + " 名符合条件的士兵，已取消编组。";
            if (chosen.Any(s => IsExtended(s.Source)))
            {
                string problem = TransferExact(chosen.Select(s => s.Unit).ToList(), target);
                if (target.CountOfUnits > 0) separated.Add(target);
                return problem;
            }
            var batches = chosen.GroupBy(s => s.Source).ToList();
            var previous = orders.SelectedFormations.ToList();
            Agent oldOwner = target.PlayerOwner;
            bool wasAI = target.IsAIControlled;
            try
            {
                if (oldOwner == null) target.PlayerOwner = player;
                foreach (var batch in batches)
                {
                    Formation source = batch.Key;
                    if (!SourceAllowed(source) || target.PlayerOwner != player) break;
                    var wanted = new HashSet<Agent>(batch.Select(s => s.Unit));
                    var excluded = new List<Agent>();
                    int ready = 0;
                    // The native order distributes a count proportionally among selected
                    // formations. Select one source and exclude EVERY other unit by identity.
                    source.ApplyActionOnEachUnit(a =>
                    {
                        if (wanted.Contains(a) && Eligible(a, source)) ++ready;
                        else excluded.Add(a);
                    });
                    if (ready != wanted.Count || ready == 0) break;
                    orders.ClearSelectedFormations();
                    orders.SelectFormation(source);
                    if (orders.SelectedFormations.Count != 1 || orders.SelectedFormations[0] != source) break;
                    orders.TransferUnitWithPriorityFunction(target, ready,
                        false, false, false, false, false, false, true, excluded);
                    if (wanted.Any(a => a.Formation != target)) break;
                }
            }
            finally
            {
                if (target.CountOfUnits > 0)
                {
                    separated.Add(target);
                    if (target.PlayerOwner == null) target.PlayerOwner = player;
                    if (target.PlayerOwner == player && target.IsAIControlled)
                        target.SetControlledByAI(false, false);
                }
                else
                {
                    if (target.PlayerOwner != oldOwner) target.PlayerOwner = oldOwner;
                    if (target.IsAIControlled != wasAI) target.SetControlledByAI(wasAI, false);
                }
                orders.ClearSelectedFormations();
                foreach (var f in previous)
                    if (orders.IsFormationSelectable(f)) orders.SelectFormation(f);
            }
            int moved = chosen.Count(s => s.Unit.Formation == target);
            int key = target.Index + 1;
            if (moved != number || target.CountOfUnits != number)
                return "调兵中断，已调入 " + moved + "/" + number + " 人。请检查第 " + key + " 队。";
            if (!orders.IsFormationSelectable(target))
                return "已调入 " + moved + " 人，第 " + key + " 队暂时无法指挥。";
            return null;
        }
    }
}
