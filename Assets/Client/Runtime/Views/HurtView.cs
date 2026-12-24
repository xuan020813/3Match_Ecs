using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>挨了一下还没有死亡，放什么特效。打完还剩几点血，各配各的；本体自己的动画在外观里配。</summary>
    [ViewOf(typeof(Health)), DisallowMultipleComponent, Label("挨打")]
    public sealed class HurtView : PieceViewPart
    {
        [Serializable]
        public struct Row
        {
            [Tooltip("打完正好还剩这么多血；0 是每一下都放，−1 是打空了还留着的。同一个数可以写几行")]
            [SerializeField] int left;
            [SerializeField] GameObject fx;
            [Tooltip("离自己的正中多远，单位是格")]
            [SerializeField] Vector2 offset;

            public GameObject Fx => fx;
            public Vector3 Offset => offset;
            public bool Suits(int now) => left == 0 || Mathf.Max(0, left) == now;
        }

        [SerializeField, Label("打完剩几点血，放什么（0 是每一下，−1 是打空了）")] List<Row> rows = new List<Row>();
        [SerializeField, Label("速度"), Min(0.01f)] float speed = 1f;

        public override void OnHurt(int left, FxPool fx)
        {
            foreach (var row in rows)
                if (row.Fx != null && row.Suits(left)) fx.Play(row.Fx, speed, transform.localPosition + row.Offset);
        }

        public override void PrepareFx(FxPool pool, int each) { foreach (var row in rows) if (row.Fx != null) pool.Prepare(row.Fx, speed, 1); }
    }
}
