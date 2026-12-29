using System;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
#if !SIMULATION
using TaleWorlds.InputSystem;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.ScreenSystem;
using TaleWorlds.MountAndBlade.View.Screens;
using TaleWorlds.MountAndBlade.ViewModelCollection;
#endif

namespace YiGuFormations
{
    internal sealed partial class FormationMenu
    {
        private Lineup queued;
        private Team intendedTeam;
        private Agent intendedMain;
        private float waiting;
        internal void QueuePlan(Lineup draft)
        {
            queued=draft==null?null:draft.Copy();
            intendedTeam=Mission.PlayerTeam;intendedMain=Mission.MainAgent;waiting=0;
        }
        // The vanilla order-of-battle screen redistributes and stores the eight
        // original slots at confirmation. Only commit once that transaction is over.
        internal bool CommitPlan(float dt)
        {
            if(queued==null)return false;
            if(closed||Mission==null||Mission!=Mission.Current||GameNetwork.IsMultiplayerOrReplay||
                Mission.IsMissionEnding||Mission.MissionIsEnding)
            {queued=null;return true;}
            if(Mission.Mode!=MissionMode.Battle)return false;
            if(Mission.PlayerTeam!=intendedTeam || (Mission.MainAgent!=null && Mission.MainAgent!=intendedMain))
            {queued=null;Notify("主将已变化，取消待部署的编队。",Colors.Yellow);return true;}
            waiting+=Math.Max(0,dt);
            if(CanCommand()&&!InformationManager.IsAnyInquiryActive())
            {
                if(battle==null||!battle.IsCurrent(Mission.PlayerTeam,Mission.MainAgent))
                    battle=new BattleOrders(Mission.PlayerTeam,Mission.MainAgent);
                if(waiting<2f && battle.PlanPool(false).Count==0)return true;
                var plan=queued;queued=null;
                bool ok;string result=battle.ApplyPlan(plan,out ok);
                Notify(result,ok?Colors.Green:Colors.Yellow);
                return true;
            }
            if(waiting>=5f){queued=null;Notify("未取得指挥权，已取消部署。",Colors.Yellow);}
            return true;
        }

#if !SIMULATION
        private DeployTab tab;
        private bool requested,tabFailed;
        private static int lastSlot=1;
#endif
        internal bool PlanningValid()
        {
            // Field and siege setup deliberately keep IsTeleportingAgents on
            // throughout deployment. Only CanCommand/CommitPlan may require it off.
            if(closed||Mission==null||Mission.Current!=Mission||Mission.IsMissionEnding||
                Mission.MissionIsEnding||GameNetwork.IsMultiplayerOrReplay||Mission.Mode!=MissionMode.Deployment||
                !(Mission.IsFieldBattle||Mission.IsSiegeBattle||Mission.IsSallyOutBattle)||
                Mission.IsNavalBattle||Mission.IsNavalRaidBattle)return false;
            var t=Mission.PlayerTeam;var a=Mission.MainAgent;
#if !SIMULATION
            var view=NativeOrders.Deployment;
            if(view!=null && (!view.IsEnabled || !view.IsPlayerGeneral))return false;
#endif
            return a!=null&&a.IsActive()&&t!=null&&a.Team==t&&t.IsPlayerGeneral&&t.PlayerOrderController!=null;
        }
#if !SIMULATION
        private bool KeysSafe()
        {
            var host=ScreenManager.TopScreen as MissionScreen;
            var focus=ScreenManager.FocusedLayer;
            return host!=null && host.Mission==Mission && host.IsActive && !host.IsFocusLost && !host.IsPaused &&
                !host.IsPhotoModeEnabled && !MBCommon.IsPaused && !InformationManager.IsAnyInquiryActive() &&
                !((IMissionScreen)host).GetDisplayDialog() && (focus==null||!focus.IsFocusedOnInput()) &&
                Game.Current!=null&&Game.Current.GameStateManager!=null&&
                !Game.Current.GameStateManager.ActiveStateDisabledByUser;
        }
        private void CloseTab()
        {
            if(tab!=null){tab.Dispose();tab=null;}
            requested=false;
        }
        private void EndLineup()
        {
            queued=null;intendedTeam=null;intendedMain=null;waiting=0f;tabFailed=false;
            CloseTab();NativeOrders.Shutdown();
        }
        internal void PumpDeployment()
        {
            try
            {
                if(board!=null || !PlanningValid())
                {
                    if(tab!=null)CloseTab();
                    return;
                }
                if(!KeysSafe())return;
                bool ctrl=Input.IsKeyDown(InputKey.LeftControl)||Input.IsKeyDown(InputKey.RightControl);
                if(requested||(ctrl&&(Input.IsKeyPressed(InputKey.M)||Input.IsKeyPressed(InputKey.P))))
                {
                    CloseTab();OpenPlan(true);return;
                }
                if(tab==null&&!tabFailed)
                {
                    var label=queued==null?"扩展编队    Ctrl + M":"已安排 "+queued.Rows.Count+" 队    Ctrl + M 修改";
                    tab=DeployTab.Attach(label,()=>requested=true);
                    if(tab==null){tabFailed=true;Notify("部署时按 Ctrl + M 设置扩展队。",Colors.Cyan);}
                }
            }
            catch(Exception ex){Debug.Print("[YiGuFormations] Deploy tab "+ex);CloseTab();tabFailed=true;}
        }
        private void OpenPlan(bool deployment)
        {
            var team=Mission.PlayerTeam;var main=Mission.MainAgent;
            if(battle==null||!battle.IsCurrent(team,main))battle=new BattleOrders(team,main);
            if(!battle.LayoutOK()){Notify("原版队列结构已变化，暂不能部署扩展队。",Colors.Yellow);return;}
            try
            {
                var view=new PlanVM(battle,deployment,deployment?queued:null,PlanStore.User(),lastSlot,
                    apply=>{if(board!=null)board.Request(apply);});
                board=OrdersWindow.Open(Mission,view,
                    ()=>deployment?(PlanningValid()&&Mission.PlayerTeam==team&&Mission.MainAgent==main):BoardValid(),
                    accept=>{
                        board=null;lastSlot=view.Slot;
                        if(!accept||closed)return;
                        if(view.ClearPending){queued=null;Notify("已撤销本场待部署的扩展队。",Colors.Cyan);return;}
                        if(deployment&&!PlanningValid())return;
                        if(!deployment&&!BoardValid())return;
                        QueuePlan(view.Draft);
                        if(deployment)Notify("本场已安排 "+queued.Rows.Count+" 支扩展队，开始战斗后执行。",Colors.Green);
                    },null,view.Wheel,"YiGuLineup");
                if(board!=null)return;
            }
            catch(Exception e){Debug.Print("[YiGuFormations] Open plan "+e);}
            Notify("不能打开编队预设，请先完成原版界面正在进行的操作。",Colors.Yellow);
        }
        private bool SpecialTick(bool ctrl,bool oldKey,float dt)
        {
            if(Mission==null||Mission!=Mission.Current||closed)return true;
            if(Mission.Mode==MissionMode.Deployment)return true;
            if(Mission.IsMissionEnding||Mission.MissionIsEnding||GameNetwork.IsMultiplayerOrReplay)
            {queued=null;pending=null;NativeOrders.Reset(false);return true;}
            if(CommitPlan(dt))return true;
            if(NativeOrders.Page!=0)NativeOrders.Maintain(battle,CanCommand(),dt);
            if(pending!=null)return false;
            bool planKey=ctrl&&Input.IsKeyPressed(InputKey.P);
            bool pg=Input.IsKeyPressed(InputKey.PageDown),back=Input.IsKeyPressed(InputKey.PageUp);
            bool home=Input.IsKeyPressed(InputKey.Home);
            if(!pg&&!back&&!home&&!planKey&&!oldKey)return false;
            if(!CanCommand()||!KeysSafe())return !oldKey;
            if(planKey||oldKey)
            {
                NativeOrders.Reset(true);
                if(planKey){OpenPlan(false);return true;}
                return false;
            }
            if(battle!=null&&(battle.HasSquads||NativeOrders.Page!=0))
            {
                NativeOrders.Switch(battle,home?0:pg?1:-1);
                return true;
            }
            return false;
        }
#endif
    }

#if !SIMULATION
    public sealed class DeployTab:ViewModel,IDisposable
    {
        private Action click;
        private MissionScreen host;
        private GauntletLayer layer;
        private GauntletMovieIdentifier movie;
        [DataSourceProperty] public string Caption {get;private set;}
        public void ExecuteOpen(){if(click!=null)click();}
        internal static DeployTab Attach(string label,Action open)
        {
            var a=new DeployTab{Caption=label,click=open,host=ScreenManager.TopScreen as MissionScreen};
            if(a.host==null)return null;
            try
            {
                a.layer=new GauntletLayer("YiGuDeployTab",3400,false);
                a.host.AddLayer(a.layer);
                a.movie=a.layer.LoadMovie("YiGuDeployTab",a);
                if(a.movie==null||a.movie.Movie==null||!a.movie.Movie.IsLoaded)throw new InvalidOperationException("Deployment tab failed");
                return a;
            }
            catch{a.Dispose();throw;}
        }
        public void Dispose()
        {
            click=null;
            if(layer==null)return;
            try{if(movie!=null&&!layer.IsFinalized)layer.ReleaseMovie(movie);}
            catch(Exception e){Debug.Print(e.ToString());}
            try{if(host!=null&&!host.IsFinalized&&host.HasLayer(layer))host.RemoveLayer(layer);}
            catch(Exception e){Debug.Print(e.ToString());}
            movie=null;layer=null;host=null;OnFinalize();
        }
    }
#endif
}
