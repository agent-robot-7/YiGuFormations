// Only the battle, agent and keyboard parts are simulated. The dialogs, enums
// and event dispatch come from the player's actual TaleWorlds.Core and Library.
using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Engine;

namespace TaleWorlds.InputSystem
{
    public enum InputKey { M, N, LeftControl, RightControl }
    public static class Input
    {
        public static bool Press;
        public static bool Orders;
        public static bool IsKeyDown(InputKey key) { return Press && key == InputKey.LeftControl; }
        public static bool IsKeyPressed(InputKey key) { return Press && key == (Orders ? InputKey.N : InputKey.M); }
    }
}

namespace TaleWorlds.MountAndBlade
{
    public static class GameNetwork { public static bool IsMultiplayerOrReplay; }
    public class MBSubModuleBase
    {
        public virtual void OnMissionBehaviorInitialize(Mission m) { }
    }
    public class MissionLogic
    {
        public Mission Mission;
        public virtual void OnMissionTick(float dt) { }
        public virtual void OnRemoveBehavior() { }
        public virtual void OnClearScene() { }
    }
    public class Mission
    {
        public static Mission Current;
        public Team PlayerTeam = new Team();
        public Scene Scene = new Scene();
        public bool CanMove = true;
        public bool IsOrderPositionAvailable(ref WorldPosition p, Team t) { return CanMove && t == PlayerTeam && p.IsValid; }
        public MatrixFrame GetCameraFrame() { return MatrixFrame.Identity; }
        public MissionLogic Behavior;
        public Agent MainAgent;
        public MissionMode Mode = MissionMode.Battle;
        public bool IsFieldBattle = true, IsSiegeBattle, IsSallyOutBattle, IsNavalBattle,
                    IsNavalRaidBattle, IsTeleportingAgents, IsMissionEnding, MissionIsEnding;
        public Mission()
        {
            MainAgent = new Agent { Team = PlayerTeam, IsPlayerControlled = true, IsPlayerUnit = true };
            PlayerTeam.PlayerOrderController.Owner = MainAgent;
            foreach (Formation f in PlayerTeam.Slots) f.PlayerOwner = MainAgent;
        }
        public T GetMissionBehavior<T>() where T : class { return Behavior as T; }
        public void AddMissionBehavior(MissionLogic b)
        {
            if (Behavior != null) throw new Exception("Behavior added twice");
            Behavior = b;
            b.Mission = this;
        }
    }
    public class Team
    {
        public readonly List<Agent> ActiveAgents=new List<Agent>();
        public Agent GeneralAgent;
        public bool IsPlayerGeneral = true;
        public OrderController PlayerOrderController = new OrderController();
        public Formation[] Slots;
        public List<Formation> FormationsIncludingSpecialAndEmpty, FormationsIncludingEmpty;
        public void TriggerOnFormationsChanged(Formation f)
        {
            if (Slots[f.Index] != f) throw new Exception("Touched off-bar card");
        }
        public Team()
        {
            Slots = Enumerable.Range(0, 10).Select(i => new Formation { Team = this, Index = i }).ToArray();
            FormationsIncludingSpecialAndEmpty = Slots.ToList();
            FormationsIncludingEmpty = Slots.Take(8).ToList();
        }
        public Formation GetFormation(FormationClass c) { return Slots[(int)c]; }
    }
    public class Formation
    {
        public Formation() { }
        public Formation(Team team, int index)
        {
            if (index < 0 || index >= 8) throw new Exception("Invalid native number");
            Team = team;
            Index = index;
        }
        public override int GetHashCode() { return Index; }
        public Vec2 Direction;
        public int UnitSpacing;
        public MovementOrder Move;
        public ArrangementOrder Shape;
        public FiringOrder FiringOrder;
        public RidingOrder RidingOrder;
        public FacingOrder FacingOrder;
        public int TransferDepth;
        public void SetMovementOrder(MovementOrder move) { Move = move; }
        public void SetArrangementOrder(ArrangementOrder shape) { Shape = shape; }
        public void SetFiringOrder(FiringOrder fire) { FiringOrder = fire; }
        public void SetRidingOrder(RidingOrder ride) { RidingOrder = ride; }
        public void SetFacingOrder(FacingOrder facing) { FacingOrder = facing; }
        public void SetPositioning(WorldPosition position, Vec2 direction, int space)
        {
            if (!position.IsValid) throw new Exception("Bad initial point");
            Direction = direction; UnitSpacing = space;
        }
        public void OnMassUnitTransferStart() { if (++TransferDepth != 1) throw new Exception("Transfer nesting"); }
        public void OnMassUnitTransferEnd() { if (--TransferDepth != 0) throw new Exception("Unbalanced transfer"); }
        public int Index;
        public Team Team;
        public Agent Captain;
        private Agent playerOwner;
        public Agent PlayerOwner
        {
            get { return playerOwner; }
            set { playerOwner = value; IsAIControlled = value == null; }
        }
        public FormationClass FormationIndex { get { return (FormationClass)Index; } }
        public bool IsAIControlled, IsPlayerTroopInFormation, IsConvenientForTransfer = true;
        public List<Agent> Units = new List<Agent>();
        public int CountOfUnits { get { return Units.Count; } }
        public void ApplyActionOnEachUnit(Action<Agent> visit) { foreach (Agent a in Units) visit(a); }
        public void SetControlledByAI(bool value, bool force) { IsAIControlled = value; }
    }
    public class OrderController
    {
        public Agent Owner;
        public int Calls;
        public List<Formation> SelectedFormations = new List<Formation>();
        public bool IsFormationSelectable(Formation f) { return f.PlayerOwner == Owner && f.CountOfUnits > 0; }
        public void ClearSelectedFormations() { SelectedFormations.Clear(); }
        public void SelectFormation(Formation f) { if (IsFormationSelectable(f)) SelectedFormations.Add(f); }
        public void DeselectFormation(Formation f) { SelectedFormations.Remove(f); }
        public void TransferUnitWithPriorityFunction(Formation target, int n, bool shield, bool spear,
            bool thrown, bool heavy, bool ranged, bool mounted, bool skipBanner, List<Agent> excluded)
        {
            Calls++;
            Formation source = SelectedFormations.Single();
            // Reverse enumeration makes "just take n" visibly different from an identity filter.
            var allowed = source.Units.AsEnumerable().Reverse().Where(a =>
                !excluded.Contains(a) && (!skipBanner || a.Banner == null)).ToList();
            if (allowed.Count != n || target == source || target.PlayerOwner != Owner)
                throw new Exception("Unsafe transfer");
            foreach (var a in allowed)
            {
                a.Formation = target;
            }
        }
    }
    public class Description
    {
        public string StringId, Name;
        public int Tier=1;
        public string CultureId, CultureName;
    }
    public class Agent
    {
        public int ServiceNo;
        public string ServiceName, ServiceTitle;
        public bool IsHuman = true, IsAIControlled = true, Active = true;
        public bool IsPlayerUnit, IsPlayerControlled, IsHero, IsDetachedFromFormation, IsUsingGameObject,
                    IsRunningAway, Retreat, HasMount, HasShieldCached;
        public int Index;
        public Team Team;
        private Formation formation;
        public bool RejectTransfer;
        public Formation Formation
        {
            get { return formation; }
            set
            {
                if (RejectTransfer) throw new InvalidOperationException("Test transfer failure");
                if (formation != null)
                {
                    formation.Units.Remove(this);
                    if(formation.Captain==this)formation.Captain=null;
                    if (formation.CountOfUnits == 0) formation.IsAIControlled = true;
                }
                formation = value;
                if (formation != null) formation.Units.Add(this);
            }
        }
        public WorldPosition GetWorldPosition() { return new WorldPosition(Mission.Current.Scene, new Vec3(1, 1, 1)); }
        public Description Character;
        public object Banner;
        public MissionWeapon[] Equipment = new MissionWeapon[4];
        public bool IsActive() { return Active; }
        public bool IsRetreating() { return Retreat; }
    }
    public struct MissionWeapon
    {
        public Description Item;
        public WeaponClass[] Usages;
        public bool IsEmpty { get { return Item == null; } }
        public bool HasAnyUsageWithWeaponClass(WeaponClass cls) { return Usages.Contains(cls); }
    }
}
