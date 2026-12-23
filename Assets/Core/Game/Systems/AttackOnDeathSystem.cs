using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>带「死亡时攻击」的棋子死亡时，对以它为中心的一片发起爆炸攻击。</summary>
    sealed class AttackOnDeathSystem : IOnDied
    {
        public void OnDied(GameState state, Entity entity)
        {
            if (!state.World.TryGet(entity, out AttackOnDeath attack)) return;
            var board = state.Board;
            var unit = state.World.Get<Unit>(entity);
            int left = board.X(unit.Cell) - (attack.Area.Width - unit.Width) / 2;
            int top = board.Y(unit.Cell) - (attack.Area.Height - unit.Height) / 2;

            Span<int> cells = stackalloc int[board.CellCount];
            int count = 0;
            for (int y = Math.Max(0, top); y < Math.Min(board.Height, top + attack.Area.Height); y++)
                for (int x = Math.Max(0, left); x < Math.Min(board.Width, left + attack.Area.Width); x++)
                    if (board.Exists(board.Cell(x, y))) cells[count++] = board.Cell(x, y);
            state.Attacks.Enqueue(new Attack(entity, DamageKinds.Explosion, attack.Damage, unit.Cell), cells.Slice(0, count));
        }
    }
}
