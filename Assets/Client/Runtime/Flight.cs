using System.Collections.Generic;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>正在飞的一个东西：先弯出去，再拐回终点，路上变大又变小。参数都在 <see cref="SeekView"/> 上。</summary>
    sealed class Flight
    {
        const int SamplesPerLeg = 6;

        readonly SeekView look;
        readonly Transform body;
        readonly Vector3 scale;
        readonly Vector3[] route;
        readonly float[] travelled;   // 从起点到 route 里每一点，一共走了多远
        readonly float seconds, turn;
        float left;

        /// <param name="corner">弯出去最远的那一点。</param>
        /// <param name="toLeft">往前进方向的左边弯。</param>
        /// <param name="turn">一共转多少度，前一半路转完。</param>
        public Flight(SeekView look, GameObject body, Vector3 from, Vector3 corner, Vector3 to, bool toLeft, float turn, float seconds)
        {
            this.look = look;
            this.body = body.transform;
            this.turn = turn;
            this.seconds = left = seconds;
            scale = this.body.localScale;
            route = Smooth(Rounded(from, corner, to, toLeft));
            travelled = new float[route.Length];
            for (int i = 1; i < route.Length; i++) travelled[i] = travelled[i - 1] + Vector3.Distance(route[i - 1], route[i]);
            Pose();
        }

        /// <summary>飞到了就返回 false。</summary>
        public bool Advance(float deltaTime)
        {
            left -= deltaTime;   // 和 FxPool 收回它用的是同一个算法，所以在同一帧结束
            if (left <= 0f) return false;
            Pose();
            return true;
        }

        void Pose()
        {
            float t = 1f - left / seconds;
            body.localPosition = At(look.Ease.Evaluate(t) * travelled[travelled.Length - 1]);
            body.localScale = scale * look.Zoom.Evaluate(t);
            float back = 1f - Mathf.Min(1f, t * 2f);
            body.localRotation = Quaternion.Euler(0f, 0f, turn * (1f - back * back));
        }

        Vector3 At(float distance)
        {
            for (int i = 1; i < route.Length; i++)
                if (distance <= travelled[i]) return Vector3.Lerp(route[i - 1], route[i], Mathf.InverseLerp(travelled[i - 1], travelled[i], distance));
            return route[route.Length - 1];
        }

        /// <summary>在每两点中间补一点，也往外弯一些，补两轮，拐角就圆了。</summary>
        static List<Vector3> Rounded(Vector3 from, Vector3 corner, Vector3 to, bool toLeft)
        {
            var points = new List<Vector3> { from, corner, to };
            var way = (to - from).normalized;
            float height = Mathf.Abs(way.x * (corner - from).y - way.y * (corner - from).x) / Vector3.Distance(from, to);
            foreach (float soft in new[] { 0.5f, 0.25f })
                for (int i = points.Count - 1; i > 0; i--)
                {
                    var leg = points[i] - points[i - 1];
                    points.Insert(i, (points[i] + points[i - 1]) / 2f + Side(leg, toLeft) * (height * soft));
                }
            return points;
        }

        /// <summary>和 <paramref name="way"/> 垂直、一样长，朝左或朝右。</summary>
        public static Vector3 Side(Vector3 way, bool toLeft) => toLeft ? new Vector3(-way.y, way.x) : new Vector3(way.y, -way.x);

        /// <summary>穿过每一点的平滑曲线（Catmull-Rom）。</summary>
        static Vector3[] Smooth(List<Vector3> points)
        {
            var route = new Vector3[(points.Count - 1) * SamplesPerLeg + 1];
            for (int i = 0; i < route.Length - 1; i++)
            {
                int leg = i / SamplesPerLeg;
                float t = i % SamplesPerLeg / (float)SamplesPerLeg;
                Vector3 a = points[Mathf.Max(leg - 1, 0)], b = points[leg], c = points[leg + 1], d = points[Mathf.Min(leg + 2, points.Count - 1)];
                route[i] = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
            }
            route[route.Length - 1] = points[points.Count - 1];
            return route;
        }
    }
}
