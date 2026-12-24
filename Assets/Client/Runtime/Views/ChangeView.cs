using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>棋子没有挨打，也没有死亡，自己变了一下。</summary>
    public enum ChangeKind
    {
        [Label("回血")] Healed = 1,
        [Label("换色")] Recolored = 2,
        [Label("藏进东西")] Hid = 3,
        [Label("被拿出来")] Found = 4,
        [Label("清空了")] Cleared = 5,
        [Label("里面的跑走")] RanOut = 6,
    }

    /// <summary>回血、换色、藏东西这些时候放什么特效。样子怎么变过去，在外观的「变成这样」里配。</summary>
    [DisallowMultipleComponent, Label("变化")]
    public sealed class ChangeView : PieceViewPart
    {
        [Serializable]
        public struct Row
        {
            [SerializeField] ChangeKind when;
            [Tooltip("里面的往这边跑时才放；不选就不看")]
            [SerializeField] Directions way;
            [SerializeField] GameObject fx;

            public GameObject Fx => fx;
            public bool Suits(ChangeKind kind, Directions side) => when == kind && (way == Directions.None || way == side);
        }

        [SerializeField, Label("什么时候，放什么")] List<Row> rows = new List<Row>();

        public override void OnChanged(ChangeKind kind, Directions way, FxPool fx)
        {
            foreach (var row in rows) if (row.Suits(kind, way) && row.Fx != null) fx.PlayWith(View, row.Fx, 1f);
        }

        public override void PrepareFx(FxPool fx, int each) { foreach (var row in rows) if (row.Fx != null) fx.Prepare(row.Fx, 1f, 1); }
    }
}
