#if !SIMULATION
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ViewModelCollection.Input;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order.Visual;
using TaleWorlds.MountAndBlade.ViewModelCollection.OrderOfBattle;

namespace YiGuFormations
{
    // Reuse the actual eight bound card slots. Keep the engine's regular & special
    // formation arrays intact. All routing below is by object, never by native tag.
    internal sealed class NativeOrders
    {
        private const string PatchId="yigu.formations.orderpages.v3";
        private static bool tried,ready;
        private static NativeOrders active;
        private static MissionOrderVM seen;
        internal static OrderOfBattleVM Deployment;
        private static MethodInfo bind;
        private readonly MissionOrderVM vm;
        private readonly MissionOrderTroopControllerVM ui;
        private readonly BattleOrders battle;
        private readonly OrderController orders;
        private readonly OrderTroopItemVM[] regular;
        private readonly List<Formation> prior;
        private readonly List<OrderTroopItemVM> cards=new List<OrderTroopItemVM>();
        private List<Squad> page=new List<Squad>();
        private int number;
        private float refreshDelay;
        internal static bool Ready {get{return ready;}}
        internal static int Page {get{return active==null?0:active.number;}}
        private NativeOrders(MissionOrderVM current,BattleOrders commander)
        {
            vm=current;ui=vm.TroopController;battle=commander;orders=commander.Controller;
            regular=ui.TroopList.ToArray();prior=orders.SelectedFormations.ToList();
        }
        private static void Hook(HarmonyLib.Harmony h,Type t,string name,string prefix,string postfix,params Type[] args)
        {
            var m=AccessTools.Method(t,name,args.Length==0?null:args);
            if(m==null)throw new MissingMethodException(t.FullName,name);
            // YiGu owns battle logic. Never install a controller or simulation patch.
            if(m.DeclaringType.Assembly!=typeof(MissionOrderVM).Assembly)
                throw new InvalidOperationException("Unexpected non-UI target: "+m);
            h.Patch(m,prefix==null?null:new HarmonyMethod(typeof(NativeOrders),prefix),
                      postfix==null?null:new HarmonyMethod(typeof(NativeOrders),postfix));
        }
        internal static void Install()
        {
            if(tried)return;tried=true;
            var h=new HarmonyLib.Harmony(PatchId);
            try
            {
                var vmType=typeof(MissionOrderVM);var tc=typeof(MissionOrderTroopControllerVM);
                bind=AccessTools.Method(tc,"RefreshTroopItemBindings");
                if(bind==null)throw new MissingMethodException("RefreshTroopItemBindings");
                Hook(h,vmType,"AfterInitialize",null,"Track");
                Hook(h,vmType,"Update",null,"Track");
                Hook(h,vmType,"OnFinalize","End",null);
                Hook(h,vmType,"OnTransferStarted","Transfer",null);
                Hook(h,vmType,"get_PlayerHasAnyTroopUnderThem",null,"HasTroops");
                Hook(h,vmType,"OnTroopFormationSelected","BeforeKey",null);
                Hook(h,tc,"UpdateTroops","Update",null);
                Hook(h,tc,"OnSelectFormationWithIndex","OnNumber",null);
                Hook(h,tc,"AddSelectedFormation","OnAdd",null);
                Hook(h,tc,"OnDeselectFormation","OnDrop",null,typeof(OrderTroopItemVM));
                Hook(h,tc,"SelectAllFormations","All",null);
                Hook(h,tc,"AddTroops","Changes",null);
                Hook(h,tc,"RemoveTroops","Changes",null);
                Hook(h,typeof(OrderTroopItemVM),"UpdateSelectionKeyInfo",null,"KeyInfo");
                Hook(h,typeof(OrderOfBattleVM),"Tick",null,"OnDeploy");
                Hook(h,typeof(OrderOfBattleVM),"OnFinalize","StopDeploy",null);
                Hook(h,vmType,"OpenToggleOrder","BeforeOpen",null,typeof(bool),typeof(bool));
                Hook(h,typeof(OrderItemVM),"OnExecuteAction","BeforeAction",null,typeof(VisualOrderExecutionParameters));
                ready=true;
                Debug.Print("[YiGuFormations] 3.1.0 order UI connected (view models only)");
            }
            catch(Exception ex)
            {
                ready=false;
                Debug.Print("[YiGuFormations] Native order hooks disabled: "+ex);
                try{h.UnpatchAll(PatchId);}catch(Exception e){Debug.Print(e.ToString());}
            }
        }
        private static void Track(MissionOrderVM __instance)
        {
            if(ready && Mission.Current!=null && Mission.Current.PlayerTeam!=null &&
                __instance.OrderController==Mission.Current.PlayerTeam.PlayerOrderController)seen=__instance;
        }
        private static void OnDeploy(OrderOfBattleVM __instance){if(ready)Deployment=__instance;}
        private static void StopDeploy(OrderOfBattleVM __instance){if(Deployment==__instance)Deployment=null;}
        private static void End(MissionOrderVM __instance)
        {
            if(active!=null&&active.vm==__instance)Reset(false);
            if(seen==__instance)seen=null;
        }
        internal static void Shutdown()
        {
            Reset(false);seen=null;Deployment=null;
        }
        private static void Notice(string text)
        {
            InformationManager.DisplayMessage(new InformationMessage("【精细编组】"+text,Colors.Cyan));
        }
        private static bool Transfer(MissionOrderVM __instance)
        {
            if(active==null||active.vm!=__instance)return true;
            Notice("扩展队调兵用 Ctrl + M，归队用 Ctrl + N。");return false;
        }
        // An empty selection at OpenToggleOrder normally selects the entire army.
        // Restore the visible page first, and preserve an existing single/multi pick.
        private static bool BeforeOpen(MissionOrderVM __instance)
        {
            var a=active;
            if(a==null||a.vm!=__instance||__instance.IsToggleOrderShown)return true;
            try
            {
                if(a.battle.PreparePageSelection(a.page))return true;
                Reset(true);
                Notice("本页已无可指挥的队伍，返回原版。");
            }
            catch(Exception e){Fail(e);}
            return false;
        }
        // Both native layouts use the same command IDs. Check the actual UI
        // item before its callback can announce or send an unavailable order.
        // Harmony injects OrderItemBaseVM._orderController as the second argument.
        private static bool BeforeAction(OrderItemVM __instance,OrderController ____orderController)
        {
            var a=active;
            if(a==null||a.orders!=____orderController)return true;
            var order=__instance.Order;
            if(order is ReturnVisualOrder)return true;
            if(order==null)return false;
            if(order.StringId=="order_toggle_ai")
            {Notice("扩展队保留手动指挥。请用 Ctrl + N 归队后再委托。");return false;}
            if(order is TransferTroopsVisualOrder || order.StringId=="order_toggle_transfer")
            {Notice("扩展队调兵用 Ctrl + M，归队用 Ctrl + N。");return false;}
            try
            {
                if(a.battle.SelectionOnPage(a.page))return true;
                a.refreshDelay=0;
                Notice("选中的队伍已变化，请重新选队下令。");
            }
            catch(Exception e){Fail(e);}
            return false;
        }
        private static void HasTroops(MissionOrderVM __instance,ref bool __result)
        {
            if(!__result && active!=null && active.vm==__instance && active.page.Any(active.battle.ListeningAllowed))
                __result=true;
        }
        private static bool BeforeKey(MissionOrderVM __instance,int __0)
        {
            if(active==null || active.vm!=__instance || __0==100)return true;
            // Native missing-slot behavior selects everyone. Never redirect an empty hotkey.
            if(active.page.Any(s=>(s.Number-1)%8==__0&&active.battle.ListeningAllowed(s)))return true;
            Notice("本页该位置没有可指挥的队伍。");return false;
        }
        private static bool Ours(MissionOrderTroopControllerVM tc){return active!=null && active.ui==tc;}
        private static bool Changes(MissionOrderTroopControllerVM __instance)
        {
            // Add/RemoveTroops also run for reinforcements. The original card objects
            // stay subscribed to unit count changes while hidden and refresh on return.
            return !Ours(__instance);
        }
        private static bool Update(MissionOrderTroopControllerVM __instance)
        {
            if(!Ours(__instance))return true;
            try{active.Refresh();return false;}
            catch(Exception ex){Fail(ex);return true;}
        }
        private static bool OnNumber(MissionOrderTroopControllerVM __instance,int __0)
        {
            if(!Ours(__instance))return true;
            if(__0==100)__instance.SelectAllFormations(true);
            else
            {
                var card=active.cards.FirstOrDefault(c=>c.FormationIndex==__0);
                if(card!=null&&card.IsSelectable)__instance.OnSelectFormation(card);
            }
            return false;
        }
        private static bool OnAdd(MissionOrderTroopControllerVM __instance,OrderTroopItemVM __0)
        {
            if(!Ours(__instance))return true;
            if(active.cards.Contains(__0)&&__0.IsSelectable && !active.orders.SelectedFormations.Contains(__0.Formation))
                active.battle.PickOnPage(active.page,__0.FormationIndex,true);
            active.vm.SetActiveOrders();return false;
        }
        private static bool OnDrop(MissionOrderTroopControllerVM __instance,OrderTroopItemVM __0)
        {
            if(!Ours(__instance))return true;
            if(active.cards.Contains(__0)&&active.orders.SelectedFormations.Contains(__0.Formation))
                active.orders.DeselectFormation(__0.Formation);
            if(active.orders.SelectedFormations.Count==0)
            {
                active.vm.TryCloseToggleOrder(false);active.vm.IsTroopPlacingActive=false;
            }
            active.vm.SetActiveOrders();return false;
        }
        private static bool All(MissionOrderTroopControllerVM __instance)
        {
            if(!Ours(__instance))return true;
            active.SelectPage();return false;
        }
        private static void KeyInfo(OrderTroopItemVM __instance)
        {
            if(active!=null && active.cards.Contains(__instance))active.FixKey(__instance);
        }
        private void FixKey(OrderTroopItemVM c)
        {
            if(Input.IsGamepadActive||c.FormationIndex==c.Formation.Index)return;
            var key=HotKeyManager.GetCategory("MissionOrderHotkeyCategory").GetGameKey(79+c.FormationIndex);
            if(key==null)return;
            if(c.ApplySelectionKey!=null)c.ApplySelectionKey.OnFinalize();
            c.ApplySelectionKey=InputKeyItemVM.CreateFromGameKey(key,false);
        }
        private void SelectPage()
        {
            foreach(var set in vm.OrderSets)set.ExecuteDeSelect();
            battle.PickOnPage(page,100,false);
            vm.IsTroopPlacingActive=true;vm.SetActiveOrders();
        }
        private void Refresh()
        {
            for(int i=0;i<cards.Count;i++)
            {
                var c=cards[i];var s=page[i];
                c.IsSelectable=battle.ListeningAllowed(s);
                c.IsSelected=c.IsSelectable&&orders.SelectedFormations.Contains(c.Formation);
                c.UpdateVisuals();
            }
        }
        private void CleanCards()
        {
            foreach(var c in cards)c.OnFinalize();
            cards.Clear();
        }
        private static int Morale(Formation f){return (int)MissionGameModels.Current.BattleMoraleModel.GetAverageMorale(f);}
        private void Show(int index,List<Squad> next,bool reopen)
        {
            if(reopen && vm.IsToggleOrderShown)vm.TryCloseToggleOrder(false);
            var keep=reopen?new Formation[0]:orders.SelectedFormations.Where(f=>next.Any(s=>s.Form==f)).ToArray();
            orders.ClearSelectedFormations();
            ui.TroopList.Clear();CleanCards();number=index;page=next;
            foreach(var s in next)
            {
                var c=new OrderTroopItemVM(s.Form,ui.OnSelectFormation,Morale);
                cards.Add(c); c.FormationIndex=(s.Number-1)%8;
                c.FormationName=s.Number.ToString();FixKey(c);ui.TroopList.Add(c);
            }
            Refresh();bind.Invoke(ui,null);
            if(keep.Length==0)SelectPage();
            else foreach(var f in keep)if(orders.IsFormationSelectable(f))orders.SelectFormation(f);
            if(reopen)vm.OpenToggleOrder(false,true);
        }
        internal static void Switch(BattleOrders battle,int step)
        {
            if(!ready||seen==null||seen.OrderController!=battle.Controller||seen.IsDeployment||
                seen.TroopController==null||seen.TroopController.IsTransferActive)
            {Notice("原版军令栏暂不可用，仍可按 Ctrl + N 下令。");return;}
            try
            {
                int n=battle.NextPage(Page,step);
                if(n==0)
                {
                    if(active!=null)Reset(true);
                    Notice("原版队 1 至 8");return;
                }
                var next=battle.Visible(n);
                if(!next.Any(battle.ListeningAllowed)){Notice("该页暂时无法指挥。");return;}
                if(active==null)active=new NativeOrders(seen,battle);
                active.Show(n,next,true);
                Notice("扩展队 "+String.Join("、",next.Select(s=>s.Number))+"  按 1–8 选队，Home 回原版");
            }
            catch(Exception e){Fail(e);}
        }
        internal static void Maintain(BattleOrders current,bool canCommand,float dt)
        {
            var a=active;if(a==null)return;
            try
            {
                if(!canCommand || current!=a.battle || a.vm!=seen)
                {Reset(true);return;}
                a.refreshDelay-=dt;
                if(a.refreshDelay>0 && a.orders.SelectedFormations.Count>0 &&
                   a.orders.SelectedFormations.All(f=>f.CountOfUnits>0 && a.page.Any(s=>s.Form==f)))return;
                a.refreshDelay=0.2f;
                if(!current.LayoutOK()){Reset(true);return;}
                var next=current.Visible(a.number);
                if(!next.Any(current.ListeningAllowed)){Reset(true);Notice("本页已无可指挥的队伍，返回原版。");return;}
                if(!next.SequenceEqual(a.page))a.Show(a.number,next,false);
                else
                {
                    foreach(var f in a.orders.SelectedFormations.ToList())
                        if(!next.Any(s=>s.Form==f&&current.ListeningAllowed(s)))a.orders.DeselectFormation(f);
                    if(a.orders.SelectedFormations.Count==0)a.SelectPage();
                }
            }
            catch(Exception e){Fail(e);}
        }
        private static void Fail(Exception e)
        {
            Debug.Print("[YiGuFormations] Order cards: "+e);Reset(true);
            Notice("已恢复原版军令栏，可用 Ctrl + N 指挥扩展队。");
        }
        internal static void Reset(bool inBattle)
        {
            var a=active;if(a==null)return;
            active=null;
            try
            {
                a.ui.TroopList.Clear();a.ui.TroopList.AddRange(a.regular);
                bind.Invoke(a.ui,null);
                a.CleanCards();
                if(!inBattle || Mission.Current==null)return;
                if(!a.battle.IsCurrent(Mission.Current.PlayerTeam,Mission.Current.MainAgent) ||
                    a.battle.LostCommand(Mission.Current.PlayerTeam,Mission.Current.MainAgent))return;
                a.battle.RestoreRegular(a.prior);
                a.ui.UpdateTroops();
                bind.Invoke(a.ui,null);
                if(a.orders.SelectedFormations.Count==0)a.ui.SelectAllFormations(false);
                if(a.vm.IsToggleOrderShown)a.vm.TryCloseToggleOrder(false);
            }
            catch(Exception ex){Debug.Print("[YiGuFormations] Restore orders: "+ex);}
        }
    }
}
#endif
