using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.MountAndBlade;

namespace YiGuFormations
{
    // Pages are sparse. Key 1 always means 9, 17, 25 ... on extension pages.
    internal sealed partial class BattleOrders
    {
        internal OrderController Controller {get{return orders;}}
        internal int NextPage(int current,int step)
        {
            var pages=ActiveSquads().Select(x=>x.Page).Distinct().ToList();
            if(step==0 || pages.Count==0)return 0;
            if(step>0)return pages.FirstOrDefault(p=>p>current);
            return current==0?pages.Last():pages.LastOrDefault(p=>p<current);
        }
        internal List<Squad> Visible(int pageNumber)
        {
            if(pageNumber<1)return new List<Squad>();
            return squads.Values.Where(s=>s.Page==pageNumber && s.Form.CountOfUnits>0 && IsExtended(s.Form)).ToList();
        }
        internal void RestoreRegular(IEnumerable<Formation> previous)
        {
            if(orders.Owner!=player || !team.IsPlayerGeneral)return;
            orders.ClearSelectedFormations();
            foreach(var f in previous.Distinct())
                if(IsRegular(f) && f.CountOfUnits>0 && orders.IsFormationSelectable(f))orders.SelectFormation(f);
        }
        internal bool ListeningAllowed(Squad s)
        {
            return CanOrder(s) && orders.IsFormationSelectable(s.Form);
        }
        private bool InPage(List<Squad> visible,Formation f)
        {
            Squad squad;
            return f!=null && byForm.TryGetValue(f,out squad) && visible.Contains(squad) && ListeningAllowed(squad);
        }
        internal bool SelectionOnPage(List<Squad> visible)
        {
            // Check again at dispatch. Never widen the selection mid-command.
            return orders.SelectedFormations.Count>0 && orders.SelectedFormations.All(f=>InPage(visible,f));
        }
        internal bool PreparePageSelection(List<Squad> visible)
        {
            if(!visible.Any(ListeningAllowed))return false;
            foreach(var f in orders.SelectedFormations.ToList())
                if(!InPage(visible,f))orders.DeselectFormation(f);
            if(orders.SelectedFormations.Count==0)PickOnPage(visible,100,false);
            return SelectionOnPage(visible);
        }
        internal bool PickOnPage(List<Squad> visible,int slot,bool toggle)
        {
            // The vanilla input handler sends 100 for "select everyone".
            if(slot!=100 && (slot<0||slot>7))return false;
            var matches=visible.Where(s=>(slot==100||(s.Number-1)%8==slot)&&ListeningAllowed(s)).ToList();
            if(matches.Count==0 || (slot!=100&&matches.Count!=1))return false;
            if(!toggle||slot==100)orders.ClearSelectedFormations();
            foreach(var s in matches)
                if(orders.SelectedFormations.Contains(s.Form))orders.DeselectFormation(s.Form);
                else orders.SelectFormation(s.Form);
            return true;
        }
    }
}
