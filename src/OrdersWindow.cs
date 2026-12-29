using System;
using TaleWorlds.Core;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.Screens;
using TaleWorlds.MountAndBlade.ViewModelCollection;
using TaleWorlds.ScreenSystem;

namespace YiGuFormations
{
    // A window owns one layer and one game-state disable request. It never
    // toggles the global engine pause or clears another view's disable request.
    internal sealed class OrdersWindow : IDisposable
    {
        private string MovieName="YiGuOrders";
        private const string BoardId="OrdersBoard";
        private static OrdersWindow active;
        private readonly Mission mission;
        private readonly ViewModel model;
        private readonly Func<bool> stillValid;
        private readonly Action<bool> ended;
        private readonly Action<InputKey> key;
        private readonly Action<float,float,bool> wheel;
        private GameStateManager manager;
        private MissionState state;
        private MissionScreen host;
        private GauntletLayer layer;
        private GauntletMovieIdentifier movie;
        private ScreenLayer prior;
        private bool paused, disposed, requested, submit, firstFrame=true;

        private OrdersWindow(Mission mission,ViewModel model,Func<bool> stillValid,Action<bool> ended,
                             Action<InputKey> key,Action<float,float,bool> wheel)
        {
            this.mission=mission;
            this.model=model;
            this.stillValid=stillValid;
            this.ended=ended;
            this.key=key;
            this.wheel=wheel;
        }

        internal static OrdersWindow Open(Mission mission,ViewModel model,Func<bool> stillValid,
                                          Action<bool> ended,Action<InputKey> key,Action<float,float,bool> wheel,
                                          string movieName="YiGuOrders")
        {
            var window=new OrdersWindow(mission,model,stillValid,ended,key,wheel);
            window.MovieName=movieName;
            try
            {
                if(active==null && window.Show())
                {
                    active=window;
                    return window;
                }
            }
            catch(Exception e){Log(e);}
            window.Dispose();
            return null;
        }

        private bool Current()
        {
            return !disposed && mission!=null && Mission.Current==mission &&
                !mission.MissionIsEnding && !mission.IsMissionEnding && !GameNetwork.IsMultiplayerOrReplay &&
                Game.Current!=null && Game.Current.GameStateManager==manager && manager.ActiveState==state &&
                state!=null && state.CurrentMission==mission && !state.Paused && !MBCommon.IsPaused &&
                host!=null && ScreenManager.TopScreen==host && host.Mission==mission &&
                host.IsActive && !host.IsPaused && !host.IsFinalized &&
                !host.IsPhotoModeEnabled && (stillValid==null || stillValid());
        }

        private bool Show()
        {
            if(Game.Current==null || model==null)return false;
            manager=Game.Current.GameStateManager;
            if(manager==null || manager.ActiveStateDisabledByUser)return false;
            state=manager.ActiveState as MissionState;
            host=ScreenManager.TopScreen as MissionScreen;
            prior=ScreenManager.FocusedLayer;
            if(!Current() || host.IsFocusLost || InformationManager.IsAnyInquiryActive() ||
                ((IMissionScreen)host).GetDisplayDialog() || (prior!=null && prior.IsFocusedOnInput()) ||
                !UIResourceManager.WidgetFactory.IsCustomType(MovieName))return false;

            layer=new GauntletLayer(MovieName,4450,false){IsFocusLayer=true};
            layer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
            host.AddLayer(layer);
            movie=layer.LoadMovie(MovieName,model);
            if(movie==null || movie.Movie==null || !movie.Movie.IsLoaded || movie.Movie.RootWidget==null)
                throw new InvalidOperationException("YiGuOrders failed to load.");
            layer.InputRestrictions.SetInputRestrictions();
            ScreenManager.TrySetFocus(layer);
            if(ScreenManager.FocusedLayer!=layer)return false;
            manager.RegisterActiveStateDisableRequest(this);
            paused=true;
            return true;
        }

        // A Gauntlet button may still be dispatching to the VM. Defer tearing
        // down its movie and delivering the result until the application tick.
        internal void Request(bool submit)
        {
            if(disposed || requested)return;
            this.submit=submit;
            requested=true;
        }

        // GameStateManager sends MissionState only idle ticks while the window
        // is open. SubModule.OnApplicationTick still runs after the state tick.
        internal static void Pump()
        {
            var window=active;
            if(window==null)return;
            try
            {
                if(window.Tick())return;
            }
            catch(Exception e){Log(e);window.submit=false;}
            if(window.disposed)return;
            bool accepted=window.requested && window.submit;
            window.Dispose();
            if(window.ended!=null)
            {
                try {window.ended(accepted);}
                catch(Exception e){Log(e);}
            }
        }

