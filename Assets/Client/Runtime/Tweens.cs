using System;
using System.Collections.Generic;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 正在进行的移动、缩小和变大。只处理正在动的，没有东西动时什么也不做。
    /// 开始的时间由外面给，所以晚了一帧才开始的，也会准时到位。
    /// </summary>
    public sealed class Tweens
    {
        struct Tween
        {
            public Transform Target;
            public Vector3 From, To;
            public bool Scale;
            public bool Falls, Steady;
            public float Lead;   // 到 Start 为止已经掉了多久，是这一段时长的一半的几倍
            public float Height;
            public float Start, End;
            public Action<Transform> Done;
        }

        readonly List<Tween> active = new List<Tween>();

        public bool Busy => active.Count > 0;

        /// <summary>匀滑地起步和停下；<paramref name="steady"/> 就一直一样快。</summary>
        /// <param name="done">到位时调用。</param>
        /// <param name="height">走一条抛物线，最多高出这么多。</param>
        public void Move(Transform target, Vector3 to, float start, float duration, Action<Transform> done = null, float height = 0f, bool steady = false)
            => active.Add(new Tween { Target = target, From = target.localPosition, To = to, Start = start, End = start + duration, Height = height, Steady = steady, Done = done });

        /// <summary>掉下去，越来越快。</summary>
        /// <param name="already">到 <paramref name="start"/> 为止已经掉了多久，接着那时的速度往下掉。</param>
        /// <param name="done">到位时调用，可以是 null。</param>
        public void Fall(Transform target, Vector3 to, float start, float end, float already, Action<Transform> done)
            => active.Add(new Tween { Target = target, From = target.localPosition, To = to, Start = start, End = end, Falls = true, Lead = 2f * already / (end - start), Done = done });

        /// <summary>从看不见变到现在这么大。</summary>
        /// <param name="from">一开始是现在的几倍大。</param>
        public void Grow(Transform target, float start, float duration, Action<Transform> done = null, float from = 0f)
            => active.Add(new Tween { Target = target, From = target.localScale * from, To = target.localScale, Scale = true, Start = start, End = start + duration, Done = done });

        public void Shrink(Transform target, float start, float duration, Action<Transform> done = null) => Resize(target, Vector3.zero, start, duration, done);

        public void Resize(Transform target, Vector3 size, float start, float duration, Action<Transform> done = null)
            => active.Add(new Tween { Target = target, From = target.localScale, To = size, Scale = true, Start = start, End = start + duration, Done = done });

        public void Clear() => active.Clear();

        public void Advance(float now)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var tween = active[i];
                float t = now >= tween.End ? 1f : Mathf.InverseLerp(tween.Start, tween.End, now);
                float way = tween.Falls ? t * (t + tween.Lead) / (1f + tween.Lead) : tween.Steady ? t : t * t * (3f - 2f * t);
                var value = Vector3.LerpUnclamped(tween.From, tween.To, way) + Vector3.up * (tween.Height * 4f * way * (1f - way));
                if (tween.Scale) tween.Target.localScale = value;
                else tween.Target.localPosition = value;
                if (now < tween.End) continue;
                active.RemoveAt(i);
                tween.Done?.Invoke(tween.Target);
            }
        }
    }
}
