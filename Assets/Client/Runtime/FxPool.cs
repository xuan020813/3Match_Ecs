using System.Collections.Generic;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>一次性特效的池子。放完的收回来下次再用，不反复创建和销毁。</summary>
    public sealed class FxPool
    {
        /// <summary>特效上没有写时长时，放这么久。</summary>
        const float DefaultSeconds = 2f;

        sealed class Kind
        {
            public GameObject Prefab;
            public float Speed, Seconds;
            public readonly Stack<GameObject> Spares = new Stack<GameObject>();
        }

        struct Playing
        {
            public Kind Kind;
            public GameObject Instance;
            public float Left;
        }

        readonly Transform root, workshop;
        readonly Dictionary<(GameObject, float), Kind> kinds = new Dictionary<(GameObject, float), Kind>();
        readonly List<Playing> playing = new List<Playing>();

        public FxPool(Transform parent)
        {
            root = new GameObject("Fx").transform;
            root.SetParent(parent, false);
            // 在关着的物体下面创建，免得刚造出来就开始播。
            workshop = new GameObject("Workshop").transform;
            workshop.SetParent(root, false);
            workshop.gameObject.SetActive(false);
        }

        /// <summary>先备好几份，免得第一次用到时卡一下。</summary>
        public void Prepare(GameObject prefab, float speed, int count)
        {
            var kind = KindOf(prefab, speed);
            while (kind.Spares.Count < count) kind.Spares.Push(Create(kind));
        }

        /// <summary>按特效上写的时长，要放多久。</summary>
        public float SecondsOf(GameObject prefab, float speed) => KindOf(prefab, speed).Seconds;

        /// <param name="seconds">放多久。不写就按特效上写的时长。</param>
        public GameObject Play(GameObject prefab, float speed, Vector3 localPosition, float? seconds = null)
        {
            var kind = KindOf(prefab, speed);
            var instance = kind.Spares.Count > 0 ? kind.Spares.Pop() : Create(kind);
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = prefab.transform.localRotation;   // 上次可能带着它飞过
            instance.transform.localScale = prefab.transform.localScale;
            instance.SetActive(true);
            playing.Add(new Playing { Kind = kind, Instance = instance, Left = seconds ?? kind.Seconds });
            return instance;
        }

        /// <summary>正在放的特效，和各自还剩多少秒。</summary>
        public IEnumerable<(GameObject Instance, float Left)> Active
        {
            get { foreach (var item in playing) yield return (item.Instance, item.Left); }
        }

        public void Advance(float deltaTime)
        {
            for (int i = playing.Count - 1; i >= 0; i--)
            {
                var item = playing[i];
                item.Left -= deltaTime;
                if (item.Left > 0f) { playing[i] = item; continue; }
                Retire(item);
                playing.RemoveAt(i);
            }
        }

        /// <summary>正在播的全部收回。</summary>
        public void Stop()
        {
            foreach (var item in playing) Retire(item);
            playing.Clear();
        }

        static void Retire(in Playing item)
        {
            item.Instance.SetActive(false);
            item.Kind.Spares.Push(item.Instance);
        }

        Kind KindOf(GameObject prefab, float speed)
        {
            if (kinds.TryGetValue((prefab, speed), out var kind)) return kind;
            var timed = prefab.GetComponentInChildren<FxDuration>(true);
            kind = new Kind { Prefab = prefab, Speed = speed, Seconds = (timed != null ? timed.duration : DefaultSeconds) / speed };
            kinds.Add((prefab, speed), kind);
            return kind;
        }

        GameObject Create(Kind kind)
        {
            var instance = Object.Instantiate(kind.Prefab, workshop);
            foreach (var system in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = system.main;
                main.simulationSpeed *= kind.Speed;
            }
            foreach (var player in instance.GetComponentsInChildren<FxClipPlayer>(true)) player.Speed = kind.Speed;
            instance.SetActive(false);
            instance.transform.SetParent(root, false);
            return instance;
        }
    }
}
