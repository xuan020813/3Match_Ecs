using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>等着放出的一次。放的棋子可能已经不在了，要用的都抄在这里。</summary>
    readonly struct Production
    {
        public Production(Entity source, Unit unit, Traits traits, in Producer producer) { Source = source; Unit = unit; Traits = traits; Producer = producer; }
        public readonly Entity Source;
        public readonly Unit Unit;
        public readonly Traits Traits;
        public readonly Producer Producer;
    }

    /// <summary>「产出」：到了时候先排队，等一轮打完再放，免得换掉正要挨打的。几颗同时到，谁先到谁先放、先挑格子。</summary>
    sealed class ProducerSystem : IOnSpawned, IOnHurt, IOnEmptied, IOnDied, IOnAttacksDone, IYields
    {
        public void OnSpawned(GameState state, Entity entity)
        {
            if (!state.World.Has<Producer>(entity)) return;
            ref var producer = ref state.World.Get<Producer>(entity);
            producer.Limited = producer.Left > 0 ? YesNo.Yes : YesNo.No;
        }

        public void OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell) => LineUp(state, entity, ProduceWhen.Struck);
        public bool OnEmptied(GameState state, Entity entity) => LineUp(state, entity, ProduceWhen.Emptied);
        public void OnDied(GameState state, Entity entity) => LineUp(state, entity, ProduceWhen.Cleared);

        static bool LineUp(GameState state, Entity entity, ProduceWhen when)
        {
            if (!state.World.TryGet(entity, out Producer producer) || producer.When != when) return false;
            state.Productions.Enqueue(new Production(entity, state.World.Get<Unit>(entity), Traits.Of(state.World, entity), producer), default);
            return true;
        }

        public void OnAttacksDone(GameState state)
        {
            while (state.Productions.TryDequeue(out var production, out _)) Produce(state, production);
        }

        static void Produce(GameState state, in Production production)
        {
            var (source, producer) = (production.Source, production.Producer);
            if (producer.When != ProduceWhen.Emptied) { PlaceAll(state, production); return; }
            if (!state.World.IsAlive(source)) return;   // 等着的时候被带走了
            bool limited = producer.Limited == YesNo.Yes;
            if (limited || !IsEnough(state, producer, onBoard: false)) PlaceAll(state, production);
            BoardActions.Heal(state, source, int.MaxValue);
            if (limited ? state.World.Get<Producer>(source).Left == 0 : IsEnough(state, producer, onBoard: true))
                foreach (var one in Sharing(state, source)) state.World.Get<Producer>(one).Spent = YesNo.Yes;
        }

        static void PlaceAll(GameState state, in Production production)
        {
            var producer = production.Producer;
            int batch = BoardActions.NewBatch(state), newest = state.World.Count == 0 ? 0 : state.World.At(state.World.Count - 1).Id;
            foreach (int piece in Kinds(state.Config, producer))
            {
                int most = producer.Count == 0 ? int.MaxValue : producer.Count;
                if (producer.Limited == YesNo.No) { Place(state, production, piece, most, batch, newest); continue; }
                int made = Place(state, production, piece, Math.Min(most, state.World.Get<Producer>(production.Source).Left), batch, newest);
                foreach (var one in Sharing(state, production.Source)) state.World.Get<Producer>(one).Left -= made;
            }
        }

        /// <summary>放出来的够不够完成目标了。没有写要消除它们的目标，就一直不够。</summary>
        /// <param name="onBoard">场上已经有的算不算；不算就是要已经完成。</param>
        static bool IsEnough(GameState state, in Producer producer, bool onBoard)
        {
            var kinds = Kinds(state.Config, producer);
            bool any = false;
            foreach (var progress in state.GoalList)
            {
                var goal = progress.Goal;
                if (goal.Kind != CountKind.Cleared || !kinds.Contains(goal.Piece)) continue;
                int left = progress.Left;
                for (int i = 0; onBoard && i < state.World.Count; i++)
                {
                    var unit = state.World.Get<Unit>(state.World.At(i));
                    if (unit.OnBoard && goal.Covers(unit.Piece, Traits.Of(state.World, state.World.At(i)).Color)) left--;
                }
                if (left > 0) return false;
                any = true;
            }
            return any;
        }

        static List<int> Kinds(GameConfig config, in Producer producer) => producer.Pieces.ToList().Select(config.Replaced).ToList();

        /// <summary>放一种，格子比要放的多才抽。返回放了几个。</summary>
        /// <param name="newest">开始放以前最新的实体编号。</param>
        static int Place(GameState state, in Production production, int piece, int most, int batch, int newest)
        {
            var (board, unit, producer) = (state.Board, production.Unit, production.Producer);
            Span<int> area = stackalloc int[board.CellCount];
            int count = (producer.Where == ProduceWhere.Around ? producer.Area : new Area(AreaShape.Board)).Cells(board, unit.Cell, unit.Width, unit.Height, production.Traits.Axis, area);
            var cells = new List<int>();
            for (int i = 0; i < count; i++) if (Fits(state, production, piece, area[i], newest)) cells.Add(area[i]);

            int made = 0;
            while (made < most && cells.Count > 0)
            {
                int choices = producer.Where == ProduceWhere.FromTop ? cells.Count(cell => board.Y(cell) == board.Y(cells[0])) : cells.Count;
                int at = choices > most - made ? state.Rng.Range(choices) : 0, to = cells[at];
                cells.RemoveAt(at);
                if (!Fits(state, production, piece, to, newest)) continue;   // 占多格的，被前面刚放的压住了
                var def = state.Config.Pieces[piece];
                var ground = def.Layer == Layer.Ground ? board.At(Layer.Ground, to) : Entity.None;
                if (!ground.IsNone) BoardActions.Heal(state, ground, int.MaxValue);
                else BoardActions.Release(state, production.Source, unit.Cell, piece, to, producer.SameColor == YesNo.Yes ? new Traits(production.Traits.Color).For(def) : default, batch);
                made++;
            }
            return made;
        }

        /// <summary>这种棋子能不能放在这里，占多格的每一格都要行。</summary>
        static bool Fits(GameState state, in Production production, int piece, int cell, int newest)
        {
            var (board, def) = (state.Board, state.Config.Pieces[piece]);
            for (int y = board.Y(cell); y < board.Y(cell) + def.Height; y++)
                for (int x = board.X(cell); x < board.X(cell) + def.Width; x++)
                {
                    if (!board.Inside(x, y) || !board.Exists(board.Cell(x, y))) return false;
                    int at = board.Cell(x, y);
                    bool fits = def.Layer == Layer.Main ? FitsMain(state, production, at, newest)
                        : def.Layer == Layer.Ground ? FitsGround(state, piece, at, production.Producer.Where == ProduceWhere.Around)
                        : board.At(Layer.Cover, at).IsNone;
                    if (!fits) return false;
                }
            return true;
        }

        static bool FitsMain(GameState state, in Production production, int cell, int newest)
        {
            var top = state.Board.Top(cell);
            if (top.IsNone) return true;
            if (!BoardActions.CanBeReplaced(state, cell) || top.Id > newest) return false;   // 这一次刚放出来的，不能又被换掉
            return production.Producer.SameColor == YesNo.No || Traits.Of(state.World, top).Color != production.Traits.Color;
        }

        /// <summary>铺满一片的，只避开永远待在上面的；全盘里挑的，只挑空的和上面换得动的，不去补满已有的。</summary>
        static bool FitsGround(GameState state, int piece, int cell, bool fills)
        {
            var ground = state.Board.At(Layer.Ground, cell);
            if (!ground.IsNone) return fills && state.World.Get<Unit>(ground).Piece == piece && state.World.TryGet(ground, out Health health) && health.Current < health.Max;
            var top = state.Board.Top(cell);
            return fills ? !IsForever(state, state.Board.At(Layer.Main, cell)) : top.IsNone || ActionSystem.CanSwap(state, top);
        }

        /// <summary>永远待在那里：打不掉，自己走不开，没有和谁一组等着被带走、被吃掉，目标完成后也不离场。</summary>
        static bool IsForever(GameState state, Entity entity)
        {
            if (entity.IsNone) return false;
            if (state.World.TryGet(entity, out Producer producer) && producer.When == ProduceWhen.Emptied) return true;
            if (state.World.TryGet(entity, out Health health) && health.KeepsHealth == YesNo.No) return false;
            if (state.World.TryGet(entity, out Becomes becomes) && becomes.GoalDone.IsLeave) return false;
            return !state.World.Has<Swappable>(entity) && !state.World.Has<Fallable>(entity) && Groups.Of(state, entity) == 0;
        }

        /// <summary>和它合用一个总数的，自己也在内。还装在壳里的也算。</summary>
        static List<Entity> Sharing(GameState state, Entity entity)
        {
            int group = Groups.Of(state, entity);
            var sharing = new List<Entity>();
            for (int i = 0; i < state.World.Count; i++)
            {
                var other = state.World.At(i);
                if (other == entity || (group != 0 && Groups.Of(state, other) == group && state.World.TryGet(other, out Producer producer) && producer.Limited == YesNo.Yes)) sharing.Add(other);
            }
            return sharing;
        }

        /// <summary>
        /// 说得准的才算：写了几个的，被消除时放一次，从尾巴往回收的链条一节放一次；有总数的，剩下的平分给合用的几颗，加起来正好。
        /// 放满的、没有总数又打不完的不算。
        /// </summary>
        public int YieldOf(GameState state, Entity entity, int piece, Colors colors)
        {
            if (!state.World.TryGet(entity, out Producer producer)) return 0;
            int count = producer.Count;
            if (producer.When == ProduceWhen.Struck && !(state.World.TryGet(entity, out Chain chain) && chain.Kind == ChainKind.TailRetracts)) return 0;
            if (producer.When == ProduceWhen.Emptied)
            {
                if (producer.Limited == YesNo.No || producer.Pieces.ToList().Count > 1) return 0;   // 好几种合用一个总数，说不准各有几个
                var sharing = Sharing(state, entity);
                count = producer.Left / sharing.Count + (sharing.IndexOf(entity) < producer.Left % sharing.Count ? 1 : 0);
            }
            return count == 0 ? 0 : count * OneOfEach(state.Config, producer, Traits.Of(state.World, entity).Color, piece, colors);
        }

        /// <summary>每种放一个，一共有几颗 <paramref name="piece"/>，连同它们被消除后再放出来的。</summary>
        /// <param name="own">放的那一颗是什么颜色，说不准就是可能的几种。</param>
        static int OneOfEach(GameConfig config, in Producer producer, Colors own, int piece, Colors colors)
        {
            int count = 0;
            foreach (int kind in Kinds(config, producer))
            {
                var components = config.Pieces[kind].Components;
                components.TryGet(out PieceColor color);
                var likely = color.Options & (producer.SameColor == YesNo.Yes ? own : config.Level.Colors);
                if (kind == piece && (colors == Colors.None || (likely != Colors.None && (likely & ~colors) == 0))) count++;
                if (components.TryGet(out Producer next) && next.When == ProduceWhen.Cleared && next.Count > 0) count += next.Count * OneOfEach(config, next, likely, piece, colors);
            }
            return count;
        }
    }
}
