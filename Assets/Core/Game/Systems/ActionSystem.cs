using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 执行玩家的操作。成不成立只有一条标准：做了以后有没有引起什么——能匹配，有组合，或有系统发起了攻击。
    /// 不成立时局面原样不动。
    /// </summary>
    sealed class ActionSystem
    {
        readonly MatchSystem match;
        readonly MergeSystem merge;

        public ActionSystem(MatchSystem match, MergeSystem merge)
        {
            this.match = match;
            this.merge = merge;
        }

        public Reject Run(GameState state, PlayerInput input)
            => input.Kind == InputKind.Swap ? TrySwap(state, input.From, input.To) : Click(state, input.From);

        Reject TrySwap(GameState state, int from, int to)
        {
            var board = state.Board;
            if (!board.Exists(from) || !board.Exists(to)) return Reject.NoCell;
            if (!board.Adjacent(from, to)) return Reject.NotAdjacent;
            var a = board.Top(from);
            var b = board.Top(to);
            if (!CanSwap(state, a) || !CanSwap(state, b)) return Reject.NotSwappable;

            if (merge.TryCombine(state, a, b, from, to)) return Reject.None;   // 组合了就不换位置，也不各自触发
            Exchange(state, a, b);
            state.Events.Add(GameEvent.Swapped(a, b, from, to));
            state.Reactions.Swapped(state, a, b);
            state.Reactions.Swapped(state, b, a);
            if (state.Attacks.Count > 0 || match.Any(state)) return Reject.None;

            Exchange(state, a, b);
            state.Events.Clear();
            return Reject.NoEffect;
        }

        Reject Click(GameState state, int cell)
        {
            if (!state.Board.Exists(cell)) return Reject.NoCell;
            var entity = state.Board.Top(cell);
            if (entity.IsNone) return Reject.NotClickable;
            state.Events.Add(GameEvent.Clicked(entity, cell));
            state.Reactions.Clicked(state, entity);
            if (state.Attacks.Count > 0) return Reject.None;
            state.Events.Clear();
            return Reject.NotClickable;
        }

        /// <summary>玩家有没有能做的操作。只看，不改局面。标准和真的去做一样。</summary>
        public bool AnyMove(GameState state)
        {
            var board = state.Board;
            for (int cell = 0; cell < board.CellCount; cell++)
            {
                if (!board.Exists(cell) || board.Top(cell).IsNone) continue;
                if (state.World.TryGet(board.Top(cell), out Trigger trigger) && trigger.OnClick == YesNo.Yes) return true;
                if (board.X(cell) + 1 < board.Width && SwapWorks(state, cell, cell + 1)) return true;
                if (board.Y(cell) + 1 < board.Height && SwapWorks(state, cell, cell + board.Width)) return true;
            }
            return false;
        }

        static bool SwapWorks(GameState state, int from, int to)
        {
            if (!state.Board.Exists(to)) return false;
            var a = state.Board.Top(from);
            var b = state.Board.Top(to);
            if (!CanSwap(state, a) || !CanSwap(state, b)) return false;
            if (MergeSystem.ProductOf(state, a, b) >= 0 || TriggerSystem.GoesOffOnSwap(state, a) || TriggerSystem.GoesOffOnSwap(state, b)) return true;
            Exchange(state, a, b);
            bool works = MatchSystem.MatchesAt(state, from) || MatchSystem.MatchesAt(state, to);
            Exchange(state, a, b);
            return works;
        }

        /// <summary>它自己能不能换位置：在棋子层、占一格、可交换。没有棋子就不能。</summary>
        public static bool CanSwap(GameState state, Entity entity)
        {
            if (entity.IsNone) return false;
            var unit = state.World.Get<Unit>(entity);
            return unit.Layer == Layer.Main && unit.IsSingleCell && state.World.Has<Swappable>(entity);
        }

        /// <summary>直接换过去，不管消不消得掉，也不触发、不组合。能不能换要先问 <see cref="CanSwap"/>。</summary>
        public static void Swap(GameState state, int from, int to)
        {
            Entity a = state.Board.Top(from), b = state.Board.Top(to);
            Exchange(state, a, b);
            state.Events.Add(GameEvent.Swapped(a, b, from, to));
        }

        /// <summary>只把两颗对调，不记事件。试完要再对调回来。</summary>
        public static void Exchange(GameState state, Entity a, Entity b)
        {
            ref var first = ref state.World.Get<Unit>(a);
            ref var second = ref state.World.Get<Unit>(b);
            (first.Cell, second.Cell) = (second.Cell, first.Cell);
            state.Board.Put(a, first);
            state.Board.Put(b, second);
        }
    }
}
