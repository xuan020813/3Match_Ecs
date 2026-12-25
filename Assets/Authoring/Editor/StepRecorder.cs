using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>盯着正在玩的棋盘，把每一步记下来。换一局就从头记。</summary>
    sealed class StepRecorder
    {
        /// <summary>最多留几步，再多就丢掉最早的。</summary>
        public const int Kept = 50;

        readonly List<RecordedStep> steps = new List<RecordedStep>();
        readonly ActTimer timer = new ActTimer();
        BoardPlayer player;

        public IReadOnlyList<RecordedStep> Steps => steps;

        /// <summary>有棋子开始做一件事。落地跟着下落，不单独算。</summary>
        public event Action Acted;

        /// <summary>换成盯着这个棋盘，null 就是不盯了。已经记下的留着。</summary>
        public void Follow(BoardPlayer next)
        {
            if (player == next) return;
            if (player != null)
            {
                player.Planned -= OnPlanned;
                player.Acted -= OnActed;
            }
            player = next;
            timer.Clear();
            if (steps.Count > 0) steps[steps.Count - 1].Finished = true;
            if (player == null) return;
            player.Planned += OnPlanned;
            player.Acted += OnActed;
        }

        /// <summary>每帧叫一次。</summary>
        public void Tick()
        {
            if (player == null) return;
            timer.NextFrame(player);
            if (steps.Count > 0 && (!player.Busy || !IsPlaying(steps[steps.Count - 1]))) steps[steps.Count - 1].Finished = true;
        }

        /// <summary>这一步播到了第几秒；已经是过去的，就是 null。</summary>
        public float? TimeOf(RecordedStep step) => IsPlaying(step) && player.Time - step.Plan.Began <= step.Length ? player.Time - step.Plan.Began : (float?)null;

        bool IsPlaying(RecordedStep step) => player != null && step == steps[steps.Count - 1] && step.Plan.State == player.State && player.Time >= step.Plan.Began;

        void OnPlanned(PlannedStep plan)
        {
            if (steps.Count > 0 && steps[0].Plan.State != plan.State) steps.Clear();
            if (steps.Count > 0) steps[steps.Count - 1].Finished = true;
            if (steps.Count == Kept) steps.RemoveAt(0);
            steps.Add(new RecordedStep(plan));
        }

        void OnActed(PieceView piece, PieceAct act, float seconds)
        {
            var (animation, effects) = timer.Read(player, piece);
            if (steps.Count > 0 && IsPlaying(steps[steps.Count - 1]))
            {
                var step = steps[steps.Count - 1];
                // 要移动、缩小多久由棋盘说了算，没有说的，看它自己的动画和特效。
                step.Play(player.OwnerOf(piece), act, player.Time - step.Plan.Began, seconds > 0f ? seconds : effects.Append(animation).Max());
            }
            if (act != PieceAct.Land) Acted?.Invoke();
        }
    }
}
