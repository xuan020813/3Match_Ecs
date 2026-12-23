using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>以棋子为中心的一片长方形，例如 5×5。</summary>
    [Serializable]
    public struct Area
    {
        public Area(int width, int height) { Width = width; Height = height; }
        public int Width;
        public int Height;
        public override string ToString() => Width + "x" + Height;
    }

    /// <summary>玩家点它就引爆：对自己发起一次伤害为 1 的技能攻击。</summary>
    [Serializable, Component("可点击引爆"), Requires(typeof(Health))]
    public struct DetonateOnClick { }

    /// <summary>玩家把它换到新位置就引爆，不用连成线。</summary>
    [Serializable, Component("交换时引爆"), Requires(typeof(Health), typeof(Swappable))]
    public struct DetonateOnSwap { }

    /// <summary>死亡时，对周围一片发起技能攻击。</summary>
    [Serializable, Component("死亡时攻击"), Requires(typeof(Health))]
    public struct AttackOnDeath
    {
        [Field("范围")] public Area Area;
        [Field("伤害", Min = 1)] public int Damage;
    }
}
