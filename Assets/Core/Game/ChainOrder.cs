using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 一条链谁先谁后。对局里挨打时、读关卡检查时都来问这里，认法只有这一种：
    /// 「从尾巴往回收」的，每一节朝着下一节，没有谁朝着的那一节就是头；另外两种从头出发，走到挨着的下一格，每一步都只能有一格可走。
    /// </summary>
    public static class ChainOrder
    {
        /// <summary>组里的一颗。</summary>
        public readonly struct Node
        {
            /// <param name="chained">带「链条」。</param>
            public Node(int cell, bool chained, Directions facing) { Cell = cell; Chained = chained; Facing = facing; }
            public readonly int Cell;
            public readonly bool Chained;
            public readonly Directions Facing;
        }

        /// <summary>这种棋子会不会被吃掉：有「编号」，自己不是链条，又有哪种链条会往前吃。</summary>
        public static bool Feeds(PieceDef piece, IEnumerable<PieceDef> pieces)
            => piece.Components.TryGet(out PieceGroup _) && !piece.Components.TryGet(out Chain _) && pieces.Any(other => other.Components.TryGet(out Chain chain) && chain.Kind != ChainKind.TailRetracts);

        /// <summary>对局里这一组从头到尾是哪几颗，连不成一条就是 null。</summary>
        public static List<Entity> In(GameState state, ChainKind kind, int group)
        {
            var members = Groups.In(state, group);
            var nodes = members.Select(member =>
            {
                state.World.TryGet(member, out PieceDirection direction);
                return new Node(state.World.Get<Unit>(member).Cell, state.World.Has<Chain>(member), direction.Value);
            }).ToList();
            return Of(kind, nodes, state.Board.Width, out _, out _)?.Select(i => members[i]).ToList();
        }

        /// <param name="nodes">同一组的全部，先后随意。</param>
        /// <param name="width">棋盘有几格宽。</param>
        /// <param name="problem">排不出来时，说明哪里不对。</param>
        /// <param name="at">不对的是 <paramref name="nodes"/> 里的第几个。</param>
        /// <returns>从头到尾，各是 <paramref name="nodes"/> 里的第几个。「两端都是头」的从排在前面的那一头数起。排不出来就是 null。</returns>
        public static List<int> Of(ChainKind kind, IReadOnlyList<Node> nodes, int width, out string problem, out int at)
            => kind == ChainKind.TailRetracts ? ByFacing(nodes, width, out problem, out at) : ByTouch(kind, nodes, width, out problem, out at);

        static List<int> ByFacing(IReadOnlyList<Node> nodes, int width, out string problem, out int at)
        {
            var next = nodes.Select(node => IndexOf(nodes, Ahead(node, width))).ToList();
            at = next.FindIndex(to => to >= 0 && next.Count(other => other == to) > 1);
            if (at >= 0) { at = next[at]; problem = "分了岔，有好几节都朝着它"; return null; }

            var heads = Enumerable.Range(0, nodes.Count).Where(i => !next.Contains(i)).ToList();
            at = heads.Count > 1 ? heads[1] : 0;
            if (heads.Count != 1) { problem = heads.Count == 0 ? "首尾接成了一圈，分不出哪一节是头" : "断开了，没有哪一节朝着它。除了头，每一节都要有前一节朝着它"; return null; }

            var order = new List<int>();
            for (int i = heads[0]; i >= 0; i = next[i]) order.Add(i);
            return Whole(nodes, order, out problem, out at);
        }

        static List<int> ByTouch(ChainKind kind, IReadOnlyList<Node> nodes, int width, out string problem, out int at)
        {
            var heads = Enumerable.Range(0, nodes.Count).Where(i => nodes[i].Chained).ToList();
            at = heads.LastOrDefault();
            problem = kind == ChainKind.HeadWalks ? "头只能有一颗" : "两端各要有一颗头，不能多也不能少";
            if (heads.Count != (kind == ChainKind.HeadWalks ? 1 : 2)) return null;

            var order = new List<int> { heads[0] };
            while (true)
            {
                var ahead = Enumerable.Range(0, nodes.Count).Where(i => !order.Contains(i) && Touch(nodes[order.Last()].Cell, nodes[i].Cell, width)).ToList();
                if (ahead.Count == 0) break;
                at = order.Last();
                if (ahead.Count > 1) { problem = "分了岔，不知道往哪边走。一格只能挨着它的前一格和后一格"; return null; }
                order.Add(ahead[0]);
            }
            if (Whole(nodes, order, out problem, out at) == null) return null;
            at = heads.Last();
            if (order.Count == heads.Count) { problem = "没有给它吃的，头的后面至少要有一节"; return null; }
            if (kind == ChainKind.BothEnds && order.Last() != at) { problem = "是头，要放在另一端，不能在中间"; return null; }
            return order;
        }

        /// <summary>一个不漏才行。</summary>
        static List<int> Whole(IReadOnlyList<Node> nodes, List<int> order, out string problem, out int at)
        {
            at = Enumerable.Range(0, nodes.Count).Where(i => !order.Contains(i)).DefaultIfEmpty(-1).First();
            problem = at < 0 ? null : "断开了，和头接不上";
            return at < 0 ? order : null;
        }

        static int IndexOf(IReadOnlyList<Node> nodes, int cell)
        {
            for (int i = 0; i < nodes.Count; i++) if (nodes[i].Cell == cell) return i;
            return -1;
        }

        static bool Touch(int a, int b, int width) => Math.Abs(a - b) == width || (Math.Abs(a - b) == 1 && a / width == b / width);

        /// <summary>它朝着的那一格，出了棋盘左右就是 −1。</summary>
        static int Ahead(in Node node, int width)
        {
            switch (node.Facing)
            {
                case Directions.Up: return node.Cell - width;
                case Directions.Down: return node.Cell + width;
                case Directions.Left: return node.Cell % width == 0 ? -1 : node.Cell - 1;
                case Directions.Right: return node.Cell % width == width - 1 ? -1 : node.Cell + 1;
                default: throw new ArgumentOutOfRangeException(nameof(node));
            }
        }
    }
}
