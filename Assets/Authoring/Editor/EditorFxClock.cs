using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>编辑器没有在运行，特效不会自己往前走。这里替它走：动画片段手动取样，粒子手动推进。</summary>
    sealed class EditorFxClock
    {
        sealed class Item
        {
            public FxClipPlayer[] Clips;
            public ParticleSystem[] Particles;
            public HashSet<ParticleSystem> Started = new HashSet<ParticleSystem>();
            public float Time;
        }

        readonly Dictionary<GameObject, Item> known = new Dictionary<GameObject, Item>();
        readonly HashSet<GameObject> running = new HashSet<GameObject>();

        /// <summary>下次再出现的特效都从头开始。</summary>
        public void Clear() => running.Clear();

        public void Advance(FxPool fx, float seconds)
        {
            var active = fx.Active.Select(item => item.Instance).ToList();
            running.IntersectWith(active);
            foreach (var instance in active)
            {
                if (!known.TryGetValue(instance, out var item)) known[instance] = item = Prepare(instance);
                if (running.Add(instance)) Rewind(item);
                else item.Time += seconds;
                foreach (var player in item.Clips)
                    if (player.Clip != null) player.Clip.SampleAnimation(player.gameObject, Mathf.Min(item.Time * player.Speed, player.Clip.length));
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
            var item = new Item { Clips = instance.GetComponentsInChildren<FxClipPlayer>(true), Particles = instance.GetComponentsInChildren<ParticleSystem>(true) };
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
            item.Time = 0f;
            item.Started.Clear();
            foreach (var system in item.Particles) system.Clear(false);
        }
    }
}