        private bool Tick()
        {
            if(!Current() || layer==null || !layer.IsActive || layer.IsFinalized || !host.HasLayer(layer) ||
                movie.Movie==null || !movie.Movie.IsLoaded || movie.Movie.RootWidget==null ||
                InformationManager.IsAnyInquiryActive())
            {
                submit=false;
                return false;
            }
            // The native focus-loss pause menu sees our disable request and
            // stands down. Keep that request while the game is in the background.
            if(host.IsFocusLost){firstFrame=true;return true;}
            if(ScreenManager.FocusedLayer==null)ScreenManager.TrySetFocus(layer);
            if(ScreenManager.FocusedLayer!=layer){submit=false;return false;}
            if(requested)return false;
            // Never replay the Ctrl+M/N that created this window.
            if(firstFrame){firstFrame=false;return true;}
            var input=layer.Input;
            if(input.IsHotKeyReleased("Exit") || input.IsHotKeyReleased("ToggleEscapeMenu") ||
                input.IsKeyReleased(InputKey.Escape))
            {
                // Leave the focus mask in place through the Esc release frame.
                var picker=model as TroopPickerVM;
                if(picker!=null&&picker.Back())return true;
                Request(false);
                return true;
            }
            if(input.IsKeyDown(InputKey.LeftAlt) || input.IsKeyDown(InputKey.RightAlt))return true;
            bool editing=layer.IsFocusedOnInput();
            if(input.IsKeyDown(InputKey.LeftControl) || input.IsKeyDown(InputKey.RightControl))
            {
                if(!editing && key!=null)
                {
                    if(input.IsKeyPressed(InputKey.M))key(InputKey.M);
                    else if(input.IsKeyPressed(InputKey.N))key(InputKey.N);
                }
                return true;
            }
            if(!editing && key!=null)
            {
                for(int i=0;i<Keys.Length;i++)
                    if(input.IsKeyPressed(Keys[i])){key(Keys[i]);return true;}
                for(int i=0;i<Controller.Length;i++)
                    if(input.IsKeyPressed(Controller[i])){key(Equivalent[i]);return true;}
            }
            float delta=input.GetDeltaMouseScroll();
            if(wheel!=null && delta!=0f)
            {
                var board=movie.Movie.RootWidget.FindChild(BoardId,true);
                if(board!=null && board.Size.X>0 && board.Size.Y>0)
                {
                    var mouse=layer.UIContext.EventManager.MousePosition;
                    var pos=board.GlobalPosition;
                    float x=(mouse.X-pos.X)*1720f/board.Size.X;
                    float y=(mouse.Y-pos.Y)*960f/board.Size.Y;
                    if(x>=0 && x<1720 && y>=0 && y<960)wheel(x,y,delta<0);
                }
            }
            return true;
        }

        private static readonly InputKey[] Keys={
            InputKey.Up,InputKey.Down,InputKey.Left,InputKey.Right,InputKey.PageUp,InputKey.PageDown,
            InputKey.Tab,InputKey.Enter,InputKey.Space,InputKey.D1,InputKey.D2,InputKey.D3,InputKey.D4,
            InputKey.D5,InputKey.D6,InputKey.D7,InputKey.D8,InputKey.Q,InputKey.W,InputKey.E,InputKey.R,
            InputKey.A,InputKey.S,InputKey.D,InputKey.F,InputKey.Z,InputKey.X,InputKey.C,InputKey.V,
            InputKey.B,InputKey.G,InputKey.H,InputKey.T,InputKey.D0,InputKey.BackSpace};
        // Leave confirm/cancel to the engine: the configured confirm button
        // also generates a pointer click, so mapping it here would execute twice.
        private static readonly InputKey[] Controller={
            InputKey.ControllerLUp,InputKey.ControllerLDown,InputKey.ControllerLLeft,InputKey.ControllerLRight,
            InputKey.ControllerLBumper,InputKey.ControllerRBumper,InputKey.ControllerRLeft,InputKey.ControllerRUp,
            InputKey.NumpadEnter};
        private static readonly InputKey[] Equivalent={
            InputKey.Up,InputKey.Down,InputKey.Left,InputKey.Right,InputKey.PageUp,InputKey.PageDown,
            InputKey.Space,InputKey.Tab,InputKey.Enter};

        private static void Log(Exception e){Debug.Print("[YiGuFormations] Orders window: "+e);}
        private static void Release(Action action)
        {
            try {action();}catch(Exception e){Log(e);}
        }
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            if(active==this)active=null;
            if(layer!=null)
            {
                Release(()=>layer.InputRestrictions.ResetInputRestrictions());
                Release(()=>{layer.IsFocusLayer=false;ScreenManager.TryLoseFocus(layer);});
                Release(()=>{if(movie!=null && !layer.IsFinalized)layer.ReleaseMovie(movie);});
                Release(()=>{if(!layer.IsFinalized && !host.IsFinalized && host.HasLayer(layer))host.RemoveLayer(layer);});
                Release(()=>{
                    if(ScreenManager.TopScreen==host && ScreenManager.FocusedLayer==null && prior!=null &&
                        prior.IsActive && !prior.IsFinalized && host.HasLayer(prior))ScreenManager.TrySetFocus(prior);
                });
            }
            if(paused)Release(()=>manager.UnregisterActiveStateDisableRequest(this));
            if(model!=null)Release(model.OnFinalize);
        }
    }
}
