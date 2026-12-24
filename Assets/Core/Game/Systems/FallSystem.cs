using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 下落和补充，一步一步推到不再变。每一步从最下面一行往上、每行从右往左看一遍空格，每颗棋子最多走一格：
    /// <para>1. 先直后斜：正上方那一列还有能来的就等它，旁边的不许抢；上面被挡住了，才从左上、再从右上滑进来一颗。</para>
    /// <para>2. 要斜着滑的那颗，自己下面还空着就先直落。</para>
    /// <para>3. 每一列最上面那一格空了就补一颗，补进来的接着照上面两条走。</para>
    /// 直落时中间没有格子的地方、有「下落通道」的地方直接穿过去，斜着滑不行。掉不了的棋子、被盖住的棋子会挡住上面的；
    /// 覆盖物带「盖着也能落」的不算盖住，跟着走的那种，一格只容得下一个，所以带着它的落不进已经有覆盖物的格子。
    /// </summary>
    sealed class FallSystem
    {
        enum Spot : byte
        {
            /// <summary>没有格子，或者是下落通道：直落时穿过去，不停在这里。</summary>
            Gap,
            /// <summary>空着，等着落进来。可能还盖着东西。</summary>
            Free,
            /// <summary>上面的棋子能掉。</summary>
            Loose,
            /// <summary>上面的棋子掉不了。</summary>
            Stuck,
        }

        /// <summary>带「盖着也能落」的覆盖物，和它自己怎么办。</summary>
        enum Lid : byte { None, Stays, Follows }

        // 都是每格一个，每次下落开始时重填。
        Spot[] spots = Array.Empty<Spot>();
        Lid[] lids;
        int[] above, below;   // 同一列里上面、下面最近的一格，没有就是 −1
        int[] since;          // 从第几步走完起是现在这样：有棋子的是它到了，空着的是原来那颗走了
        int[] segments;       // 这里的棋子刚走完的直落是第几个事件，接着直落就把它延长；没有就是 −1
        int[] lidSegments;    // 同上，跟着走的覆盖物的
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
            if (IsEntrance(cell)) { Enter(state, cell, step); return true; }
            int from = above[cell];
            if (from >= 0 && CanEnter(from, cell)) { Move(state, from, cell, step); return true; }
            if (IsComing(state.Board, cell, false) || (!refills && IsOpen(cell))) return false;   // 没有补充的关卡，上面没有挡着就让它空着
            for (int side = -1; side <= 1; side += 2)
            {
                from = Beside(state.Board, cell, side);
                if (from < 0) continue;
                int next = below[from];
                bool room = next >= 0 && spots[next] == Spot.Free;
                if (spots[from] == Spot.Free && IsEntrance(from) && !room) return false;   // 这一步就会补上，下一步滑过来
                if (!CanEnter(from, cell) || (room && CanEnter(from, next))) continue;     // 滑不进来，或者它自己还能直落
                Move(state, from, cell, step);
                return true;
            }
            return false;
        }

        /// <summary>这里的棋子能不能走进那个空格。</summary>
        bool CanEnter(int from, int to) => spots[from] == Spot.Loose && (lids[from] != Lid.Follows || lids[to] == Lid.None);

        /// <summary>
        /// 隔着空格，还有没有会来的。正上方那一列先看；被挡住了，挡着的下面那一格要从它的左上、右上滑进来，所以那两格的上面还有能来的也算。
        /// 只剩那两格里自己的一颗就不等了，下面的照样可以从旁边滑进来。
        /// </summary>
        /// <param name="lidded">从这里再往下，还要经过盖着东西的格子。</param>
        bool IsComing(Board board, int cell, bool lidded)
        {
            int top = cell, lid = lidded || lids[cell] != Lid.None ? cell : -1;   // 一路空到 top；lid 是其中最上面那个盖着东西的，带着覆盖物的到它上面就停了
            while (above[top] >= 0 && spots[above[top]] == Spot.Free)
            {
                top = above[top];
                if (lids[top] != Lid.None) lid = top;
            }
            int roof = above[top];
            if (roof < 0) return refills && top != cell;
            if (spots[roof] == Spot.Loose)
            {
                if (lids[roof] != Lid.Follows || lid < 0) return true;
                top = lid;
            }
            if (top == cell) return false;
            for (int side = -1; side <= 1; side += 2)
            {
                int from = Beside(board, top, side);
                if (from >= 0 && (spots[from] == Spot.Free || CanEnter(from, top)) && IsComing(board, from, lid >= 0)) return true;
            }
            return false;
        }

        /// <summary>这个空格上面什么都没有。</summary>
        bool IsOpen(int cell)
        {
            do cell = above[cell]; while (cell >= 0 && spots[cell] == Spot.Free);
            return cell < 0;
        }

        /// <summary>补充从这里进来：一列里最上面的那一格。</summary>
        bool IsEntrance(int cell) => refills && above[cell] < 0;

        /// <summary>左上（−1）或右上（1）那一格，停不住棋子的就是 −1。</summary>
        int Beside(Board board, int cell, int side)
        {
            int x = board.X(cell) + side, y = board.Y(cell) - 1;
            return board.Inside(x, y) && spots[board.Cell(x, y)] != Spot.Gap ? board.Cell(x, y) : -1;
        }

        void Move(GameState state, int from, int to, int step)
        {
            // 一步走一行，中间有穿过去的就一次走好几行。原来在那里的先走开一行，它才能到，所以算好了再动身。
            int rows = state.Board.Y(to) - state.Board.Y(from);
            int start = Math.Max(Math.Max(since[from], step - 1), since[to] + 1 - rows);
            segments[to] = Shift(state, Layer.Main, from, to, start, segments[from]);
            if (lids[from] == Lid.Follows)
            {
                lidSegments[to] = Shift(state, Layer.Cover, from, to, start, lidSegments[from]);
                (lids[from], lids[to]) = (Lid.None, Lid.Follows);
            }
            (since[from], since[to]) = (start, start + rows);
            (spots[from], spots[to]) = (Spot.Free, Spot.Loose);
        }

        /// <summary>把这一层的那一个搬过去，记下来。</summary>
        /// <param name="segment">它刚走完的直落是第几个事件。</param>
        /// <returns>现在走完的直落是第几个事件；斜着滑的不能再延长，是 −1。</returns>
        int Shift(GameState state, Layer layer, int from, int to, int start, int segment)
        {
            var entity = state.Board.At(layer, from);
            ref var unit = ref state.World.Get<Unit>(entity);
            state.Board.Take(unit);
            unit.Cell = to;
            state.Board.Put(entity, unit);

            bool straight = to == below[from];
            if (straight && segment >= 0 && since[from] == start)
            {
                state.Events.Replace(segment, state.Events[segment].Onto(to));
                return segment;
            }
            state.Events.Add(GameEvent.Fell(entity, from, to, start + 1));
            return straight ? state.Events.Count - 1 : -1;
        }

        void Enter(GameState state, int cell, int step)
        {
            int y = state.Board.Y(cell), arrival = Math.Max(Math.Max(y, since[cell]) + 1, step);
            Lifecycle.Spawn(state, PickPiece(state), cell, entrance: y - arrival);
            since[cell] = arrival;
            segments[cell] = state.Events.Count - 1;
            Look(state, cell);
            if (spots[cell] != Spot.Gap || below[cell] < 0) return;
            above[below[cell]] = -1;   // 补进来的就是通道：改从它下面那一格补，等它停好了再穿过去
            since[below[cell]] = Math.Max(since[below[cell]], arrival + 1);
        }

        void LookAround(GameState state)
        {
            var board = state.Board;
            if (spots.Length != board.CellCount)
            {
                spots = new Spot[board.CellCount];
                lids = new Lid[board.CellCount];
                above = new int[board.CellCount];
                below = new int[board.CellCount];
                since = new int[board.CellCount];
                segments = new int[board.CellCount];
                lidSegments = new int[board.CellCount];
            }
            Array.Clear(since, 0, since.Length);
            Array.Fill(segments, -1);
            Array.Fill(lidSegments, -1);
            refills = state.Config.Level.Spawns.Count > 0;
            for (int cell = 0; cell < spots.Length; cell++) Look(state, cell);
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

        void Look(GameState state, int cell)
        {
            Entity cover = state.Board.At(Layer.Cover, cell), piece = state.Board.At(Layer.Main, cell);
            LooseCover loose = default;
            bool pressed = !cover.IsNone && !state.World.TryGet(cover, out loose);
            lids[cell] = cover.IsNone || pressed ? Lid.None : loose.Itself == CoverMove.Follows ? Lid.Follows : Lid.Stays;
            spots[cell] = !state.Board.Exists(cell) ? Spot.Gap
                : pressed ? Spot.Stuck
                : piece.IsNone ? Spot.Free
                : state.World.Has<Passage>(piece) ? Spot.Gap
                : state.World.Has<Fallable>(piece) && state.World.Get<Unit>(piece).IsSingleCell ? Spot.Loose : Spot.Stuck;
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
