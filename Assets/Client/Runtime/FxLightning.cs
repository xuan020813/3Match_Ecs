using System.Collections.Generic;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>两个物体之间的一道闪电。两端一动就重新抖一次，不动就保持原样。</summary>
    [RequireComponent(typeof(LineRenderer)), DisallowMultipleComponent]
    public sealed class FxLightning : MonoBehaviour
    {
        [SerializeField] Transform from, to;
        [Tooltip("最多偏离直线多远")]
        [SerializeField, Min(0f)] float displacement = 1f;
        [Tooltip("越小，折得越细")]
        [SerializeField, Min(0.01f)] float detail = 0.1f;

        readonly List<Vector3> points = new List<Vector3>();
        LineRenderer line;
        Vector3 start, end;

        void OnEnable() => points.Clear();

        void LateUpdate() => Apply();

        /// <summary>编辑器没有在运行，由预览来调用。</summary>
        public void Apply()
        {
            if (points.Count > 0 && start == from.position && end == to.position) return;
            start = from.position;
            end = to.position;
            points.Clear();
            Collect(start, end, displacement);
            points.Add(end);
            if (line == null) line = GetComponent<LineRenderer>();
            line.positionCount = points.Count;
            for (int i = 0; i < points.Count; i++) line.SetPosition(i, points[i]);
        }

        /// <summary>从中点折一下，两半再各自折，每次的幅度减半。</summary>
        void Collect(Vector3 a, Vector3 b, float room)
        {
            if (room < detail) { points.Add(a); return; }
            var middle = (a + b) / 2f + room * new Vector3(Random.value - 0.5f, Random.value - 0.5f, 0f);
            Collect(a, middle, room / 2f);
            Collect(middle, b, room / 2f);
        }
    }
}
