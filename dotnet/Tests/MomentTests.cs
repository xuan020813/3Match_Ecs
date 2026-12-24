using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>组件能做事的那些时刻：什么时候到，几次，能改什么。用的是只在测试里有的系统。</summary>
    public class MomentTests
    {
        /// <summary>每个时刻都能接的系统，没有接的就当没有这回事。</summary>
        sealed class Probe : IGuard, IOnHurt, IOnEmptied, IOnDied, IOnAttacksDone, IOnFirstFall, IOnTurnEnd
        {
            public Func<GameState, Entity, DamageKinds, Colors, bool> Guard = (state, entity, kind, color) => true;
            public Func<GameState, Entity, bool> Emptied = (state, entity) => false;
            public Action<GameState, Entity, int> Hurt = (state, entity, cell) => { };
            public Action<GameState> AttacksDone = state => { }, FirstFall = state => { }, TurnEnd = state => { };
            public Action<GameState, Entity> Died = (state, entity) => { };

            bool IGuard.CanHurt(GameState state, Entity entity, DamageKinds kind, Colors color) => Guard(state, entity, kind, color);
            void IOnHurt.OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell) => Hurt(state, entity, cell);
            bool IOnEmptied.OnEmptied(GameState state, Entity entity) => Emptied(state, entity);
            void IOnDied.OnDied(GameState state, Entity entity) => Died(state, entity);
            void IOnAttacksDone.OnAttacksDone(GameState state) => AttacksDone(state);
            void IOnFirstFall.OnFirstFall(GameState state) => FirstFall(state);
            void IOnTurnEnd.OnTurnEnd(GameState state) => TurnEnd(state);
        }

        readonly Probe probe = new Probe();
        readonly BoardRunner runner;

        public MomentTests() { runner = new BoardRunner(GameSystems.Reactions.Append(probe).ToArray()); }

        GameState Open(string[] main, string[] cover = null, bool refill = false, BoardRules rules = null)
            => runner.NewGame(TestBoard.Config(main, cover, refill, rules: rules), 1);

        static bool Is(GameState state, Entity entity, string id) => state.World.Get<Unit>(entity).Piece == TestBoard.IndexOf(id);

        // ---- 挨打前 ----

        [Fact]
        public void One_guard_that_says_no_keeps_a_piece_from_every_kind_of_attack()
        {
            var state = Open(new[] { "xRRR", "*SSS" });   // 开局的匹配就挨着它
            runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(7, TestBoard.HealthAt(state, 0, 0));   // 没有拦着：溅射一次，爆炸一次

            probe.Guard = (s, entity, kind, color) => !Is(s, entity, "box");
            state = Open(new[] { "xRRR", "*SSS" });
            runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(9, TestBoard.HealthAt(state, 0, 0));
        }

        [Fact]
        public void A_guard_is_told_the_kind_and_the_color()
        {
            var asked = new HashSet<(DamageKinds, Colors)>();
            probe.Guard = (s, entity, kind, color) => { if (Is(s, entity, "box")) asked.Add((kind, color)); return kind != DamageKinds.Splash; };
            var state = Open(new[] { "xRRR", "*SSS" });
            runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(new[] { (DamageKinds.Splash, Colors.Red), (DamageKinds.Explosion, Colors.None) }, asked);
            Assert.Equal(8, TestBoard.HealthAt(state, 0, 0));   // 只拦了溅射
        }

        /// <summary>打不动的不参与匹配，寻路也不会选它：问的是同一处。</summary>
        [Fact]
        public void Matching_and_seeking_ask_the_same_guard()
        {
            probe.Guard = (s, entity, kind, color) => s.World.Get<Unit>(entity).Cell != 1;
            Assert.Equal(new[] { "RRR" }, TestBoard.Draw(Open(new[] { "RRR" })));

            // 第 1 格的箱子本来最该打，拦着就打另一个。
            var state = Open(new[] { "dxS", "SSS", "SSx" });
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal((9, 8), (TestBoard.HealthAt(state, 1, 0), TestBoard.HealthAt(state, 2, 2)));
        }

        // ---- 挨打后 ----

        [Fact]
        public void A_piece_hears_of_each_attack_once_or_once_per_cell()
        {
            var cells = new List<int>();
            probe.Hurt = (s, entity, cell) => { if (!s.World.Get<Unit>(entity).IsSingleCell) cells.Add(cell); };
            var state = Open(new[] { "o.S", "..S", "*SS" });
            runner.Step(state, PlayerInput.Click(6));
            Assert.Equal(new[] { 0 }, cells);

            cells.Clear();
            state = Open(new[] { "c.S", "..S", "*SS" });
            runner.Step(state, PlayerInput.Click(6));
            Assert.Equal(new[] { 0, 1, 3, 4 }, cells);
        }

        [Fact]
        public void The_blow_that_kills_counts_too_and_comes_before_the_death()
        {
            var log = new List<string>();
            probe.Hurt = (s, entity, cell) => log.Add("挨打" + cell);
            probe.Died = (s, entity) => log.Add("死亡" + s.World.Get<Unit>(entity).Cell);
            Open(new[] { "RRR" });
            Assert.Equal(new[] { "挨打0", "死亡0", "挨打1", "死亡1", "挨打2", "死亡2" }, log);
        }

        /// <summary>挨打时把别的棋子弄没了，后面轮到它就跳过；把自己弄没了，也不再死一次。</summary>
        [Fact]
        public void A_blow_may_take_pieces_away()
        {
            int died = 0;
            probe.Died = (s, entity) => died++;
            probe.Hurt = (s, entity, cell) => { if (cell == 0) { Lifecycle.Die(s, s.Board.Top(1)); Lifecycle.Die(s, entity); } };
            Assert.Equal(new[] { "..." }, TestBoard.Draw(Open(new[] { "RRR" })));
            Assert.Equal(3, died);
        }

        // ---- 打空时 ----

        [Fact]
        public void An_emptied_piece_may_stay_and_is_not_hurt_again()
        {
            int asked = 0;
            probe.Emptied = (s, entity) => { asked++; return Is(s, entity, "green-block"); };
            var state = Open(new[] { "gS*", "SS*" });
            runner.Step(state, PlayerInput.Click(2));   // 两个炸弹都炸到它
            Assert.Equal(new[] { "GS.", "SS." }, TestBoard.Draw(state));
            Assert.Equal(0, TestBoard.HealthAt(state, 0, 0));
            Assert.Single(state.Events, e => e.Kind == EventKind.Damaged && e.To == 0);
            Assert.Equal(3, asked);   // 它一次，两个炸弹各一次
        }

        [Fact]
        public void An_emptied_piece_may_fill_up_again_and_go_on()
        {
            probe.Emptied = (s, entity) =>
            {
                if (!Is(s, entity, "green-block")) return false;
                s.World.Get<Health>(entity).Current = 1;
                return true;
            };
            var state = Open(new[] { "gS*", "SS*" });
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(1, TestBoard.HealthAt(state, 0, 0));
            Assert.Equal(2, state.Events.Count(e => e.Kind == EventKind.Damaged && e.To == 0));
        }

        // ---- 一轮打完 ----

        /// <summary>爆炸、寻路全打完才到，这时还没有下落。</summary>
        [Fact]
        public void A_round_is_over_after_the_last_flight_and_before_the_fall()
        {
            var seen = new List<(int, string)>();
            var state = Open(new[] { "RSS", "dSS", "SSx" });
            probe.AttacksDone = s => seen.Add((TestBoard.HealthAt(s, 2, 2), string.Join("/", TestBoard.Draw(s))));
            runner.Step(state, PlayerInput.Click(3));
            Assert.Equal(new[] { (8, ".SS/.SS/SSx") }, seen);
        }

        [Fact]
        public void What_a_round_end_starts_is_finished_before_the_fall()
        {
            int times = 0;
            var state = Open(new[] { "RSS", "*SS", "SSS", "SSS", "*SG" });
            probe.AttacksDone = s =>
            {
                Assert.DoesNotContain(s.Events, e => e.Kind == EventKind.Fell);
                if (times++ == 0) TriggerSystem.SetOff(s, s.Board.Top(12));
            };
            runner.Step(state, PlayerInput.Click(3));
            Assert.Equal(2, times);   // 又打了一次，所以又来一次
            Assert.Equal(new[] { ".SS", ".SS", "SSS", "SSS", ".S." }, TestBoard.Draw(state));
        }

        // ---- 第一次下落结束、回合结束 ----

        [Fact]
        public void The_first_fall_and_the_turn_end_come_once_for_each_action()
        {
            var log = new List<string>();
            probe.FirstFall = s => log.Add("落" + s.World.Count);
            probe.TurnEnd = s => log.Add("完" + s.World.Count);
            var state = runner.NewGame(TestBoard.Random(7, 7, colors: Colors.Red | Colors.Yellow | Colors.Green | Colors.Blue), 3);
            Assert.Empty(log);   // 开局不算

            int cascades = 0;
            for (int step = 0; step < 40; step++)
            {
                log.Clear();
                if (!TryAnyMove(state)) break;
                Assert.Equal(new[] { "落49", "完49" }, log);   // 都是补满以后
                if (state.Events.Count(e => e.Kind == EventKind.Attacked) > 2) cascades++;
            }
            Assert.True(cascades > 3);   // 连消了好几轮的，也只有一次

            log.Clear();
            Assert.Equal(Reject.NotClickable, runner.Step(state, PlayerInput.Click(0)).Reject);
            Assert.Empty(log);   // 不成立的操作也没有
        }

        bool TryAnyMove(GameState state)
        {
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                if (state.Board.X(cell) + 1 < state.Board.Width && runner.Step(state, PlayerInput.Swap(cell, cell + 1)).Reject == Reject.None) return true;
                if (state.Board.Y(cell) + 1 < state.Board.Height && runner.Step(state, PlayerInput.Swap(cell, cell + state.Board.Width)).Reject == Reject.None) return true;
            }
            return false;
        }

        /// <summary>第一次下落结束时动过棋盘，就先落稳，再看匹配。</summary>
        [Fact]
        public void What_the_first_fall_moves_falls_and_matches_in_the_same_action()
        {
            var state = Open(new[] { "SSR.", "RRx.", "SSS*" });
            probe.Guard = (s, entity, kind, color) => kind == DamageKinds.Match;   // 炸弹炸不到它们，只是用来走一步
            probe.FirstFall = s => Lifecycle.Leave(s, s.Board.Top(6));
            runner.Step(state, PlayerInput.Click(11));
            Assert.Equal(new[] { "SS..", "....", "SSS." }, TestBoard.Draw(state));
        }

        /// <summary>回合结束时改了棋盘，后面的下落、匹配照样算到停，但不会再有第二次回合结束。</summary>
        [Fact]
        public void What_the_turn_end_changes_is_played_out()
        {
            int ends = 0;
            var state = Open(new[] { "SSRS", "RRSS", "SSSS", "SSS*" });
            probe.Guard = (s, entity, kind, color) => kind == DamageKinds.Match;
            probe.TurnEnd = s =>
            {
                ends++;
                Assert.Equal(new[] { "SSRS", "RRSS", "SSSS", "SSS." }, TestBoard.Draw(s));   // 全停下来了
                Lifecycle.Leave(s, s.Board.Top(6));
            };
            runner.Step(state, PlayerInput.Click(15));
            Assert.Equal(1, ends);
            Assert.Equal(new[] { "SS.S", "...S", "SSSS", "SSS." }, TestBoard.Draw(state));
        }

        [Fact]
        public void An_attack_started_at_the_turn_end_is_fought_before_anything_falls()
        {
            // 上面的红水果搁在左下角的炸弹上。先打后落的话，它还在原处就被炸掉了。
            var state = Open(new[] { "SSSS", "RSSS", "*SS*" });
            bool ended = false;
            probe.Guard = (s, entity, kind, color) => ended;   // 右边的炸弹只是用来走一步，什么也炸不到
            probe.TurnEnd = s => { ended = true; TriggerSystem.SetOff(s, s.Board.Top(8)); };
            runner.Step(state, PlayerInput.Click(11));
            Assert.Equal(new[] { 11, 8, 4 }, state.Events.Where(e => e.Kind == EventKind.Died).Select(e => e.To));
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Fell);
        }

        /// <summary>没有人关心这些时刻时，和没有这些时刻的结果完全一样；有人听着但什么也不做，也一样。</summary>
        [Fact]
        public void Listening_without_doing_anything_changes_nothing()
        {
            var plain = new BoardRunner();
            var config = TestBoard.Random(8, 8, bombs: 6, rules: TestBoard.BallRules, also: new[] { "drone", "rocket", "ball" });
            var a = plain.NewGame(config, 11);
            var b = runner.NewGame(config, 11);
            var rng = new Rng(5);
            for (int step = 0; step < 150; step++)
            {
                int cell = rng.Range(64), to = rng.Range(2) == 0 ? cell + 1 : cell + 8;
                var input = rng.Range(3) == 0 ? PlayerInput.Click(cell) : PlayerInput.Swap(cell, to);
                Assert.Equal(plain.Step(a, input).Checksum, runner.Step(b, input).Checksum);
            }
        }
    }
}
