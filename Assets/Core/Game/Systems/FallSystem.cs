using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 下落和补充，一步一步推到不再变。每一步从最下面一行往上、每行从右往左看一遍空格，每颗棋子最多走一格：
    /// <para>1. 先直后斜：正上方那一列还有能来的就等它，旁边的不许抢；上面被挡住了，才从左上、再从右上滑进来一颗。</para>
    /// <para>2. 要斜着滑的那颗，自己下面还空着就先直落。</para>
    /// <para>3. 补充口空了就补一颗，补进来的接着照上面两条走。补什么见 <see cref="RefillSystem"/>。</para>
    /// 有「下落通道」的地方，直落时直接穿过去，斜着滑不行。没有格子的地方穿不过去，补充口也把上面的挡在外面：一列在这些地方断成几段，
    /// 不是从补充口开始的那几段，最上面一格就只能从旁边滑进来。掉不了的棋子、被盖住的棋子也会挡住上面的；
    /// 覆盖物带「盖着也能落」的不算盖住，跟着走的那种，一格只容得下一个，所以带着它的落不进已经有覆盖物的格子。
    /// 占两格的，下面整条都空了才一起落，不斜着滑。
    /// </summary>
    sealed class FallSystem
    {
        enum Spot : byte
        {
            /// <summary>停不住棋子：下落通道，直落时穿过去；或者没有格子，那里一列就断开了。</summary>
            Gap,
            /// <summary>空着，等着落进来。可能还盖着东西。</summary>
            Free,
            /// <summary>上面的棋子能掉。</summary>
            Loose,
            /// <summary>上面的棋子掉不了。空着，可是只容得下指定棋子的也是：落不进来，上面的停在它上面，下面的从旁边补。</summary>
            Stuck,
        }

        /// <summary>带「盖着也能落」的覆盖物，和它自己怎么办。</summary>
        enum Lid : byte { None, Stays, Follows }

        // 一段最上面那一格，above 里写的是上面怎样。
        /// <summary>补充从这里进来。</summary>
        const int Refill = -1;
        /// <summary>一直到棋盘顶上都没有挡着，只有没有「补充」的关卡才有：空着就空着，旁边的不滑进来。</summary>
        const int Open = -2;
        /// <summary>过不来，算挡住了。</summary>
        const int Shut = -3;

        // 都是每格一个，每次下落开始时重填。
        Spot[] spots = Array.Empty<Spot>();
        Lid[] lids;
        int[] mates;          // 占两格的棋子，另外那一格；别的就是这一格自己
        int[] above, below;   // 同一段里上面、下面最近的一格。上面没有了就是 Refill、Open、Shut 里的一种，下面没有了就是 −1
        int[] since;          // 从第几步走完起是现在这样：有棋子的是它到了，空着的是原来那颗走了
        int[] segments;       // 这里的棋子刚走完的直落是第几个事件，接着直落就把它延长；没有就是 −1
        int[] lidSegments;    // 同上，跟着走的覆盖物的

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
            if (from >= 0 && CanDrop(from)) { Move(state, from, cell, step); return true; }
            if (IsComing(state.Board, cell, false) || IsOpen(cell)) return false;
            for (int side = -1; side <= 1; side += 2)
            {
                from = Beside(state.Board, cell, side);
                if (from < 0) continue;
                bool room = below[from] >= 0 && spots[below[from]] == Spot.Free;
                if (spots[from] == Spot.Free && IsEntrance(from) && !room) return false;   // 这一步就会补上，下一步滑过来
                if (!CanSlide(from, cell) || CanDrop(from)) continue;
                Move(state, from, cell, step);
                return true;
            }
            return false;
        }

        bool CanSlide(int from, int to) => spots[from] == Spot.Loose && mates[from] == from && LidFits(from, to);

        /// <summary>这里的棋子能不能直落：它占的每一格，下面都空着，而且一样远。</summary>
        /// <param name="soon">下面现在还占着，但是这一步也会往下走的，也算空着。</param>
        bool CanDrop(int cell, bool soon = false)
        {
            int mate = mates[cell];
            return spots[cell] == Spot.Loose && spots[mate] == Spot.Loose
                && below[cell] >= 0 && below[mate] >= 0 && below[cell] - cell == below[mate] - mate
                && HasRoom(cell, below[cell], soon) && HasRoom(mate, below[mate], soon);
        }

        bool HasRoom(int from, int to, bool soon)
            => (spots[to] == Spot.Free || to == mates[from] || (soon && CanDrop(to, true))) && LidFits(from, to);

        /// <summary>带着跟着走的覆盖物，就只能去没有覆盖物的格子，或者那里的那个也正要走。</summary>
        bool LidFits(int from, int to) => lids[from] != Lid.Follows || lids[to] == Lid.None || (lids[to] == Lid.Follows && spots[to] == Spot.Loose);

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
            if (roof == Refill) return top != cell;
            if (roof == Open) return false;
            if (roof >= 0 && spots[roof] == Spot.Loose)
            {
                if (mates[roof] != roof)
                {
                    if (CanDrop(roof, soon: true)) return true;
                }
                else if (lids[roof] != Lid.Follows || lid < 0) return true;
                else top = lid;
            }
            if (top == cell) return false;
            for (int side = -1; side <= 1; side += 2)
            {
                int from = Beside(board, top, side);
                if (from >= 0 && (spots[from] == Spot.Free || CanSlide(from, top)) && IsComing(board, from, lid >= 0)) return true;
            }
            return false;
        }

        /// <summary>这个空格上面什么都没有，也不会补充。</summary>
        bool IsOpen(int cell)
        {
            do cell = above[cell]; while (cell >= 0 && spots[cell] == Spot.Free);
            return cell == Open;
        }

        /// <summary>补充从这里进来：就是补充口，补充口上是下落通道的，是它下面能停的那一格。</summary>
        bool IsEntrance(int cell) => above[cell] == Refill;

        /// <summary>左上（−1）或右上（1）那一格，停不住棋子的就是 −1。</summary>
        int Beside(Board board, int cell, int side)
        {
            int x = board.X(cell) + side, y = board.Y(cell) - 1;
            return board.Inside(x, y) && spots[board.Cell(x, y)] != Spot.Gap ? board.Cell(x, y) : -1;
        }

        void Move(GameState state, int from, int to, int step)
        {
            // 占两格的两格一起走。lower 是下面（或右边）那一格，先走它，另一格才好接上来；只占一格的，两个是同一格。
            int lower = Math.Max(from, mates[from]), upper = Math.Min(from, mates[from]), by = to - from;
            // 一步走一行，中间有穿过去的就一次走好几行。原来在那里的先走开一行，它才能到，所以算好了再动身。
            int rows = state.Board.Y(to) - state.Board.Y(from);
            int start = Math.Max(Math.Max(since[from], step - 1), since[lower + by] + 1 - rows);
            if (upper + by != lower) start = Math.Max(start, since[upper + by] + 1 - rows);

            int segment = Shift(state, Layer.Main, upper, upper + by, start, segments[from]);
            ShiftLid(state, lower, lower + by, start);
            if (upper != lower) ShiftLid(state, upper, upper + by, start);

            Mark(lower, Spot.Free, lower, start, -1);
            Mark(upper, Spot.Free, upper, start, -1);
            Mark(lower + by, Spot.Loose, upper + by, start + rows, segment);
            Mark(upper + by, Spot.Loose, lower + by, start + rows, segment);
        }

        void Mark(int cell, Spot spot, int mate, int time, int segment)
            => (spots[cell], mates[cell], since[cell], segments[cell]) = (spot, mate, time, segment);

        void ShiftLid(GameState state, int from, int to, int start)
        {
            if (lids[from] != Lid.Follows) return;
            lidSegments[to] = Shift(state, Layer.Cover, from, to, start, lidSegments[from]);
            (lids[from], lids[to]) = (Lid.None, Lid.Follows);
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
            var board = state.Board;
            int entrance = cell;
            while (!board.IsEntrance(entrance)) entrance -= board.Width;
            // 补充口上面没有格子了，就从棋盘顶上下来，几颗排着队一起动身，后面的排得高一些；上面还有格子的，都从补充口正上方那一行进来，后面的晚一些动身。
            bool top = true;
            for (int up = entrance - board.Width; up >= 0; up -= board.Width) top &= !board.Exists(up);
            int from = top ? -1 : board.Y(entrance) - 1, rows = board.Y(cell) - from;
            int arrival = Math.Max(Math.Max(rows, since[cell] + 1), step);
            RefillSystem.Spawn(state, entrance, cell, top ? board.Y(cell) - arrival : from, top ? 1 : arrival - rows + 1);
            since[cell] = arrival;
            segments[cell] = state.Events.Count - 1;
            Look(state, cell);
            if (spots[cell] != Spot.Gap || below[cell] < 0) return;
            above[below[cell]] = Refill;   // 补进来的就是通道：改从它下面那一格补，等它停好了再穿过去
            since[below[cell]] = Math.Max(since[below[cell]], arrival + 1);
        }

        void LookAround(GameState state)
        {
            var board = state.Board;
            if (spots.Length != board.CellCount)
            {
                spots = new Spot[board.CellCount];
                mates = new int[board.CellCount];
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
            for (int cell = 0; cell < spots.Length; cell++) Look(state, cell);
            for (int x = 0; x < board.Width; x++)
            {
                int last = state.Config.Level.Spawns.Count > 0 ? Shut : Open;
                for (int cell = x; cell < spots.Length; cell += board.Width)
                {
                    if (!board.Exists(cell)) last = Shut;
                    else if (board.IsEntrance(cell)) last = Refill;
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
            var unit = piece.IsNone ? default : state.World.Get<Unit>(piece);
            bool falls = !piece.IsNone && unit.Width * unit.Height <= 2 && state.World.Has<Fallable>(piece);
            mates[cell] = !falls || unit.IsSingleCell ? cell : cell == unit.Cell ? cell + (unit.Width == 2 ? 1 : state.Board.Width) : unit.Cell;
            spots[cell] = !state.Board.Exists(cell) ? Spot.Gap
                : pressed || (piece.IsNone && BeltSystem.KeepsOut(state, cell)) ? Spot.Stuck
                : piece.IsNone ? Spot.Free
                : state.World.Has<Passage>(piece) ? Spot.Gap
                : falls ? Spot.Loose : Spot.Stuck;
        }
    }
}
