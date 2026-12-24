using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>变成别的棋子之前，自己先演一段。</summary>
    [ViewOf(typeof(Becomes)), DisallowMultipleComponent, Label("变成别的之前")]
    public sealed class TurnView : PieceViewPart
    {
        [Serializable]
        public struct Cue
        {
            [SerializeField] GameObject fx;
            [Tooltip("开始演以后多久放")]
            [SerializeField, Min(0f)] float at;

            public GameObject Fx => fx;
            public float At => at;
        }

        [SerializeField, Label("演多久再变"), Min(0f)] float seconds;
        [SerializeField, Label("本体播什么"), CanBeEmpty] AnimationClip clip;
        [SerializeField, Label("放什么，什么时候放")] List<Cue> cues = new List<Cue>();

        public float Seconds => seconds;
        public IReadOnlyList<Cue> Cues => cues;

        public override void OnTurning(FxPool fx) { if (clip != null && View.Look != null) View.Look.Perform(clip); }

        public override void PrepareFx(FxPool fx, int each) { foreach (var cue in cues) if (cue.Fx != null) fx.Prepare(cue.Fx, 1f, 1); }
    }
}
