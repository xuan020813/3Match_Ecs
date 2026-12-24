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
            public bool SpeedUp;
            public float Height;
            public float Start, End;
            public Action<Transform> Done;
        }

        readonly List<Tween> active = new List<Tween>();

        public bool Busy => active.Count > 0;

        /// <param name="speedUp">越来越快，像掉下去；否则匀滑地起步和停下。</param>
        /// <param name="done">到位时调用。</param>
        /// <param name="height">走一条抛物线，最多高出这么多。</param>
        public void Move(Transform target, Vector3 to, float start, float duration, bool speedUp = false, Action<Transform> done = null, float height = 0f)
            => active.Add(new Tween { Target = target, From = target.localPosition, To = to, Start = start, End = start + duration, SpeedUp = speedUp, Height = height, Done = done });

        /// <summary>从看不见变到现在这么大。</summary>
        public void Grow(Transform target, float start, float duration)
            => active.Add(new Tween { Target = target, From = Vector3.zero, To = target.localScale, Scale = true, Start = start, End = start + duration });

        public void Shrink(Transform target, float start, float duration, Action<Transform> done)
            => active.Add(new Tween { Target = target, From = target.localScale, To = Vector3.zero, Scale = true, Start = start, End = start + duration, Done = done });

        public void Clear() => active.Clear();

        public void Advance(float now)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var tween = active[i];
                float t = now >= tween.End ? 1f : Mathf.InverseLerp(tween.Start, tween.End, now);
                float way = tween.SpeedUp ? t * t : t * t * (3f - 2f * t);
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
