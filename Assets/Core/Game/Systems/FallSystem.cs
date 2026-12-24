using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 下落和补充，一步一步推到不再变。每一步从最下面一行往上、每行从右往左看一遍空格，每颗棋子最多走一格：
    /// <para>1. 先直后斜：正上方那一列还有能来的就等它，旁边的不许抢；上面被挡住了，才从左上、再从右上滑进来一颗。</para>
    /// <para>2. 要斜着滑的那颗，自己下面还空着就先直落。</para>
    /// <para>3. 每一列最上面那一格空了就补一颗，补进来的接着照上面两条走。</para>
    /// 直落时中间没有格子的地方直接穿过去，斜着滑不行。掉不了的棋子、被盖住的棋子会挡住上面的。
    /// </summary>
    sealed class FallSystem
    {
        enum Spot : byte
        {
            /// <summary>没有格子，直落时穿过去。</summary>
            Gap,
            /// <summary>空着，等着落进来。</summary>
            Free,
            /// <summary>上面的棋子能掉。</summary>
            Loose,
            /// <summary>上面的棋子掉不了。</summary>
            Stuck,
        }

        // 都是每格一个，每次下落开始时重填。
        Spot[] spots = Array.Empty<Spot>();
        int[] above, below;   // 同一列里上面、下面最近的一格，没有就是 −1
        int[] since;          // 从第几步走完起是现在这样：有棋子的是它到了，空着的是原来那颗走了
        int[] segments;       // 这里的棋子刚走完的直落是第几个事件，接着直落就把它延长；没有就是 −1
        bool refills;

        public void Run(GameState state)
        {
            LookAround(state);
            for (int step = 1; Advance(state, step); step++) { }
        }

        /// <summary>走一步。什么都没动就返回 false。</summary>
        bool Advance(GameState state, int step)
        {
            bool moved = false;
            for (int cell = spots.Length - 1; cell >= 0; cell--)
                if (spots[cell] == Spot.Free) moved |= Fill(state, cell, step);
            return moved;
        }

        /// <summary>让一颗棋子走进这个空格。要等，或者没有能来的，就返回 false。</summary>
        bool Fill(GameState state, int cell, int step)
        {
            int top = TopOf(cell), roof = above[top];   // 从这一格往上一路空到 top，roof 是再上面那一格
            if (roof < 0 || spots[roof] == Spot.Loose)
            {
                if (top != cell || (roof < 0 && !refills)) return false;   // 还没到跟前；没有补充的关卡，上面没有挡着就让它空着
                if (roof < 0) Enter(state, cell, step);
                else Move(state, roof, cell, step);
                return true;
            }
            if (top != cell && ComesAround(state.Board, top)) return false;
            for (int side = -1; side <= 1; side += 2)
            {
                int from = Beside(state.Board, cell, side);
                if (from < 0 || (below[from] >= 0 && spots[below[from]] == Spot.Free)) continue;   // 它自己还能直落
                if (spots[from] == Spot.Loose) { Move(state, from, cell, step); return true; }
                if (spots[from] == Spot.Free && IsEntrance(from)) return false;   // 这一步就会补上，下一步滑过来
            }
            return false;
        }

        /// <summary>从这一格往上一路都空着的，最上面那一格。</summary>
        int TopOf(int cell)
        {
            while (above[cell] >= 0 && spots[above[cell]] == Spot.Free) cell = above[cell];
            return cell;
        }

        /// <summary>
        /// 正上方被挡住的这个空格，会不会有棋子滑进来再往下落。左上、右上那两格的上面还有能来的才算；
        /// 只剩那两格里自己的一颗就不等了，下面的照样可以从旁边滑进来。
        /// </summary>
        bool ComesAround(Board board, int cell)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                int from = Beside(board, cell, side);
                if (from < 0 || spots[from] == Spot.Stuck) continue;
                int top = TopOf(from), roof = above[top];
                if (roof < 0 ? refills && top != from : spots[roof] == Spot.Loose || (top != from && ComesAround(board, top))) return true;
            }
            return false;
        }

        /// <summary>补充从这里进来：一列里最上面的那一格。</summary>
        bool IsEntrance(int cell) => refills && above[cell] < 0;

        /// <summary>左上（−1）或右上（1）那一格，没有格子就是 −1。</summary>
        int Beside(Board board, int cell, int side)
        {
            int x = board.X(cell) + side, y = board.Y(cell) - 1;
            return board.Inside(x, y) && spots[board.Cell(x, y)] != Spot.Gap ? board.Cell(x, y) : -1;
        }

        void Move(GameState state, int from, int to, int step)
        {
            var board = state.Board;
            var entity = board.At(Layer.Main, from);
            ref var unit = ref state.World.Get<Unit>(entity);
            board.Take(unit);
            unit.Cell = to;
            board.Put(entity, unit);

            // 一步走一行，穿过没有格子的地方时一次走好几行。原来在那里的先走开一行，它才能到，所以算好了再动身。
            int rows = board.Y(to) - board.Y(from);
            int start = Math.Max(Math.Max(since[from], step - 1), since[to] + 1 - rows);
            bool straight = to == below[from], goesOn = straight && segments[from] >= 0 && since[from] == start;
            if (goesOn) state.Events.Replace(segments[from], state.Events[segments[from]].Onto(to));
            else state.Events.Add(GameEvent.Fell(entity, from, to, start + 1));
            segments[to] = goesOn ? segments[from] : straight ? state.Events.Count - 1 : -1;
            (since[from], since[to]) = (start, start + rows);
            (spots[from], spots[to]) = (Spot.Free, Spot.Loose);
        }

        void Enter(GameState state, int cell, int step)
        {
            int y = state.Board.Y(cell), arrival = Math.Max(Math.Max(y, since[cell]) + 1, step);
            Lifecycle.Spawn(state, PickPiece(state), cell, entrance: y - arrival);
            since[cell] = arrival;
            segments[cell] = state.Events.Count - 1;
            spots[cell] = Look(state, cell);
        }

        void LookAround(GameState state)
        {
            var board = state.Board;
            if (spots.Length != board.CellCount)
            {
                spots = new Spot[board.CellCount];
                above = new int[board.CellCount];
                below = new int[board.CellCount];
                since = new int[board.CellCount];
                segments = new int[board.CellCount];
            }
            Array.Clear(since, 0, since.Length);
            Array.Fill(segments, -1);
            refills = state.Config.Level.Spawns.Count > 0;
            for (int cell = 0; cell < spots.Length; cell++) spots[cell] = Look(state, cell);
            for (int x = 0; x < board.Width; x++)
            {
                int last = -1;
                for (int cell = x; cell < spots.Length; cell += board.Width)
                {
                    if (spots[cell] == Spot.Gap) continue;
                    above[cell] = last;
                    below[cell] = -1;
                    if (last >= 0) below[last] = cell;
                    last = cell;
                }
            }
        }

        static Spot Look(GameState state, int cell)
        {
            if (!state.Board.Exists(cell)) return Spot.Gap;
            var top = state.Board.Top(cell);
            if (top.IsNone) return Spot.Free;
            var unit = state.World.Get<Unit>(top);
            return unit.Layer == Layer.Main && unit.IsSingleCell && state.World.Has<Fallable>(top) ? Spot.Loose : Spot.Stuck;
        }

        /// <summary>按份数抽一种棋子。</summary>
        public static int PickPiece(GameState state)
        {
            var spawns = state.Config.Level.Spawns;
            if (spawns.Count == 1) return spawns[0].Piece;
            int total = 0;
            for (int i = 0; i < spawns.Count; i++) total += spawns[i].Weight;
            int at = state.Rng.Range(total);
            for (int i = 0; ; i++)
            {
                at -= spawns[i].Weight;
                if (at < 0) return spawns[i].Piece;
            }
        }
    }
}
