using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 编辑器里试棋子用的一局。规则和正式的一样，另外多了几件玩家做不到的事：放一个棋子、直接打掉一个棋子、对一格造成一次伤害、换颜色和方向。
    /// 正式对局和录像里没有这些。
    /// </summary>
    public sealed class Sandbox
    {
        readonly BoardRunner runner = new BoardRunner();

        /// <param name="keys">开局带着哪些 key。</param>
        public Sandbox(GameConfig config, IEnumerable<string> keys = null) { State = runner.NewGame(config, 1, keys); }

        /// <summary>关卡刚摆好、还没有开始的样子：没有随机的，也不下落。只能看，不能接着玩。</summary>
        public static GameState Lay(GameConfig config) => new BoardRunner().Lay(config);

        public GameState State { get; }

        public StepResult Swap(int from, int to) => runner.Step(State, PlayerInput.Swap(from, to));

        /// <summary>这个棋子能不能放在这里：每一格都在棋盘里，而且同一层还空着。占哪几格要看它朝哪边。</summary>
        public bool Fits(int piece, int cell, Traits traits = default)
            => State.Board.IsFree(Lifecycle.UnitOf(State.Config.Pieces[piece], piece, cell, traits.Direction));

        /// <summary>放一个棋子，算到盘面稳定：下面空着就会掉下去。要先用 <see cref="Fits"/> 确认放得下。</summary>
        public IReadOnlyList<GameEvent> Place(int piece, int cell, Traits traits)
        {
            runner.Place(State, piece, cell, traits);
            return State.Events;
        }

        /// <summary>打掉这一格的棋子。它自己点了就会触发的话，走它自己的触发。没有血量的、不扣血的打不掉，返回不成立。</summary>
        public StepResult Destroy(int cell)
        {
            var click = PlayerInput.Click(cell);
            var result = runner.Step(State, click);
            if (result.Reject != Reject.NotClickable) return result;
            var entity = State.Board.TopOrGround(cell);
            if (entity.IsNone || !State.World.TryGet(entity, out Health health) || health.KeepsHealth == YesNo.Yes) return result;
            if (State.Board.Top(cell).IsNone)   // 地面点不到，直接打掉
            {
                runner.Hit(State, cell, DamageKinds.None, health.Current);
                return new StepResult(Reject.None, State.Events, State.Outcome, State.MovesLeft, State.Checksum());
            }
            // 先排好一次足够打死它的攻击再点：点击引起了攻击，这一步就成立，后面照平常结算。
            State.Attacks.Enqueue(new Attack(Entity.None, DamageKinds.None, health.Current, cell), stackalloc int[] { cell });
            return runner.Step(State, click);
        }

        /// <summary>
        /// 对这一格造成 1 点这种伤害，后面照平常结算。只打这一格，不带颜色，也不带溅射。
        /// 最上层的和地面都打不动，就什么也不发生，返回 false。
        /// </summary>
        public bool Hit(int cell, DamageKinds kind)
        {
            Entity top = State.Board.Top(cell), ground = State.Board.At(Layer.Ground, cell);
            bool hurts = !top.IsNone && AttackSystem.Accepts(State, top, kind, Colors.None);
            if (!hurts && (ground.IsNone || !AttackSystem.ReachesGround(State, cell) || !AttackSystem.Accepts(State, ground, kind, Colors.None))) return false;
            runner.Hit(State, cell, kind, 1);
            return true;
        }

        /// <summary>
        /// 换一种颜色或方向，它要能是这个样子。不会马上连线，要等下一次操作。
        /// 占的格子跟着朝向变，左上角那一格不动；转过去放不下，就不换，返回 false。
        /// </summary>
        public bool Change(int cell, Traits traits)
        {
            var entity = State.Board.TopOrGround(cell);
            if (entity.IsNone) return false;
            ref var unit = ref State.World.Get<Unit>(entity);
            var def = State.Config.Pieces[unit.Piece];
            if (!traits.Suits(def)) return false;
            var facing = traits.Direction != Directions.None ? traits.Direction : Traits.Of(State.World, entity).Direction;
            var turned = Lifecycle.UnitOf(def, unit.Piece, unit.Cell, facing);
            State.Board.Take(unit);
            bool fits = State.Board.IsFree(turned);
            if (fits)
            {
                unit = turned;
                traits.Write(State.World, entity);
            }
            State.Board.Put(entity, unit);
            return fits;
        }
    }
}
