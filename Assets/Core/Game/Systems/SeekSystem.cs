using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>等着出发的一次寻路。发起的棋子这时已经不在棋盘上了，要用的都抄在这里。</summary>
    readonly struct SeekShot
    {
        public SeekShot(Entity source, int piece, Traits traits, int from, in Seek seek) { Source = source; Piece = piece; Traits = traits; From = from; Seek = seek; }
        public readonly Entity Source;
        public readonly int Piece;
        public readonly Traits Traits;
        public readonly int From;
        public readonly Seek Seek;
    }

    /// <summary>带「寻路」的棋子死亡时排上队，等爆炸和连锁都打完，由 <see cref="BoardRunner"/> 一次一次放出去。</summary>
    sealed class SeekSystem : IOnDied
    {
        public void OnDied(GameState state, Entity entity)
        {
            if (!state.World.TryGet(entity, out Seek seek)) return;
            var unit = state.World.Get<Unit>(entity);
            var shot = new SeekShot(entity, unit.Piece, Traits.Of(state.World, entity), unit.Cell, seek);
            for (int i = 0; i < seek.Count; i++) state.Seeks.Enqueue(shot, default);
        }

        /// <summary>放出排在最前面的一次：选好终点，对它排上一次攻击。没有能选的终点就跳过，也不抽随机数。全放完了返回 false。</summary>
        public static bool LaunchNext(GameState state)
        {
            while (state.Seeks.TryDequeue(out var shot, out _))
            {
                int to = FindEnd(state, shot);
                if (to < 0) continue;
                state.Events.Add(GameEvent.Flew(shot.Source, shot.Piece, shot.Traits, shot.From, to));
                Span<int> cells = stackalloc int[state.Board.CellCount];
                int count = shot.Seek.Area.Cells(state.Board, to, 1, 1, shot.Traits.Axis, cells);
                state.Attacks.Enqueue(new Attack(shot.Source, shot.Seek.Kind, shot.Seek.Damage, to, axis: shot.Traits.Axis, area: shot.Seek.Area,
                    victim: shot.Seek.Destroys == YesNo.Yes ? TargetAt(state, shot.Seek, to) : Entity.None), cells.Slice(0, count));
                return true;
            }
            return false;
        }

        /// <summary>
        /// 从每一个能选的格子里挑最好的：照「终点规则」逐项比，前一项分不出才比下一项，都一样就等可能地选。
        /// 一格都没有就是 −1。占多格的棋子，每一格都算一个。
        /// </summary>
        static int FindEnd(GameState state, in SeekShot shot)
        {
            var seek = shot.Seek;
            Span<int> ends = stackalloc int[state.Board.CellCount];
            Span<int> best = stackalloc int[SeekOrder.Length], score = stackalloc int[SeekOrder.Length];
            int count = 0;
            bool stops = BlastLines.AnyStop(state, seek.Area.Shape);
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                if (TargetAt(state, seek, cell).IsNone) continue;
                for (int i = 0; i < score.Length; i++) score[i] = Score(state, shot, seek.Order[i], cell, stops);
                int order = count == 0 ? 1 : score.SequenceCompareTo(best);
                if (order < 0) continue;
                if (order > 0) { score.CopyTo(best); count = 0; }
                ends[count++] = cell;
            }
            return count == 0 ? -1 : ends[state.Rng.Range(count)];
        }

        /// <summary>飞到这一格是冲着谁去的，不能选这一格就是 None。</summary>
        static Entity TargetAt(GameState state, in Seek seek, int cell)
        {
            if (seek.Pieces.IsEmpty) return CanHit(state, seek.Kind, cell) ? state.Board.Top(cell) : Entity.None;
            for (var layer = Layer.Cover; layer >= Layer.Ground; layer--)
            {
                var entity = state.Board.At(layer, cell);
                if (!entity.IsNone && seek.Pieces.Has(state.World.Get<Unit>(entity).Piece)) return entity;
            }
            return Entity.None;
        }

        /// <summary>最上层的打得动，又不是自己能触发的棋子（特殊棋子留给玩家用）。</summary>
        static bool CanHit(GameState state, DamageKinds kind, int cell)
        {
            var entity = state.Board.Top(cell);
            return !entity.IsNone && !state.World.Has<Trigger>(entity) && AttackSystem.Accepts(state, entity, kind, Colors.None);
        }

        /// <summary>落在这一格，这一项是多少，越大越好。</summary>
        /// <param name="stops">场上有挡得住这种伤害范围的，被它挡在后面的格不算。</param>
        static int Score(GameState state, in SeekShot shot, SeekRule rule, int end, bool stops)
        {
            if (rule == SeekRule.None) return 0;
            if (rule == SeekRule.LowestHealth) return state.World.TryGet(TargetAt(state, shot.Seek, end), out Health health) ? -health.Current : 0;   // 指定的可以没有血量
            Span<int> cells = stackalloc int[state.Board.CellCount];
            int count = shot.Seek.Area.Cells(state.Board, end, 1, 1, shot.Traits.Axis, cells), fits = 0;
            if (stops) count = BlastLines.Trim(state, shot.Seek.Area, end, 1, 1, shot.Traits.Axis, cells.Slice(0, count));
            for (int i = 0; i < count; i++)
                if ((CanHit(state, shot.Seek.Kind, cells[i]) && Fits(state, rule, state.Board.Top(cells[i])))
                    || (rule == SeekRule.Goal && GroundAdvances(state, shot.Seek.Kind, cells[i]))) fits++;
            return fits;
        }

        /// <summary>这一格的地面打得到，打了又能推进目标。</summary>
        static bool GroundAdvances(GameState state, DamageKinds kind, int cell)
        {
            var ground = state.Board.At(Layer.Ground, cell);
            return !ground.IsNone && AttackSystem.ReachesGround(state, cell) && AttackSystem.Accepts(state, ground, kind, Colors.None) && GoalSystem.Advances(state, ground);
        }

        static bool Fits(GameState state, SeekRule rule, Entity entity)
        {
            switch (rule)
            {
                case SeekRule.Cover: return state.World.Get<Unit>(entity).Layer == Layer.Cover;
                case SeekRule.Obstacle: return !state.World.TryGet(entity, out PieceColor color) || color.Matchable == YesNo.No;
                case SeekRule.ExplosionOnly: return state.World.Get<Health>(entity).Takes == DamageKinds.Explosion;
                case SeekRule.Goal: return GoalSystem.Advances(state, entity);
                default: throw new ArgumentOutOfRangeException(nameof(rule));
            }
        }
    }
}
