using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>等着出发的一次寻路。发起的棋子这时已经不在棋盘上了，要用的都抄在这里。</summary>
    readonly struct SeekShot
    {
        public SeekShot(Entity source, int piece, int from, in Seek seek) { Source = source; Piece = piece; From = from; Seek = seek; }
        public readonly Entity Source;
        public readonly int Piece;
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
            for (int i = 0; i < seek.Count; i++) state.Seeks.Enqueue(new SeekShot(entity, unit.Piece, unit.Cell, seek), default);
        }

        /// <summary>放出排在最前面的一次：选好终点，对它排上一次攻击。没有能选的终点就跳过。全放完了返回 false。</summary>
        public static bool LaunchNext(GameState state)
        {
            while (state.Seeks.TryDequeue(out var shot, out _))
            {
                int to = FindEnd(state);
                if (to < 0) continue;
                state.Events.Add(GameEvent.Flew(shot.Source, shot.Piece, shot.From, to));
                Span<int> cells = stackalloc int[state.Board.CellCount];
                int count = shot.Seek.Area.Cells(state.Board, to, 1, 1, cells);
                state.Attacks.Enqueue(new Attack(shot.Source, shot.Seek.Kind, shot.Seek.Damage, to), cells.Slice(0, count));
                return true;
            }
            return false;
        }

        /// <summary>最上层棋子的优先级最高的一格，一样高的等可能地选；一格都没有就是 −1。占多格的棋子，每一格都算一个。</summary>
        static int FindEnd(GameState state)
        {
            int best = -1, count = 0;
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                int priority = PriorityAt(state, cell);
                if (priority < 0 || priority < best) continue;
                if (priority > best) { best = priority; count = 0; }
                count++;
            }
            if (count == 0) return -1;
            int skip = state.Rng.Range(count);
            for (int cell = 0; ; cell++)
                if (PriorityAt(state, cell) == best && skip-- == 0) return cell;
        }

        static int PriorityAt(GameState state, int cell)
        {
            var entity = state.Board.Top(cell);
            return !entity.IsNone && state.World.TryGet(entity, out SeekPriority priority) ? priority.Value : -1;
        }
    }
}
