using System;
using System.Collections.Generic;

namespace Match3.Game
{
    /// <summary>
    /// 连线：找出摆成形状的同色棋子，对每一组发起一次伤害为 1 的攻击。
    /// 只有落在形状里的格子才算；同色又相连的几个形状合成一组，这样拐角上的格子只挨一下。
    /// </summary>
    sealed class MatchSystem
    {
        Colors[] colors = Array.Empty<Colors>();
        bool[] matched = Array.Empty<bool>();
        readonly List<int> group = new List<int>();
        int[] cells = Array.Empty<int>();

        /// <summary>现在有没有能消的。</summary>
        public bool Any(GameState state) => Scan(state, stopAtFirst: true);

        /// <summary>给每一组相连的同色连线排上一次攻击。</summary>
        public void Run(GameState state)
        {
            if (!Scan(state, stopAtFirst: false)) return;
            for (int cell = 0; cell < matched.Length; cell++)
            {
                if (!matched[cell]) continue;
                CollectGroup(state.Board, cell);
                group.Sort();
                for (int i = 0; i < group.Count; i++) cells[i] = group[i];
                state.Attacks.Enqueue(new Attack(default, DamageKinds.Match, 1, group[0]), new ReadOnlySpan<int>(cells, 0, group.Count));
            }
        }

        /// <summary>这一格的棋子是不是正好在某个形状里。开局摆棋子时用。</summary>
        public static bool MatchesAt(GameState state, int cell)
        {
            var board = state.Board;
            var color = ColorAt(state, cell);
            if (color == Colors.None) return false;
            foreach (var shape in state.Config.Shapes)
                foreach (var variant in shape.Variants)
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

        /// <summary>这一格参与连线的颜色；不参与就是 None。上面盖着东西的也参与，挨打的是上面那层。</summary>
        static Colors ColorAt(GameState state, int cell)
        {
            var entity = state.Board.At(Layer.Main, cell);
            if (entity.IsNone || !state.World.Has<Matchable>(entity)) return Colors.None;
            return state.World.Get<PieceColor>(entity).Value;
        }

        bool Scan(GameState state, bool stopAtFirst)
        {
            var board = state.Board;
            if (colors.Length != board.CellCount)
            {
                colors = new Colors[board.CellCount];
                matched = new bool[board.CellCount];
                cells = new int[board.CellCount];
            }
            for (int cell = 0; cell < colors.Length; cell++) colors[cell] = ColorAt(state, cell);
            Array.Clear(matched, 0, matched.Length);

            bool found = false;
            var shapes = state.Config.Shapes;
            for (int s = 0; s < shapes.Count; s++)
            {
                var variants = shapes[s].Variants;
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
