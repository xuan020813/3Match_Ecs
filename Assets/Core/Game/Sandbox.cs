using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 编辑器里试棋子用的一局。规则和正式的一样，另外多了几件玩家做不到的事：放一个棋子、直接打掉一个棋子、换颜色。
    /// 正式对局和录像里没有这些。
    /// </summary>
    public sealed class Sandbox
    {
        readonly BoardRunner runner = new BoardRunner();

        public Sandbox(GameConfig config) { State = runner.NewGame(config, 1); }

        public GameState State { get; }

        public StepResult Swap(int from, int to) => runner.Step(State, PlayerInput.Swap(from, to));

        /// <summary>这个棋子能不能放在这里：每一格都在棋盘里，而且同一层还空着。</summary>
        public bool Fits(int piece, int cell)
        {
            var board = State.Board;
            var def = State.Config.Pieces[piece];
            for (int y = 0; y < def.Height; y++)
                for (int x = 0; x < def.Width; x++)
                {
                    int column = board.X(cell) + x, row = board.Y(cell) + y;
                    if (cell < 0 || !board.Inside(column, row)) return false;
                    int at = board.Cell(column, row);
                    if (!board.Exists(at) || !board.At(def.Layer, at).IsNone) return false;
                }
            return true;
        }

        /// <summary>放一个棋子，算到盘面稳定：下面空着就会掉下去。要先用 <see cref="Fits"/> 确认放得下。</summary>
        public IReadOnlyList<GameEvent> Place(int piece, int cell, Colors color)
        {
            runner.Place(State, piece, cell, color);
            return State.Events;
        }

        /// <summary>打掉这一格的棋子。它自己点了就会引爆的话，走它自己的引爆。没有血量的打不掉，返回不成立。</summary>
        public StepResult Destroy(int cell)
        {
            var click = PlayerInput.Click(cell);
            var result = runner.Step(State, click);
            if (result.Reject != Reject.NotClickable) return result;
            var entity = State.Board.Top(cell);
            if (entity.IsNone || !State.World.TryGet(entity, out Health health) || health.Takes == DamageKinds.None) return result;
            // 先排好一次足够打死它的攻击再点：点击引起了攻击，这一步就成立，后面照平常结算。
            var kind = (health.Takes & DamageKinds.Match) != 0 ? DamageKinds.Match : health.Takes;
            State.Attacks.Enqueue(new Attack(Entity.None, kind, health.Current, cell), stackalloc int[] { cell });
            return runner.Step(State, click);
        }

        /// <summary>换一种颜色。不会马上连线，要等下一次操作。</summary>
        public void Paint(int cell, Colors color)
        {
            var entity = State.Board.Top(cell);
            if (!entity.IsNone && State.World.Has<PieceColor>(entity)) State.World.Get<PieceColor>(entity).Value = color;
        }
    }
}
