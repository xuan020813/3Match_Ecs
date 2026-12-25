using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>没了的时候放的特效，可以每种颜色不一样：死亡、被吃掉、自己离场都放。没有血量的也会这样没，所以每个棋子都有。</summary>
    [DisallowMultipleComponent, Label("死亡")]
    public sealed class DeathView : PieceViewPart
    {
        /// <summary>另外再放一个。没有写的条件不看。</summary>
        [Serializable]
        public struct Row
        {
            [SerializeField] Directions direction;
            [SerializeField] Colors color;
            [Tooltip("那一边没有连着的才放")]
            [SerializeField] Directions open;
            [Tooltip("整片有这么多格时才放，而且整片只放一次，放在正中；−1 是不管几格。0 就是每一颗各放各的")]
            [SerializeField] int whole;
            [SerializeField] GameObject fx;
            [Tooltip("离自己的正中多远，单位是格")]
            [SerializeField] Vector2 offset;

            public GameObject Fx => fx;
            /// <summary>放在离自己多远，不合适就是 null。</summary>
            internal Vector3? PlaceFor(Traits traits, in Joined joined)
            {
                if ((direction != Directions.None && direction != traits.Direction) || (color != Colors.None && color != traits.Color) || (open & joined.Sides) != 0) return null;
                return whole == 0 ? (Vector3)offset : joined.Center != null && (whole < 0 || whole == joined.Count) ? joined.Center + (Vector3)offset : null;
            }
        }

        [SerializeField, Label("死亡特效"), CanBeEmpty] GameObject fx;
        [SerializeField, Label("按颜色（没配的用上面那个）")] ByColor<GameObject> fxByColor;
        [SerializeField, Label("速度"), Min(0.01f)] float speed = 1f;
        [Tooltip("有朝向的棋子：特效画的是朝哪边，别的朝向就照着转；占得长的，放在最前面那一格。不选就不转，放在正中")]
        [SerializeField, Label("特效画的朝向"), CanBeEmpty] Directions drawn;
        [SerializeField, Label("另外再放")] List<Row> more = new List<Row>();
        [Tooltip("演完以后才算死亡，格子才空出来")]
        [SerializeField, Label("死前先演多久"), Min(0f)] float before;
        [SerializeField, Label("死前本体播什么"), CanBeEmpty] AnimationClip clip;
        [Tooltip("整片一起死亡时，别的几颗保持原样")]
        [SerializeField, Label("只有挨打的那颗播")] bool hitOnly;
        [SerializeField, Label("特效一开始演就放")] bool early;
        [Tooltip("例如往前开走的：不等它演完，上面的就能掉下来")]
        [SerializeField, Label("一开始演就空出格子")] bool frees;

        Traits traits;
        Colors wanted;   // 自己没有颜色，要收集的有颜色，就跟着它
        bool acted;      // 死前那一段演过了
        Joined joined;

        public bool Frees => frees;

        public override void OnShow(PieceDef piece, Traits newTraits, int health) => (traits, wanted, acted, joined) = (newTraits, Colors.None, false, default);
        public override void OnRecolored(Traits newTraits) => traits = newTraits;
        public override void OnJoined(Joined newJoined) => joined = newJoined;
        public override void OnGoal(IReadOnlyList<Collect> collects, IReadOnlyList<int> left, GoalPlace? place) => wanted = collects.Count > 0 ? collects[0].Color : Colors.None;

        public override float SecondsBeforeDying(FxPool pool) => before;

        public override void OnDying(bool hit, FxPool pool)
        {
            acted = before > 0f;
            if (clip != null && View.Look != null && (hit || !hitOnly)) View.Look.Perform(clip);
            if (acted && early) Play(pool);
        }

        public override bool OnDied(FxPool pool) => acted && early || Play(pool) || acted && clip != null;

        bool Play(FxPool pool)
        {
            var now = traits.Color == Colors.None ? new Traits(wanted, traits.Axis, traits.Direction) : traits;
            var shown = fxByColor[now.Color] != null ? fxByColor[now.Color] : fx;
            if (shown != null) Turned(pool.Play(shown, speed, transform.localPosition + (drawn == Directions.None ? Vector3.zero : View.Front)), shown, now);
            bool played = shown != null;
            foreach (var row in more)
            {
                if (row.Fx == null || !(row.PlaceFor(now, joined) is Vector3 place)) continue;
                Turned(pool.Play(row.Fx, speed, transform.localPosition + place), row.Fx, now);
                played = true;
            }
            return played;
        }

        /// <summary>跟着朝向转。写明了只在哪个朝向放的，也一样转。</summary>
        void Turned(GameObject instance, GameObject prefab, Traits now) => instance.transform.localRotation = Facing.Turn(drawn, now.Direction) * prefab.transform.localRotation;

        public override void PrepareFx(FxPool pool, int each)
        {
            if (fx != null) pool.Prepare(fx, speed, each);
            foreach (var one in fxByColor.All) if (one != null) pool.Prepare(one, speed, each);
            foreach (var row in more) if (row.Fx != null) pool.Prepare(row.Fx, speed, each);
        }
    }
}
