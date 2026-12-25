using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>棋子上场、离场、死亡。死亡会引起反应，离场不会：被组合消耗、变成另一种都走离场。</summary>
    static class Lifecycle
    {
        /// <param name="traits">指定它的颜色、方向；没有指定的随机。</param>
        /// <param name="components">照这张清单来，关卡里单独设过的用它；不给就是这种棋子平常的样子。</param>
        /// <param name="from">从补充口进来的，从第几行、第 <paramref name="step"/> 步起往下走，见 <see cref="EventKind.Spawned"/>；直接出现在格子里就都是 0。</param>
        public static Entity Spawn(GameState state, int piece, int cell, Traits traits = default, int from = 0, int step = 0, Blueprint components = null)
        {
            var entity = Create(state, piece, cell, traits, components);
            state.Events.Add(GameEvent.Spawned(entity, from, cell, step, piece, Traits.Of(state.World, entity)));
            return entity;
        }

        /// <summary>照关卡里单独设的几项上场，里面装着的也照着装好。</summary>
        public static Entity SpawnAs(GameState state, int piece, int cell, IReadOnlyList<Opening> openings, int from = 0, int step = 0)
        {
            var components = state.Config.Pieces[piece].Components.With(openings);
            var entity = Spawn(state, piece, cell, from: from, step: step, components: components);
            Arrange(state, entity, components, openings);
            return entity;
        }

        /// <summary>里面的照单独设的装进去，里面的里面也一样。开局时顺便记下颜色是不是指定的。</summary>
        static void Arrange(GameState state, Entity entity, Blueprint components, IReadOnlyList<Opening> openings)
        {
            if (!state.Opened && components.TryGet(out PieceColor color) && color.Value != Colors.None) state.ColorsSet.Add(entity);
            for (int i = 0; i < openings.Count; i++)
            {
                var opening = openings[i];
                if (opening.Field.Component.Type != typeof(Container) || !state.World.Has<Container>(entity)) continue;
                int piece = ((PieceRef)opening.Value).Index;
                var inside = state.Config.Pieces[piece].Components.With(opening.Inner);
                Arrange(state, ContainerSystem.Fill(state, entity, piece, inside), inside, opening.Inner);
            }
        }

        /// <summary>摆上棋盘，还没有记事件：怎么来的由调用的人记。</summary>
        /// <param name="cell">给 <see cref="Unit.Nowhere"/> 就先不上棋盘。</param>
        public static Entity Create(GameState state, int piece, int cell, Traits traits, Blueprint components = null)
        {
            var def = state.Config.Pieces[piece];
            var entity = state.World.Create(components ?? def.Components);
            traits.Write(state.World, entity);
            var unit = UnitOf(def, piece, cell, Traits.Of(state.World, entity).Direction);   // 朝哪边定了，才知道占哪几格
            state.World.Set(entity, unit);
            if (unit.OnBoard) Put(state, entity, unit);
            state.Reactions.Spawned(state, entity);
            return entity;
        }

        public static Unit UnitOf(PieceDef def, int piece, int cell, Directions facing)
        {
            var (width, height) = def.SizeFacing(facing);
            return new Unit { Piece = piece, Cell = cell, Layer = def.Layer, Width = width, Height = height };
        }

        /// <summary>放到棋盘上。那里要空着：盖掉别的棋子，它就成了不在棋盘上的活棋子。</summary>
        public static void Put(GameState state, Entity entity, in Unit unit)
        {
            if (!state.Board.IsFree(unit)) throw new InvalidOperationException("第 " + unit.Cell + " 格放不下「" + state.Config.Pieces[unit.Piece].Name + "」：没有这个格子，或者这一层已经有棋子了。");
            state.Board.Put(entity, unit);
        }

        /// <summary>一颗只会死一次：正在通知死亡的，再叫它死也没有反应。不在棋盘上的也死不了。</summary>
        /// <param name="batch">被哪一批放出来的顶替，见 <see cref="BoardActions.Release"/>；不是被顶替的就是 0。</param>
        public static void Die(GameState state, Entity entity, int batch = 0)
        {
            if (!TakeDead(state, entity, batch)) return;
            state.Reactions.Died(state, entity);
            state.World.Destroy(entity);
        }

        /// <summary>几颗一起死：先都拿走，再一颗一颗通知。所以通知到谁，都还查得到别的在哪里，那些格也都已经空了。</summary>
        public static void DieTogether(GameState state, IEnumerable<Entity> entities)
        {
            var dead = entities.Where(entity => TakeDead(state, entity, 0)).ToList();
            foreach (var entity in dead) state.Reactions.Died(state, entity);
            foreach (var entity in dead) state.World.Destroy(entity);
        }

        /// <summary>记下死亡，从棋盘上拿走，报数。已经在死亡的、不在棋盘上的返回 false。</summary>
        static bool TakeDead(GameState state, Entity entity, int batch)
        {
            var unit = state.World.Get<Unit>(entity);
            if (!unit.OnBoard || state.Board.At(unit.Layer, unit.Cell) != entity) return false;
            state.Events.Add(GameEvent.Died(entity, unit.Cell, batch));
            state.Board.Take(unit);   // 先拿走再通知，这时就能在原地放出别的
            Counts.Report(state, CountKind.Cleared, entity, replaced: batch != 0);
            return true;
        }

        public static void Leave(GameState state, Entity entity)
        {
            var unit = state.World.Get<Unit>(entity);
            state.Events.Add(GameEvent.Left(entity, unit.Cell));
            state.Board.Take(unit);
            ContainerSystem.Discard(state, entity);
            state.World.Destroy(entity);
        }
    }
}
