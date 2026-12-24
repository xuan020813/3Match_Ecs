using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 分横竖的棋子，横竖各长什么样。没有配的就用「公用」和别的卡片里的。
    /// <para>爆炸和寻路的特效也配在这里，由 <see cref="ExplosionView"/>、<see cref="SeekView"/> 来取，这样一个方向的东西都在一起。</para>
    /// </summary>
    [DisallowMultipleComponent, Label("方向-横竖"), ViewOf(typeof(PieceAxis))]
    public sealed class AxisView : PieceViewPart
    {
        [Header("没有配的，用「公用」和别的卡片里的")]
        [SerializeField, Label("主图")] ByAxis<Sprite> sprites;
        [SerializeField, Label("描边")] ByAxis<Sprite> outlines;
        [Tooltip("自己会动的主图，下面三行是它在各个时刻播哪一段")]
        [SerializeField, Label("本体动画")] ByAxis<GameObject> bodies;
        [Tooltip("停在它的最后一帧。空着就用特效自己的动画")]
        [SerializeField, Label("　平常"), CanBeEmpty] ByAxis<AnimationClip> rests;
        [SerializeField, Label("　生成"), CanBeEmpty] ByAxis<AnimationClip> mades;
        [SerializeField, Label("　落地"), CanBeEmpty] ByAxis<AnimationClip> lands;
        [SerializeField, Label("爆炸特效"), OnlyWith(typeof(ExplosionView))] ByAxis<GameObject> blasts;
        [SerializeField, Label("寻路飞行"), OnlyWith(typeof(SeekView))] ByAxis<GameObject> flyers;
        [SerializeField, Label("寻路落地"), OnlyWith(typeof(SeekView))] ByAxis<GameObject> hits;

        readonly Dictionary<Axes, Body> made = new Dictionary<Axes, Body>();   // 用到时才创建，以后留着
        Axes shown;

        sealed class Body
        {
            public FxClipPlayer Player;
            public AnimationClip Own;   // 特效自己的动画，换过以后就看不出来了
        }

        internal ByAxis<GameObject> Blasts => blasts;
        internal ByAxis<GameObject> Flyers => flyers;
        internal ByAxis<GameObject> Hits => hits;

        public override bool GivesLook => HasBody(shown);

        public override void OnShow(PieceDef piece, Traits traits)
        {
            shown = traits.Axis;
            View.Dress(sprites[shown], outlines[shown]);
            var body = BodyOf(shown);
            foreach (var one in made.Values) one.Player.gameObject.SetActive(one == body);
            if (body != null) Clips(body).Rest();
        }

        public override void OnMade() { if (BodyOf(shown) is Body body) Clips(body).Made(); }
        public override void OnLand() { if (BodyOf(shown) is Body body) Clips(body).Land(); }

        /// <summary>这个方向有自己的本体，不用「公用」里的那个。</summary>
        internal bool HasBody(Axes axis) => bodies[axis] != null;

        BodyClips Clips(Body body) => new BodyClips(body.Player, rests[shown] != null ? rests[shown] : body.Own, mades[shown], lands[shown]);

        Body BodyOf(Axes axis)
        {
            if (made.TryGetValue(axis, out var body)) return body;
            if (bodies[axis] == null) return null;
            var placed = Instantiate(bodies[axis], View.Main.transform, false);
            placed.transform.localPosition = Vector3.zero;
            var player = placed.GetComponentInChildren<FxClipPlayer>(true);
            if (player == null) player = placed.AddComponent<FxClipPlayer>();
            return made[axis] = new Body { Player = player, Own = player.Clip };
        }

        /// <summary><paramref name="part"/> 该用哪一个：这个方向配了就用配的，没有就用它自己的 <paramref name="common"/>。在预制体上也能用。</summary>
        internal static GameObject Pick(PieceViewPart part, Axes axis, Func<AxisView, ByAxis<GameObject>> from, GameObject common)
        {
            var own = axis != Axes.None && part.TryGetComponent(out AxisView view) ? from(view)[axis] : null;
            return own != null ? own : common;
        }

        /// <summary>会用到的全部，不重复。</summary>
        internal static HashSet<GameObject> Choices(PieceViewPart part, Func<AxisView, ByAxis<GameObject>> from, GameObject common)
        {
            var all = new HashSet<GameObject>();
            foreach (var axis in new[] { Axes.None, Axes.Horizontal, Axes.Vertical })
                if (Pick(part, axis, from, common) is GameObject one && one != null) all.Add(one);
            return all;
        }
    }
}
