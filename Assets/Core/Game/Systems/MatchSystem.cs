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
        bool[] matched = Array.Empty<bool>();
        bool[] taken = Array.Empty<bool>();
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
                var rule = RuleFor(state.Config.Rules.Matches, state.Board.Width);
                if (rule.Product != MatchRule.Nothing) merge.Prepare(state, rule, group, landing, other);
                int count = AddNeighbours(state.Board);
                var attack = new Attack(default, DamageKinds.Match, 1, group[0], colors[cell], splash: count - group.Count);
                state.Attacks.Enqueue(attack, new ReadOnlySpan<int>(cells, 0, count));
            }
        }

        /// <summary>这一格的棋子是不是正好在某个形状里。开局摆棋子时用。</summary>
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
            foreach (var (x, y) in variant.Cells)
                if (!state.Board.Inside(left + x, top + y) || ColorAt(state, state.Board.Cell(left + x, top + y)) != color) return false;
            return true;
        }

        /// <summary>
        /// 这一格能匹配的颜色；没有颜色或不可匹配就是 None。
        /// 最上层的吃得下这次匹配才参与；不然打了也没有变化，会一直匹配下去。
        /// </summary>
        static Colors ColorAt(GameState state, int cell)
        {
            var entity = state.Board.At(Layer.Main, cell);
            if (entity.IsNone || !state.World.TryGet(entity, out PieceColor color)) return Colors.None;
            if (color.Matchable == YesNo.No) return Colors.None;
            return AttackSystem.Accepts(state, state.Board.Top(cell), DamageKinds.Match, color.Value) ? color.Value : Colors.None;
        }

        bool Scan(GameState state, bool stopAtFirst)
        {
            var board = state.Board;
            if (colors.Length != board.CellCount)
            {
                colors = new Colors[board.CellCount];
                matched = new bool[board.CellCount];
                taken = new bool[board.CellCount];
                cells = new int[board.CellCount];
            }
            for (int cell = 0; cell < colors.Length; cell++) colors[cell] = ColorAt(state, cell);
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
            for (int i = 1; i < shape.Length; i++)
                if (colors[corner + shape[i].Y * width + shape[i].X] != color) return false;
            return true;
        }

        /// <summary>这一组含有的形状里，匹配表里最靠前的那一行。组就是由这些形状拼成的，所以一定有。</summary>
        MatchRule RuleFor(IReadOnlyList<MatchRule> rules, int width)
        {
            for (int r = 0; ; r++)
            {
                var variants = rules[r].Shape.Variants;
                for (int v = 0; v < variants.Count; v++)
                    foreach (int cell in group)
                        if (GroupHas(variants[v], cell, width)) return rules[r];
            }
        }

        /// <summary>把形状的第一格放在 <paramref name="first"/> 上，每一格是不是都在这一组里。</summary>
        bool GroupHas(MatchShape.Variant variant, int first, int width)
        {
            var start = variant.Cells[0];
            foreach (var (x, y) in variant.Cells)
            {
                int column = first % width + x - start.X, cell = first + (y - start.Y) * width + x - start.X;
                if (column < 0 || column >= width || group.BinarySearch(cell) < 0) return false;
            }
            return true;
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

        /// <summary>把这一组写进 <see cref="cells"/>，后面接上它的邻格，每格只写一次。返回一共几格。</summary>
        int AddNeighbours(Board board)
        {
            int count = 0;
            foreach (int cell in group) Take(cell, ref count);
            for (int i = 0; i < group.Count; i++)
            {
                int x = board.X(group[i]), y = board.Y(group[i]);
                if (board.Inside(x, y - 1)) Take(board.Cell(x, y - 1), ref count);
                if (board.Inside(x - 1, y)) Take(board.Cell(x - 1, y), ref count);
                if (board.Inside(x + 1, y)) Take(board.Cell(x + 1, y), ref count);
                if (board.Inside(x, y + 1)) Take(board.Cell(x, y + 1), ref count);
            }
            for (int i = 0; i < count; i++) taken[cells[i]] = false;
            return count;
        }

        void Take(int cell, ref int count)
        {
            if (taken[cell]) return;
            taken[cell] = true;
            cells[count++] = cell;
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
