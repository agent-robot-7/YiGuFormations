using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace YiGuFormations
{
    internal sealed partial class FormationMenu
    {
        // Keep object identities, not just numbers. A dead squad's number
        // can be re-used by a different formation later in the same battle.
        private Squad[] remembered=new Squad[0];
#if !SIMULATION
        private OrdersWindow board;
        private bool BoardValid()
        {
            return !closed && Mission!=null && Mission==Mission.Current && !Mission.IsMissionEnding &&
                !Mission.MissionIsEnding && !GameNetwork.IsMultiplayerOrReplay && battle!=null &&
                CanCommand() && battle.IsCurrent(Mission.PlayerTeam,Mission.MainAgent);
        }
        private bool OpenBoard(bool orders)
        {
            try
            {
                var vm=new OrdersVM(battle,orders,remembered.Where(battle.CanOrder).Select(s=>s.Number).ToArray(),
                    submit=>{if(board!=null)board.Request(submit);},TroopArt.Get);
                board=OrdersWindow.Open(Mission,vm,BoardValid,submit=>{
                    board=null;
                    if(submit && !closed && vm.Apply!=null)
                        pending=()=>vm.Apply(this);
                }, key=>vm.Key(key.ToString()),vm.Scroll);
                if(board!=null)return true;
            }
            catch(Exception e){Debug.Print("[YiGuFormations] Open: "+e);}
            Notify("大面板未能打开，已切换到简版菜单。",Colors.Yellow);
            return false;
        }
#endif
        private void DisposeBoard()
        {
#if !SIMULATION
            if(board!=null){board.Dispose();board=null;}
#endif
            remembered=new Squad[0];
        }
        internal void ClassicPanel(bool orders)
        {
            if(orders)OpenSquads(false);
            else StartMenu();
        }
        internal void SplitPanel(Formation from,Filter filter,int count,Formation native,int number)
        {
            if(native==null)
            {
                if(!battle.Available(number)){ Notify("编号已被使用，请重新选队。",Colors.Yellow);return; }
                CreateSquad(from,filter,count,number);
                var created=battle.ActiveSquads().FirstOrDefault(s=>s.Number==number);
                if(created!=null)remembered=new[]{created};
                return;
            }
            var error=battle.Execute(from,filter,count,native);
            if(error!=null)Notify(error,Colors.Yellow);
            else Notify(filter.Label+" × "+count+" 已编入第 "+(native.Index+1)+" 队。",Colors.Green);
        }
        internal void CommandPanel(List<Squad> units,string[] commands,Formation target)
        {
            if(!ValidSelection(units))return;
            if(target!=null)
            {
                int count=units.Sum(x=>x.Form.CountOfUnits);
                var error=battle.ReturnToNative(units,target);
                if(error!=null)Notify(error,Colors.Yellow);
                else {remembered=new Squad[0];Notify(count+" 人已并入第 "+(target.Index+1)+" 队。",Colors.Green);}
                return;
            }
            remembered=units.ToArray();
            page=units[0].Page;
            foreach(string name in commands)Issue(units,name);
        }
    }
}
