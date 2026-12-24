using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>每种颜色一份。没有配的是空的。</summary>
    [Serializable]
    public struct ByColor<T> where T : UnityEngine.Object
    {
        [SerializeField] T[] items;   // 按 Colors 里的先后

        public T this[Colors color]
        {
            get
            {
                int at = IndexOf(color);
                return items != null && at >= 0 && at < items.Length ? items[at] : null;
            }
        }

        public IReadOnlyList<T> All => items ?? Array.Empty<T>();

        /// <param name="color">只能是一种颜色。</param>
        public static int IndexOf(Colors color)
        {
            int at = -1;
            for (int bits = (int)color; bits != 0; bits >>= 1) at++;
            return at;
        }
    }

    /// <summary>横竖各一份。没有配的是空的。</summary>
    [Serializable]
    public struct ByAxis<T> where T : UnityEngine.Object
    {
        [SerializeField] T horizontal, vertical;

        public T this[Axes axis] => axis == Axes.Horizontal ? horizontal : axis == Axes.Vertical ? vertical : null;

        /// <summary>这个方向配了就用配的，没有就用 <paramref name="common"/>。</summary>
        public T Or(Axes axis, T common) => this[axis] != null ? this[axis] : common;

        /// <summary>会用到的全部，不重复。</summary>
        public HashSet<T> With(T common)
        {
            var all = new HashSet<T>();
            foreach (var one in new[] { common, horizontal, vertical }) if (one != null) all.Add(one);
            return all;
        }
    }

    /// <summary>朝着上下左右。</summary>
    static class Facing
    {
        /// <summary>画的是朝 <paramref name="drawn"/>，要转成朝 <paramref name="now"/>；有一个不知道就不转。</summary>
        public static Quaternion Turn(Directions drawn, Directions now)
            => drawn == Directions.None || now == Directions.None ? Quaternion.identity : Quaternion.Euler(0f, 0f, AngleOf(now) - AngleOf(drawn));

        /// <summary>往那边一格，y 向上。</summary>
        public static Vector3 StepOf(Directions side) => side == Directions.Up ? Vector3.up : side == Directions.Down ? Vector3.down : side == Directions.Left ? Vector3.left : side == Directions.Right ? Vector3.right : Vector3.zero;

        static float AngleOf(Directions side) => side == Directions.Up ? 90f : side == Directions.Left ? 180f : side == Directions.Down ? 270f : 0f;
    }

    /// <summary>上下左右各一份。没有配的是空的。</summary>
    [Serializable]
    public struct BySide<T> where T : UnityEngine.Object
    {
        [SerializeField, Label("上")] T up;
        [SerializeField, Label("下")] T down;
        [SerializeField, Label("左")] T left;
        [SerializeField, Label("右")] T right;

        /// <param name="direction">y 向上。</param>
        public T this[Vector3 direction] => Mathf.Abs(direction.x) > Mathf.Abs(direction.y) ? (direction.x > 0f ? right : left) : (direction.y > 0f ? up : down);

        public IEnumerable<T> All => new[] { up, down, left, right };
    }

    /// <summary>一个动画和它的播放速度。片段都是 1 秒长，速度 4 就是 0.25 秒播完。</summary>
    [Serializable]
    public sealed class ViewClip
    {
        [SerializeField] AnimationClip clip;
        [SerializeField, Min(0.01f)] float speed = 1f;

        string name;

        internal AnimationClip Clip => clip;
        internal float Speed => speed;

        public void AddTo(PieceView view) => name = view.AddClip(clip, speed);
        public void Play(PieceView view) => view.Play(name);
        internal bool IsPlaying(PieceView view) => view.IsPlaying(name);
    }

    /// <summary>上下左右各一个动画，速度一样。</summary>
    [Serializable]
    public sealed class ViewClips4
    {
        [SerializeField] AnimationClip up;
        [SerializeField] AnimationClip down;
        [SerializeField] AnimationClip left;
        [SerializeField] AnimationClip right;
        [SerializeField, Min(0.01f)] float speed = 1f;

        string upName, downName, leftName, rightName;

        public void AddTo(PieceView view)
        {
            upName = view.AddClip(up, speed);
            downName = view.AddClip(down, speed);
            leftName = view.AddClip(left, speed);
            rightName = view.AddClip(right, speed);
        }

        /// <param name="direction">y 向上。</param>
        public void Play(PieceView view, Vector3 direction)
            => view.Play(Mathf.Abs(direction.x) > Mathf.Abs(direction.y) ? (direction.x > 0f ? rightName : leftName) : (direction.y > 0f ? upName : downName));
    }
}
