using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 匹配：找出摆成形状的同色棋子，对每一组发起一次伤害为 1、带着这种颜色的攻击。
    /// 参与匹配的格子受「匹配」，它们上下左右的格子受「溅射」，每格都是最上层的挨打。同色又相连的几个形状合成一组，这样拐角上的格子只挨一下。
    /// 一组最多合成一个棋子，照匹配表里它含有的最靠前的那一行。
    /// </summary>
    sealed class MatchSystem
    {
        readonly MergeSystem merge;
        Colors[] colors = Array.Empty<Colors>();
        bool[] stays = Array.Empty<bool>();     // 参与匹配，但是自己不会消的
        bool[] matched = Array.Empty<bool>();
        readonly List<int> group = new List<int>();
        int[] cells = Array.Empty<int>();

        public MatchSystem(MergeSystem merge) { this.merge = merge; }

        /// <summary>现在有没有能消的。</summary>
        public bool Any(GameState state) => Scan(state, stopAtFirst: true);

        /// <summary>给每一组相连的同色匹配排上一次攻击，要合成的交给 <see cref="MergeSystem"/> 记下。</summary>
        /// <param name="landing">玩家交换的终点，<paramref name="other"/> 是起点；不是玩家换出来的就是 −1。</param>
        public void Run(GameState state, int landing, int other)
        {
            if (!Scan(state, stopAtFirst: false)) return;
            for (int cell = 0; cell < matched.Length; cell++)
            {
                if (!matched[cell]) continue;
                CollectGroup(state.Board, cell);
                group.Sort();
                var rule = state.Config.Rules.Matches[RowFor(state.Config.Rules.Matches, state.Board.Width)];
                if (rule.Product != MatchRule.Nothing) merge.Prepare(state, rule, group, landing, other);
                group.CopyTo(cells);
                int count = state.Board.AddNeighbours(cells, group.Count);
                // 玩家换出来的，两格里总有一格在这一组里，另外给的是不在的那一格。
                var start = new AttackStart(other: group.BinarySearch(landing) < 0 ? landing : other);
                var attack = new Attack(default, DamageKinds.Match, 1, group[0], colors[cell], splash: count - group.Count, start: start);
                state.Attacks.Enqueue(attack, new ReadOnlySpan<int>(cells, 0, count));
            }
        }

        /// <summary>这一格所在的那一组同色匹配，照匹配表的第几行算；不在形状里就是 −1。只看，不改局面。</summary>
        /// <param name="cells">写下组里是哪几格，从上到下、从左到右。</param>
        public int Look(GameState state, int cell, List<int> cells)
        {
            cells.Clear();
            if (!Scan(state, stopAtFirst: false) || !matched[cell]) return -1;
            CollectGroup(state.Board, cell);
            group.Sort();
            cells.AddRange(group);
            return RowFor(state.Config.Rules.Matches, state.Board.Width);
        }

        /// <summary>这一格的棋子是不是正好在某个形状里。</summary>
        public static bool MatchesAt(GameState state, int cell)
        {
            var board = state.Board;
            var color = ColorAt(state, cell);
            if (color == Colors.None) return false;
            foreach (var rule in state.Config.Rules.Matches)
                foreach (var variant in rule.Shape.Variants)
                    foreach (var (x, y) in variant.Cells)
                        if (Fits(state, variant, board.X(cell) - x, board.Y(cell) - y, color)) return true;
            return false;
        }

        static bool Fits(GameState state, MatchShape.Variant variant, int left, int top, Colors color)
        {
            bool clears = false;
            foreach (var (x, y) in variant.Cells)
            {
                if (!state.Board.Inside(left + x, top + y) || ColorAt(state, state.Board.Cell(left + x, top + y), out bool stay) != color) return false;
                clears |= !stay;
            }
            return clears;
        }

        /// <summary>
        /// 这一格能匹配的颜色；没有颜色或不可匹配就是 None。
        /// 最上层的吃得下这次匹配才参与；不然打了也没有变化，会一直匹配下去。
        /// 只有壳例外：里面的参与匹配时，壳不吃也算，这一颗留着。见 <see cref="Container.Matches"/>。
        /// </summary>
        public static Colors ColorAt(GameState state, int cell) => ColorAt(state, cell, out _);

        /// <param name="stays">参与匹配，但是自己不会消。整个形状都是这样的，就不算匹配。</param>
        static Colors ColorAt(GameState state, int cell, out bool stays)
        {
            stays = false;
            var entity = state.Board.At(Layer.Main, cell);
            if (entity.IsNone) return Colors.None;
            var held = ContainerSystem.Matching(state.World, entity);
            if (!state.World.TryGet(held.IsNone ? entity : held, out PieceColor color) || color.Matchable == YesNo.No) return Colors.None;
            var top = state.Board.Top(cell);
            if (AttackSystem.Accepts(state, top, DamageKinds.Match, color.Value)) return color.Value;
            stays = !held.IsNone && top == entity;
            return stays ? color.Value : Colors.None;
        }

        bool Scan(GameState state, bool stopAtFirst)
        {
            var board = state.Board;
            if (colors.Length != board.CellCount)
            {
                colors = new Colors[board.CellCount];
                stays = new bool[board.CellCount];
                matched = new bool[board.CellCount];
                cells = new int[board.CellCount];
            }
            for (int cell = 0; cell < colors.Length; cell++) colors[cell] = ColorAt(state, cell, out stays[cell]);
            Array.Clear(matched, 0, matched.Length);

            bool found = false;
            var rules = state.Config.Rules.Matches;
            for (int r = 0; r < rules.Count; r++)
            {
                var variants = rules[r].Shape.Variants;
                for (int v = 0; v < variants.Count; v++)
                {
                    var variant = variants[v];
                    for (int top = 0; top <= board.Height - variant.Height; top++)
                        for (int left = 0; left <= board.Width - variant.Width; left++)
                        {
                            int corner = board.Cell(left, top);
                            if (!SameColor(variant.Cells, corner, board.Width)) continue;
                            if (stopAtFirst) return true;
                            found = true;
                            foreach (var (x, y) in variant.Cells) matched[corner + y * board.Width + x] = true;
                        }
                }
            }
            return found;
        }

        bool SameColor((int X, int Y)[] shape, int corner, int width)
        {
            var color = colors[corner + shape[0].Y * width + shape[0].X];
            if (color == Colors.None) return false;
            bool clears = false;
            foreach (var (x, y) in shape)
            {
                int cell = corner + y * width + x;
                if (colors[cell] != color) return false;
                clears |= !stays[cell];
            }
            return clears;
        }

        /// <summary>这一组含有的形状里，匹配表里最靠前的是第几行。组就是由这些形状拼成的，所以一定有。</summary>
        int RowFor(IReadOnlyList<MatchRule> rules, int width)
        {
            for (int r = 0; ; r++)
            {
                var variants = rules[r].Shape.Variants;
                for (int v = 0; v < variants.Count; v++)
                    foreach (int cell in group)
                        if (GroupHas(variants[v], cell, width)) return r;
            }
        }

        /// <summary>把形状的第一格放在 <paramref name="first"/> 上，每一格是不是都在这一组里，而且有会消的。</summary>
        bool GroupHas(MatchShape.Variant variant, int first, int width)
        {
            var start = variant.Cells[0];
            bool clears = false;
            foreach (var (x, y) in variant.Cells)
            {
                int column = first % width + x - start.X, cell = first + (y - start.Y) * width + x - start.X;
                if (column < 0 || column >= width || group.BinarySearch(cell) < 0) return false;
                clears |= !stays[cell];
            }
            return clears;
        }

        /// <summary>从一格出发，收齐上下左右相连、同色、都在形状里的格子，并把它们划掉。</summary>
        void CollectGroup(Board board, int start)
        {
            group.Clear();
            group.Add(start);
            matched[start] = false;
            for (int i = 0; i < group.Count; i++)
            {
                int cell = group[i], x = board.X(cell), y = board.Y(cell);
                Join(board, start, x, y - 1);
                Join(board, start, x - 1, y);
                Join(board, start, x + 1, y);
                Join(board, start, x, y + 1);
            }
        }

        void Join(Board board, int start, int x, int y)
        {
            if (!board.Inside(x, y)) return;
            int cell = board.Cell(x, y);
            if (!matched[cell] || colors[cell] != colors[start]) return;
            matched[cell] = false;
            group.Add(cell);
        }
    }
}
