using System;
using System.Runtime.InteropServices;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 收集什么、几个，写在关卡里给这一组的要求上，见 <see cref="GroupGoal"/>。自己怎么打都不会少，收集够了才死亡，所以自己的爆炸这些效果会发动。
    /// </summary>
    [Serializable, Component("棋子目标", "该组件允许同一组的棋子在关卡里配置要收集什么、几个，收集够了就一起被消除。"), Requires(typeof(PieceGroup))]
    public struct PieceGoal
    {
        /// <summary>关卡里能给它写哪几种，读关卡时检查。</summary>
        [Field("能收集哪些")] public PieceSet Allowed;
        /// <summary>同组的每一颗都一样。每变一次都有 <see cref="EventKind.Collected"/>。</summary>
        [NonSerialized] public CollectsLeft Left;
    }

    /// <summary>这一组的每一条要求还差几个，先后和 <see cref="GroupGoal.Collects"/> 一样。</summary>
    public struct CollectsLeft
    {
        /// <summary>一组最多写几条。不够了就在下面多加几个 int。</summary>
        public const int Most = 8;

#pragma warning disable CS0169   // 只当成一排 int 来读写
        int a, b, c, d, e, f, g, h;
#pragma warning restore CS0169

        /// <param name="line">第几条，从 0 数。</param>
        public int this[int line] { get => Lines[line]; internal set => Lines[line] = value; }

        /// <summary>每一条都够了。</summary>
        public bool IsDone
        {
            get
            {
                foreach (int left in Lines) if (left > 0) return false;
                return true;
            }
        }

        Span<int> Lines => MemoryMarshal.Cast<CollectsLeft, int>(MemoryMarshal.CreateSpan(ref this, 1));
    }
}
