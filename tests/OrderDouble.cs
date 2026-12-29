using TaleWorlds.Library;
using TaleWorlds.Engine;

namespace TaleWorlds.Engine
{
    public struct WorldPosition
    {
        public bool IsValid;
        public Vec3 Point;
        public Vec2 AsVec2 {get{return new Vec2(Point.x,Point.y);}}
        public void SetVec2(Vec2 p){Point=new Vec3(p.x,p.y,Point.z);}
        public static WorldPosition Invalid { get { return default(WorldPosition); } }
        public WorldPosition(Scene scene, Vec3 position) { Point = position; IsValid = true; }
    }

    public class Scene
    {
        public bool Hit = true;
        public bool RayCastForClosestEntityOrTerrain(Vec3 start, Vec3 end, out float distance, out Vec3 hit)
        {
            distance = 15f; hit = new Vec3(20f, 30f, 2f);
            return Hit;
        }
    }
}

namespace TaleWorlds.MountAndBlade
{
    public enum ArrangementOrder
    {
        ArrangementOrderLine, ArrangementOrderLoose, ArrangementOrderSquare,
        ArrangementOrderShieldWall, ArrangementOrderCircle
    }
    public enum FiringOrder { FiringOrderFireAtWill, FiringOrderHoldYourFire }
    public enum RidingOrder { RidingOrderFree }
    public enum FacingOrder { FacingOrderLookAtEnemy }
    public struct MovementOrder
    {
        public string Name;
        public WorldPosition Target;
        public Agent Leader;
        private static MovementOrder Order(string name) { return new MovementOrder { Name = name }; }
        public static readonly MovementOrder MovementOrderCharge = Order("charge");
        public static readonly MovementOrder MovementOrderStop = Order("hold");
        public static readonly MovementOrder MovementOrderAdvance = Order("advance");
        public static readonly MovementOrder MovementOrderFallBack = Order("back");
        public static MovementOrder MovementOrderFollow(Agent a)
        {
            return new MovementOrder { Name = "follow", Leader = a };
        }
        public static MovementOrder MovementOrderMove(WorldPosition p)
        {
            return new MovementOrder { Name = "move", Target = p };
        }
    }
}
