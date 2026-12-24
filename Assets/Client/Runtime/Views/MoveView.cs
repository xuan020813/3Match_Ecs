using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>搬到别的格时自己怎么动：小鸟飞、青蛙跳、收割机往前开。没有挂的，匀滑地平移过去。</summary>
    [DisallowMultipleComponent, Label("搬动")]
    public sealed class MoveView : PieceViewPart
    {
        /// <summary>原来朝着哪边，转成朝着哪边，播什么。</summary>
        [Serializable]
        public struct Turn
        {
            [SerializeField] Directions from, to;
            [SerializeField] AnimationClip clip;

            public Directions From => from;
            public Directions To => to;
            public AnimationClip Clip => clip;
        }

        [Tooltip("先在原地演这么久才走，换位置的那一颗也等着。刚到就接着走的不用再等")]
        [SerializeField, Label("动身前等多久"), Min(0f)] float wait;
        [Tooltip("0 就用棋盘的")]
        [SerializeField, Label("走一次多久"), Min(0f)] float seconds;
        [Tooltip("不选就匀滑地起步和停下")]
        [SerializeField, Label("一直一样快")] bool steady;
        [Tooltip("路上最高离地多少格")]
        [SerializeField, Label("跳多高"), Min(0f)] float height;
        [Tooltip("在本体上播，播完回到平常。刚到就接着走的，跳过等的那一段")]
        [SerializeField, Label("动身时播")] BySide<AnimationClip> clips;
        [Tooltip("跟着它走")]
        [SerializeField, Label("路上的特效")] BySide<GameObject> trail;
        [SerializeField, Label("到了播"), CanBeEmpty] AnimationClip arrive;
        [SerializeField, Label("到了放"), CanBeEmpty] GameObject arriveFx;
        [Tooltip("接着谁就朝着谁的，路上还朝着原来那边，走到了再转。不选就先转身再走")]
        [SerializeField, Label("到了再转身")] bool turnsLate;
        [Tooltip("在转过去以后的样子上播，播完回到平常。没有列的直接换")]
        [SerializeField, Label("转身时播")] List<Turn> turns = new List<Turn>();
        [Tooltip("跟着它")]
        [SerializeField, Label("转身时放"), CanBeEmpty] GameObject turnFx;

        public float Wait => wait;
        public float Seconds => seconds;
        public bool Steady => steady;
        public float Height => height;
        public bool TurnsLate => turnsLate;

        public override void OnMove(Vector3 direction, float skipped, FxPool fx)
        {
            var (clip, prefab) = (clips[direction], trail[direction]);
            if (clip != null && View.Look != null) View.Look.Act(clip, skipped);
            if (prefab != null) fx.PlayWith(View, prefab, 1f);
        }

        public override void OnArrived(FxPool fx)
        {
            if (arrive != null && View.Look != null) View.Look.Act(arrive);
            if (arriveFx != null) fx.Play(arriveFx, 1f, transform.localPosition);
        }

        /// <summary>走到以后转了身，样子已经换好。</summary>
        internal void Turned(Directions from, Directions to, FxPool fx)
        {
            var clip = turns.Find(one => one.From == from && one.To == to).Clip;
            if (clip != null && View.Look != null) View.Look.Act(clip);
            if (turnFx != null) fx.PlayWith(View, turnFx, 1f);
        }

        public override void PrepareFx(FxPool fx, int each)
        {
            foreach (var one in trail.All) if (one != null) fx.Prepare(one, 1f, 1);
            foreach (var one in new[] { arriveFx, turnFx }) if (one != null) fx.Prepare(one, 1f, 1);
        }
    }
}
