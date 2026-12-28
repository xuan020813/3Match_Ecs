using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 洗牌：普通棋子在它们自己占的格子里重新排一遍，什么算普通棋子见 <see cref="BoardActions.CanBeReplaced"/>。别的、被盖住的都不动，颜色也不改。
    /// <para>不碰运气：先找出全部「换一下就能消」的摆法，随机挑一种摆好，剩下的再随机放。所以洗成了就一定有能走的；
    /// 一种都找不到，就是怎么排都走不了。</para>
    /// </summary>
    sealed class ShuffleSystem
    {
        /// <summary>剩下的最多随机放几遍，挑没有现成连上的那一遍。都不行就用最后一遍，连上的照常消。</summary>
        const int MaxFills = 32;

        /// <summary>
        /// 一种摆法：某个形状只缺一格，挨着它又不在形状里的那一颗换进来，就补齐了。
        /// 形状里别的几格和要换进来的那一颗，可以是洗上去的，也可以是本来就在那里、动不了的。
        /// </summary>
        readonly struct Plan
        {
            public Plan(Colors color, int gap, int[] same) { Color = color; Gap = gap; Same = same; }
            public readonly Colors Color;
            /// <summary>缺的那一格要洗上去一颗别的颜色的；那里是动不了的，就是 −1。</summary>
            public readonly int Gap;
            /// <summary>要洗上去这种颜色的那几格。</summary>
            public readonly int[] Same;
        }

        readonly MatchSystem match;
        readonly List<Entity> loose = new List<Entity>();         // 参加洗牌的
        readonly List<int> cells = new List<int>();               // 它们原来各在哪一格
        readonly List<Colors> colors = new List<Colors>();        // 它们各是什么颜色
        readonly List<(Colors Color, int Count)> counts = new List<(Colors, int)>();   // 每种颜色有几颗，先找到的在前
        readonly List<Plan> plans = new List<Plan>();

        public ShuffleSystem(MatchSystem match) { this.match = match; }

        /// <summary>洗不洗得出能走的。只看，也不抽随机数。</summary>
        public bool Works(GameState state)
        {
            FindLoose(state);
            FindPlans(state);
            return plans.Count > 0;
        }

        /// <summary>洗一次。洗不出能走的就返回 false，局面不变，也没有抽随机数。</summary>
        public bool Run(GameState state)
        {
            if (!Works(state)) return false;
            var plan = plans[state.Rng.Range(plans.Count)];
            var to = new int[loose.Count];
            for (int fill = 0; fill < MaxFills; fill++)
            {
                Fill(state, plan, to);
                Put(state, to);
                if (!match.Any(state)) break;
            }
            Put(state, cells);   // 上面只是试摆，放回去，再当成一次搬动正式做
            state.Events.Add(GameEvent.Shuffled());
            BoardActions.Move(state, loose.Select((entity, i) => (Entity: entity, To: to[i])).Where((one, i) => one.To != cells[i]).ToArray());
            return true;
        }

        void FindLoose(GameState state)
        {
            loose.Clear();
            cells.Clear();
            colors.Clear();
            counts.Clear();
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                var color = MatchSystem.ColorAt(state, cell);
                if (color == Colors.None || !BoardActions.CanBeReplaced(state, cell)) continue;
                loose.Add(state.Board.Top(cell));
                cells.Add(cell);
                colors.Add(color);
            }
            foreach (var color in colors.Distinct()) counts.Add((color, colors.Count(one => one == color)));
        }

        bool IsLoose(int cell) => cells.BinarySearch(cell) >= 0;

        /// <summary>从格子最少的形状找起，找得到就不看更大的：大的要的同色棋子更多，多半里面就有小的。</summary>
        void FindPlans(GameState state)
        {
            plans.Clear();
            int size = 0;
            foreach (var variant in state.Config.Rules.Matches.SelectMany(rule => rule.Shape.Variants).OrderBy(variant => variant.Cells.Length))
            {
                if (plans.Count > 0 && variant.Cells.Length > size) return;
                size = variant.Cells.Length;
                for (int top = 0; top <= state.Board.Height - variant.Height; top++)
                    for (int left = 0; left <= state.Board.Width - variant.Width; left++)
                    {
                        var shape = Array.ConvertAll(variant.Cells, cell => state.Board.Cell(left + cell.X, top + cell.Y));
                        foreach (int gap in shape) FindPlans(state, shape, gap);
                    }
            }
        }

        void FindPlans(GameState state, int[] shape, int gap)
        {
            if (!ActionSystem.CanSwap(state, state.Board.Top(gap))) return;
            foreach (var (color, count) in counts)
            {
                bool filled = IsLoose(gap);
                if (filled ? count == loose.Count : MatchSystem.ColorAt(state, gap) == color) continue;   // 缺口没有别的颜色可放，或者那里本来就是这种颜色
                var same = new List<int>();
                if (!Array.TrueForAll(shape, cell => cell == gap || Fits(cell))) continue;
                for (int partner = 0; partner < state.Board.CellCount; partner++)
                {
                    if (!state.Board.Adjacent(partner, gap) || Array.IndexOf(shape, partner) >= 0 || !ActionSystem.CanSwap(state, state.Board.Top(partner))) continue;
                    int before = same.Count;
                    // 一颗都不用洗上去的，和洗牌没有关系：自动洗牌时走不了，说明那几颗凑齐了也不消。
                    if (Fits(partner) && same.Count > 0 && same.Count <= count) plans.Add(new Plan(color, filled ? gap : -1, same.ToArray()));
                    if (same.Count > before) same.RemoveAt(before);
                }

                bool Fits(int cell)
                {
                    if (!IsLoose(cell)) return MatchSystem.ColorAt(state, cell) == color;
                    same.Add(cell);
                    return true;
                }
            }
        }

        /// <summary>照摆法放好那几格，剩下的随机放。</summary>
        /// <param name="to">写下每一颗放到哪一格，先后和 <see cref="loose"/> 一样。</param>
        void Fill(GameState state, in Plan plan, int[] to)
        {
            var left = Enumerable.Range(0, to.Length).ToList();
            for (int i = left.Count - 1; i > 0; i--)
            {
                int other = state.Rng.Range(i + 1);
                (left[i], left[other]) = (left[other], left[i]);
            }
            var empty = new List<int>(cells);
            var wanted = plan.Color;
            foreach (int cell in plan.Same) Take(cell, one => colors[one] == wanted);
            if (plan.Gap >= 0) Take(plan.Gap, one => colors[one] != wanted);
            for (int i = 0; i < left.Count; i++) to[left[i]] = empty[i];

            void Take(int cell, Predicate<int> fits)
            {
                int at = left.FindIndex(fits);
                to[left[at]] = cell;
                left.RemoveAt(at);
                empty.Remove(cell);
            }
        }

        void Put(GameState state, IReadOnlyList<int> to)
        {
            for (int i = 0; i < loose.Count; i++)
            {
                ref var unit = ref state.World.Get<Unit>(loose[i]);
                unit.Cell = to[i];
                state.Board.Put(loose[i], unit);   // 正好占满原来那几格，所以不用先拿起来
            }
        }
    }
}
