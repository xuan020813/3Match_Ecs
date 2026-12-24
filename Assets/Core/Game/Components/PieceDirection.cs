using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Flags]
    public enum Directions
    {
        None = 0,
        [Label("上")] Up = 1,
        [Label("下")] Down = 2,
        [Label("左")] Left = 4,
        [Label("右")] Right = 8,
    }

    /// <summary>它自己没有效果，只给别的组件读。没有设就是朝上，不随机。</summary>
    [Serializable, Component("方向-四向", "该组件允许棋子朝上、下、左、右中的一边，在关卡里每颗单独设，没有设就是朝上。它自己没有效果，只给别的组件看。")]
    public struct PieceDirection
    {
        /// <summary>这一颗朝哪边，只会是其中一种。</summary>
        [NonSerialized, Opening("开局朝向", "朝上")] public Directions Value;
    }
}
