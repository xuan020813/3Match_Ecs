using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 系统对棋盘做的动作：放出、变成、搬动、回血、换色、铺水。每种只有这一种写法，自己记事件，画面照着播。
    /// 能不能放、能不能换，由调用的系统先判断，这里只管做对。匹配、攻击、玩家交换、下落、补充是棋盘的固定流程，不在这里。
    /// </summary>
    static class BoardActions
    {
        /// <summary>
        /// 能不能放出一颗来顶替这一格的：在棋子层、占一格、没有被盖住、可交换，而且是普通棋子，也就是有颜色、可匹配，又没有勾「不会被换掉」的。
        /// 空格不用顶替，返回 false。
        /// </summary>
        public static bool CanBeReplaced(GameState state, int cell)
        {
            var top = state.Board.Top(cell);
            return ActionSystem.CanSwap(state, top) && state.World.TryGet(top, out PieceColor color) && color.Matchable == YesNo.Yes && color.Irreplaceable == YesNo.No;
        }

        /// <summary>开始新的一批，返回它的批号。批号相同的动作同时发生，画面一起播。</summary>
        public static int NewBatch(GameState state) => ++state.Batches;

        /// <summary>
        /// 放出一颗。它要占的格子空着就直接放；同一层有棋子就顶替，原来的算死亡，照常发动，只是报数时标明是被顶替的。
        /// 死亡时也能放回原地：那时格子已经空出来了。
        /// </summary>
        /// <param name="source">谁放出来的，可以已经死了。</param>
        /// <param name="from">它在哪一格，已经死了就是死时所在的格。</param>
        /// <param name="traits">指定放出来的颜色、方向；没有指定的随机。</param>
        /// <param name="batch">和谁是同一批，见 <see cref="NewBatch"/>；不给就自成一批。</param>
        public static Entity Release(GameState state, Entity source, int from, int piece, int to, Traits traits = default, int batch = 0)
        {
            if (batch == 0) batch = NewBatch(state);
            var def = state.Config.Pieces[piece];
            var (width, height) = def.SizeFacing(traits.Direction);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int at = to + state.Board.Cell(x, y);
                    // 顶替的是壳，里面的会露出来，也一起顶替掉。
                    for (var old = state.Board.At(def.Layer, at); !old.IsNone; old = state.Board.At(def.Layer, at)) Lifecycle.Die(state, old, batch);
                }
            var entity = Lifecycle.Create(state, piece, to, traits);
            state.Events.Add(GameEvent.Released(entity, source, from, to, piece, Traits.Of(state.World, entity), batch));
            return entity;
        }

        /// <summary>壳死了，把装在里面的 <paramref name="held"/> 放到它那一格。同一次攻击打不到它，下一次就打得到。</summary>
        public static void Reveal(GameState state, Entity shell, Entity held)
        {
            int cell = state.World.Get<Unit>(shell).Cell;
            ref var unit = ref state.World.Get<Unit>(held);
            unit.Cell = cell;
            Lifecycle.Put(state, held, unit);
            state.HitEnough.Add(held);
            state.Events.Add(GameEvent.Released(held, shell, cell, cell, unit.Piece, Traits.Of(state.World, held), NewBatch(state)));
        }

        /// <summary>原地变成另一种，颜色和方向能沿用的沿用。原来的是离场，不是死亡，自己的效果不会发生。</summary>
        public static Entity Turn(GameState state, Entity entity, int piece)
            => Turn(state, entity, piece, Traits.Of(state.World, entity).For(state.Config.Pieces[piece]));

        /// <summary>同上，颜色和方向不沿用，照 <paramref name="traits"/>；没有指定的随机。</summary>
        public static Entity Turn(GameState state, Entity entity, int piece, Traits traits)
        {
            int cell = state.World.Get<Unit>(entity).Cell;
            Lifecycle.Leave(state, entity);
            return Lifecycle.Spawn(state, piece, cell, traits);
        }

        /// <summary>
        /// 几颗一起搬到别的格，算同一批。先全部拿起，再全部放下，所以能互相占对方的格，也能首尾相接转一圈。
        /// 去的格子要空着，或者上面的也在这一批里。
        /// </summary>
        public static void Move(GameState state, ReadOnlySpan<(Entity Entity, int To)> moves)
        {
            int batch = NewBatch(state);
            foreach (var (entity, _) in moves) state.Board.Take(state.World.Get<Unit>(entity));
            foreach (var (entity, to) in moves)
            {
                ref var unit = ref state.World.Get<Unit>(entity);
                int from = unit.Cell;
                unit.Cell = to;
                Lifecycle.Put(state, entity, unit);
                state.Events.Add(GameEvent.Moved(entity, from, to, batch));
            }
        }

        /// <summary>两颗换位置。不是玩家的操作，不会触发「交换时」。</summary>
        public static void Exchange(GameState state, Entity a, Entity b)
            => Move(state, stackalloc[] { (a, state.World.Get<Unit>(b).Cell), (b, state.World.Get<Unit>(a).Cell) });

        /// <summary>回血，不超过最大值。已经满了就什么也不发生。</summary>
        public static void Heal(GameState state, Entity entity, int amount)
        {
            ref var health = ref state.World.Get<Health>(entity);
            int gained = Math.Min(amount, health.Max - health.Current);
            if (gained <= 0) return;
            health.Current += gained;
            state.Events.Add(GameEvent.Healed(entity, state.World.Get<Unit>(entity).Cell, health.Current));
        }

        /// <summary>换成这种颜色。已经是这种颜色就什么也不发生。</summary>
        public static void Recolor(GameState state, Entity entity, Colors color)
        {
            ref var own = ref state.World.Get<PieceColor>(entity);
            if (own.Value == color) return;
            own.Value = color;
            state.Events.Add(GameEvent.Recolored(entity, state.World.Get<Unit>(entity).Cell, Traits.Of(state.World, entity)));
        }

        /// <summary>把这几格同时铺上水。没有格子的、上面的棋子挡着地面的，还有 <see cref="Water(GameState, Entity, int)"/> 说的，都跳过。</summary>
        /// <param name="source">谁铺的，可以已经死了。</param>
        public static void Water(GameState state, Entity source, ReadOnlySpan<int> cells)
        {
            foreach (int cell in cells)
                if (state.Board.Exists(cell) && AttackSystem.ReachesGround(state, cell)) Water(state, source, cell);
        }

        /// <summary>把这一格铺上水。已经有水的、地面上有东西的，什么也不发生。上面挡不挡由调用的人先看好。</summary>
        public static void Water(GameState state, Entity source, int cell)
        {
            if (state.Board.HasWater(cell) || !state.Board.At(Layer.Ground, cell).IsNone) return;
            state.Board.AddWater(cell);
            state.Events.Add(GameEvent.Watered(source, cell));
            Counts.Report(state, CountKind.Watered, cell);
        }
    }
}
