using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>编辑器没有在运行，特效和棋子的帧动画不会自己往前走。这里替它们走：动画片段手动取样，粒子手动推进。</summary>
    sealed class EditorFxClock
    {
        sealed class Item
        {
            public int Looks;   // 用过几个外观，用到时才创建
            public FxClipPlayer[] Clips;
            public ParticleSystem[] Particles;
            public FxSortingOrder[] Orders;
            public FxLightning[] Lightnings;
            public HashSet<ParticleSystem> Started = new HashSet<ParticleSystem>();
        }

        readonly Dictionary<GameObject, Item> known = new Dictionary<GameObject, Item>();
        readonly HashSet<GameObject> running = new HashSet<GameObject>();

        /// <summary>下次再出现的特效都从头开始。</summary>
        public void Clear() => running.Clear();

        /// <param name="pieces">棋子的帧动画播到哪里由预览记着，这里只照着摆。</param>
        public void Advance(FxPool fx, IEnumerable<PieceView> pieces, float seconds)
        {
            var effects = fx.Active.Select(item => item.Instance).ToList();
            var active = effects.Concat(pieces.Select(piece => piece.gameObject)).ToList();
            running.IntersectWith(active);
            for (int at = 0; at < active.Count; at++)
            {
                var instance = active[at];
                bool isPiece = at >= effects.Count;
                if (!known.TryGetValue(instance, out var item)
                    || isPiece && item.Looks != instance.GetComponentsInChildren<PieceLook>(true).Length)
                    known[instance] = item = Prepare(instance);
                bool started = running.Add(instance);
                if (started) Rewind(item);
                foreach (var player in item.Clips)
                {
                    if (player.Clip == null) continue;
                    if (!isPiece) player.Time = started ? 0f : player.Time + seconds * player.Speed;
                    player.Continue();
                    player.Clip.SampleAnimation(player.gameObject, player.Clip.isLooping ? Mathf.Repeat(player.Time, player.Clip.length) : Mathf.Min(player.Time, player.Clip.length));
                }
                foreach (var order in item.Orders) order.Apply();
                foreach (var lightning in item.Lightnings) if (lightning.isActiveAndEnabled) lightning.Apply();
                foreach (var system in item.Particles) Advance(item, system, seconds);
            }
        }

        /// <summary>粒子由片段激活，激活的那一帧就开始往前走，和运行时一样。</summary>
        static void Advance(Item item, ParticleSystem system, float seconds)
        {
            if (!system.main.playOnAwake) return;
            if (!system.gameObject.activeInHierarchy)
            {
                if (item.Started.Remove(system)) system.Clear(false);
                return;
            }
            if (item.Started.Add(system)) system.Simulate(seconds, false, true, false);
            else system.Simulate(seconds, false, false, false);
        }

        static Item Prepare(GameObject instance)
        {
            var item = new Item
            {
                Looks = instance.GetComponentsInChildren<PieceLook>(true).Length,
                Clips = instance.GetComponentsInChildren<FxClipPlayer>(true),
                Particles = instance.GetComponentsInChildren<ParticleSystem>(true),
                Orders = instance.GetComponentsInChildren<FxSortingOrder>(true),
                Lightnings = instance.GetComponentsInChildren<FxLightning>(true),
            };
            uint seed = 1;
            foreach (var system in item.Particles)
            {
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                system.useAutoRandomSeed = false;   // 每次重演都一样，拖时间轴时不会乱跳
                system.randomSeed = seed++;
            }
            return item;
        }

        static void Rewind(Item item)
        {
            item.Started.Clear();
            foreach (var system in item.Particles) system.Clear(false);
        }
    }
}
