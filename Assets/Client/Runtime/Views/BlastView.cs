using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 挂在特效预制体上：从这里射出去的光束，每一边是哪几样东西在飞。撞上挡得住爆炸的，那一边停下，别的边照常。
    /// 一个特效里有好几条并排的，每条各挂一个。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlastView : MonoBehaviour
    {
        [SerializeField] GameObject[] up = new GameObject[0], down = new GameObject[0], left = new GameObject[0], right = new GameObject[0];
        [Tooltip("撞上挡得住的那一格，在那里放")]
        [SerializeField] GameObject blocked;

        static readonly List<BlastView> found = new List<BlastView>();

        readonly List<GameObject> hidden = new List<GameObject>();
        readonly List<ParticleSystem> quiet = new List<ParticleSystem>();

        /// <summary>刚放出来。特效会重复使用，上次停下的都要重新飞。</summary>
        /// <param name="only">只往这一边射，没有就是每一边。</param>
        internal static void Shoot(GameObject fx, Directions only = Directions.None)
        {
            fx.GetComponentsInChildren(true, found);
            foreach (var beam in found)
            {
                beam.Restore();
                if (only == Directions.None) continue;
                foreach (var side in Sides) if (side != only) beam.Stop(side);
            }
        }

        /// <summary>射到了 <paramref name="at"/>，经过那里的光束停在那里。</summary>
        /// <param name="at">以棋盘为准，和特效自己的位置一样算。</param>
        /// <returns>那一格该放什么特效，没有就是 null。</returns>
        internal static GameObject StopAt(GameObject fx, Vector3 at)
        {
            GameObject shown = null;
            fx.GetComponentsInChildren(true, found);
            foreach (var beam in found)
            {
                if (beam.blocked != null) shown = beam.blocked;
                var way = at - fx.transform.parent.InverseTransformPoint(beam.transform.position);
                bool level = Mathf.Abs(way.y) < 0.5f, plumb = Mathf.Abs(way.x) < 0.5f;
                foreach (var side in Sides)
                {
                    var (x, y) = side.Step();
                    if (level && plumb || (x != 0 ? level && way.x * x > 0f : plumb && way.y * -y > 0f)) beam.Stop(side);
                }
            }
            return shown;
        }

        static readonly Directions[] Sides = { Directions.Up, Directions.Down, Directions.Left, Directions.Right };

        GameObject[] On(Directions side) => side == Directions.Up ? up : side == Directions.Down ? down : side == Directions.Left ? left : right;

        /// <summary>带图的是飞在最前面的那一个，立刻不见；只有粒子的是尾巴，不再往外冒，已经冒出来的自己散掉。</summary>
        void Stop(Directions side)
        {
            foreach (var one in On(side))
            {
                if (one.GetComponentInChildren<SpriteRenderer>() != null)
                {
                    one.SetActive(false);
                    hidden.Add(one);
                    continue;
                }
                foreach (var system in one.GetComponentsInChildren<ParticleSystem>().Where(system => system.emission.enabled))
                {
                    var emission = system.emission;
                    emission.enabled = false;
                    quiet.Add(system);
                }
            }
        }

        void Restore()
        {
            foreach (var one in hidden) one.SetActive(true);
            foreach (var system in quiet)
            {
                var emission = system.emission;
                emission.enabled = true;
            }
            hidden.Clear();
            quiet.Clear();
        }
    }
}
