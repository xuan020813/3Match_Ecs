using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 比较两个终点时比什么。只看棋子已有的数据，不认具体是哪种棋子，所以新做的棋子不用另外配。
    /// 加一项时，<see cref="SeekOrder"/> 也要多留一个位置。
    /// </summary>
    public enum SeekRule
    {
        None = 0,
        [Label("覆盖物", "伤害范围里，在覆盖层的格子越多越好")] Cover = 1,
        [Label("障碍", "伤害范围里，不可匹配也不能触发的格子越多越好，覆盖物也算")] Obstacle = 2,
        [Label("只吃爆炸", "伤害范围里，只能靠爆炸打掉的格子越多越好")] ExplosionOnly = 3,
        [Label("血量最少", "落点那格的棋子，血量越少越好")] LowestHealth = 4,
        [Label("关卡目标", "伤害范围里，打中了能推进关卡目标的格子越多越好。已经完成的目标不看；棋子下面的地面是目标，又打得到，也算；草地没有铺满时，有水的格子也算")] Goal = 5,
        [Label("间接推进", "伤害范围里，打掉了能帮上忙的格子越多越好：要掉到出口的棋子会落过的格，消除了能让它往上走一格的棋子，还有同组要收集的棋子")] Indirect = 6,
    }

    /// <summary>几项 <see cref="SeekRule"/> 的先后：前一项分不出才比下一项。每项最多出现一次，空位都在最后。</summary>
    [Serializable]
    public struct SeekOrder
    {
        public const int Length = 6;
        public SeekRule First, Second, Third, Fourth;
        [AddedLater] public SeekRule Fifth, Sixth;

        public SeekOrder(IReadOnlyList<SeekRule> rules)
        {
            First = Second = Third = Fourth = Fifth = Sixth = SeekRule.None;
            for (int i = 0; i < rules.Count; i++) this[i] = rules[i];
        }

        /// <summary>从 0 数的第几项。</summary>
        public SeekRule this[int index]
        {
            readonly get
            {
                switch (index)
                {
                    case 0: return First;
                    case 1: return Second;
                    case 2: return Third;
                    case 3: return Fourth;
                    case 4: return Fifth;
                    case 5: return Sixth;
                    default: throw new ArgumentOutOfRangeException(nameof(index));
                }
            }
            set
            {
                switch (index)
                {
                    case 0: First = value; break;
                    case 1: Second = value; break;
                    case 2: Third = value; break;
                    case 3: Fourth = value; break;
                    case 4: Fifth = value; break;
                    case 5: Sixth = value; break;
                    default: throw new ArgumentOutOfRangeException(nameof(index));
                }
            }
        }

        /// <summary>去掉空位，按先后列出来。</summary>
        public readonly List<SeekRule> ToList()
        {
            var rules = new List<SeekRule>();
            for (int i = 0; i < Length; i++) if (this[i] != SeekRule.None) rules.Add(this[i]);
            return rules;
        }
    }

    /// <summary>
    /// 等这一步的爆炸和连锁都打完、棋子下落之前才选终点；有好几次时，前一次打完，后一次再选。
    /// </summary>
    [Serializable, Component("寻路", "该组件允许棋子被消除后飞向终点造成伤害，可以飞好几次。"), Requires(typeof(Health))]
    public struct Seek
    {
        [Field("终点规则")] public SeekOrder Order;
        [Field("次数", Min = 1, Max = 20)] public int Count;
        /// <summary>只能选一类。「溅射」是匹配带出来的，不能单独发出。</summary>
        [Field("伤害类型", One = true, Except = (int)DamageKinds.Splash)] public DamageKinds Kind;
        /// <summary>以终点那一格为中心。</summary>
        [Field("伤害范围")] public Area Area;
        [Field("伤害", Min = 1)] public int Damage;
        /// <summary>只飞向这几种，打不打得动、被盖住没有都不问；场上没有就不飞。空着就是凡是打得动的都能选。</summary>
        [Field("指定棋子", Optional = true)] public PieceSet Pieces;
        /// <summary>落点那一颗不看血量，直接消除。伤害范围里别的照常挨打。</summary>
        [Field("直接消除", Optional = true)] public YesNo Destroys;
    }
}
