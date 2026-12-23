using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 执行玩家的操作。成不成立只有一条标准：做了以后有没有引起什么——能匹配，有组合，或有系统发起了攻击。
    /// 不成立时局面原样不动。
    /// </summary>
    sealed class ActionSystem
    {
        readonly Reactions reactions;
        readonly MatchSystem match;
        readonly MergeSystem merge;

        public ActionSystem(Reactions reactions, MatchSystem match, MergeSystem merge)
        {
            this.reactions = reactions;
            this.match = match;
            this.merge = merge;
        }

        public Reject Run(GameState state, PlayerInput input)
            => input.Kind == InputKind.Swap ? Swap(state, input.From, input.To) : Click(state, input.From);

        Reject Swap(GameState state, int from, int to)
        {
            var board = state.Board;
            if (!board.Exists(from) || !board.Exists(to)) return Reject.NoCell;
            if (!board.Adjacent(from, to)) return Reject.NotAdjacent;
            var a = board.Top(from);
            var b = board.Top(to);
            if (!CanSwap(state, a) || !CanSwap(state, b)) return Reject.NotSwappable;

            Exchange(state, a, b);
            state.Events.Add(GameEvent.Swapped(a, b, from, to));
            if (merge.TryCombine(state, a, b, from, to)) return Reject.None;   // 组合了就不再各自触发
            reactions.Swapped(state, a, b);
            reactions.Swapped(state, b, a);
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
            reactions.Clicked(state, entity);
            if (state.Attacks.Count > 0) return Reject.None;
            state.Events.Clear();
            return Reject.NotClickable;
        }

        static bool CanSwap(GameState state, Entity entity)
        {
            if (entity.IsNone) return false;
            var unit = state.World.Get<Unit>(entity);
            return unit.Layer == Layer.Main && unit.IsSingleCell && state.World.Has<Swappable>(entity);
        }

        static void Exchange(GameState state, Entity a, Entity b)
        {
            ref var first = ref state.World.Get<Unit>(a);
            ref var second = ref state.World.Get<Unit>(b);
            (first.Cell, second.Cell) = (second.Cell, first.Cell);
            state.Board.Put(a, first);
            state.Board.Put(b, second);
        }
    }
}
