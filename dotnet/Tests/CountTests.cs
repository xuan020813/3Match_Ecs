using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>报数：什么时候报、报几个。</summary>
    public class CountTests
    {
        /// <summary>把报的数全记下来，写成「Cleared fruit@3 x1」这样。</summary>
        sealed class Listener : IOnCounted, IOnHurt, IOnDied, IOnAttacksDone, IOnTurnEnd
        {
            public readonly List<(Counted Count, int Step)> Counts = new List<(Counted, int)>();
            public readonly List<string> Log = new List<string>();
            public Action<GameState, Counted> Counted = (state, count) => { };
            public Action<GameState> AttacksDone = state => { }, TurnEnd = state => { };

            void IOnCounted.OnCounted(GameState state, in Counted count)
            {
                Counts.Add((count, state.StepCount));
                Log.Add(count.Kind + " " + state.Config.Pieces[count.Piece].Id + "@" + count.Cell + " x" + count.Amount);
                Counted(state, count);
            }

            void IOnHurt.OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell) => Log.Add("hurt@" + cell);
            void IOnDied.OnDied(GameState state, Entity entity) => Log.Add("died@" + state.World.Get<Unit>(entity).Cell);
            void IOnAttacksDone.OnAttacksDone(GameState state) => AttacksDone(state);
            void IOnTurnEnd.OnTurnEnd(GameState state) => TurnEnd(state);
        }

        readonly Listener listener = new Listener();
        readonly BoardRunner runner;

        public CountTests() { runner = new BoardRunner(GameSystems.Reactions.Append(listener).ToArray()); }

        GameState Open(string[] main, BoardRules rules = null, PieceDef custom = null, string[] cover = null)
            => runner.NewGame(TestBoard.Config(main, cover, rules: rules, custom: custom), 1);

        IEnumerable<Counted> Of(CountKind kind) => listener.Counts.Select(c => c.Count).Where(count => count.Kind == kind);

        /// <summary>先报数，再通知挨打后、死亡。旁边的箱子受了溅射，只扣血，没有消除。</summary>
        [Fact]
        public void A_match_counts_each_blow_each_point_and_each_death_in_order()
        {
            var state = Open(new[] { "RRGR", "SSRx" });
            runner.Step(state, PlayerInput.Swap(2, 6));
            Assert.Equal(new[]
            {
                "Struck fruit@0 x1", "HealthLost fruit@0 x1", "hurt@0", "Cleared fruit@0 x1", "died@0",
                "Struck fruit@1 x1", "HealthLost fruit@1 x1", "hurt@1", "Cleared fruit@1 x1", "died@1",
                "Struck fruit@2 x1", "HealthLost fruit@2 x1", "hurt@2", "Cleared fruit@2 x1", "died@2",
                "Struck fruit@3 x1", "HealthLost fruit@3 x1", "hurt@3", "Cleared fruit@3 x1", "died@3",
                "Struck box@7 x1", "HealthLost box@7 x1", "hurt@7",
            }, listener.Log);
            Assert.All(Of(CountKind.Cleared), count => Assert.Equal((Colors.Red, false), (count.Color, count.Replaced)));
            Assert.Equal(Colors.None, listener.Counts.Last().Count.Color);
        }

        [Fact]
        public void Only_the_points_really_lost_are_counted()
        {
            var set = GameComponents.All;
            var blaster = new PieceDef("blaster", "重炸", new Blueprint(
                set.Value(new Health { Max = 1, Takes = DamageKinds.Explosion }), set.Value(new Trigger { OnClick = YesNo.Yes }),
                set.Value(new Explosion { Area = new Area(AreaShape.Square, 3), Damage = 5, Count = 2 })));
            var state = Open(new[] { "Rx?" }, custom: blaster);
            state.World.Get<Health>(state.Board.Top(1)).Current = 7;
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { (2, 1), (1, 5), (1, 2) }, Of(CountKind.HealthLost).Select(count => (count.Cell, count.Amount)));
            Assert.Equal(new[] { 2, 1, 1 }, Of(CountKind.Struck).Select(count => count.Cell));
        }

        [Fact]
        public void A_big_piece_is_struck_once_or_once_per_cell()
        {
            runner.Step(Open(new[] { "o.S", "..S", "*SS" }), PlayerInput.Click(6));
            Assert.Equal(new[] { 6, 0 }, Of(CountKind.Struck).Select(count => count.Cell));

            listener.Counts.Clear();
            runner.Step(Open(new[] { "c.S", "..S", "*SS" }), PlayerInput.Click(6));
            Assert.Equal(new[] { 6, 0, 1, 3, 4 }, Of(CountKind.Struck).Select(count => count.Cell));
        }

        /// <summary>盖着的只有上面那个挨打，打掉了也只算上面那个。</summary>
        [Fact]
        public void A_covered_piece_is_not_counted()
        {
            runner.Step(Open(new[] { "SR*" }, cover: new[] { ".i." }), PlayerInput.Click(2));
            Assert.Equal(new[] { "bomb", "ice" }, Of(CountKind.Struck).Select(count => TestBoard.Pieces[count.Piece].Id));
            Assert.Single(Of(CountKind.Cleared));
        }

        /// <summary>两个原料、被转换的水果都是离场，不算消除；换出来的炸弹炸掉了才算。</summary>
        [Fact]
        public void Pieces_used_up_or_turned_are_not_cleared()
        {
            var state = Open(new[] { "@*SSSSSS", "SSSSSSSR" }, rules: TestBoard.BallRules);
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Contains(state.Events, e => e.Kind == EventKind.Left && e.To == 15);
            Assert.Equal(new[] { "ball-bomb", "bomb", "bomb" }, Of(CountKind.Cleared).Select(count => TestBoard.Pieces[count.Piece].Id));
        }

        [Fact]
        public void A_replaced_piece_is_cleared_but_marked()
        {
            var state = Open(new[] { "BSSSS*" });
            bool once = true;
            listener.AttacksDone = s =>
            {
                if (once) BoardActions.Release(s, Entity.None, 1, TestBoard.IndexOf("stone"), 0);
                once = false;
            };
            runner.Step(state, PlayerInput.Click(5));
            var replaced = Assert.Single(Of(CountKind.Cleared), count => count.Replaced);
            Assert.Equal((0, 0, Colors.Blue, 1), (replaced.Piece, replaced.Cell, replaced.Color, replaced.Amount));
            Assert.DoesNotContain(Of(CountKind.Struck), count => count.Cell == 0);
        }

        /// <summary>开局不报；同一次操作里的，连锁、回合结束时的都记着同一步，下一次操作就不同。</summary>
        [Fact]
        public void Counts_belong_to_one_action_and_the_opening_has_none()
        {
            var state = Open(new[] { "RRRS", "S*S*", "SSSS", "SSSB" });
            Assert.True(state.Board.Top(0).IsNone);   // 开局消掉了
            Assert.Empty(listener.Counts);

            listener.TurnEnd = s => { if (!s.Board.Top(15).IsNone) Lifecycle.Die(s, s.Board.Top(15)); };
            runner.Step(state, PlayerInput.Click(5));
            Assert.Equal(new[] { 5, 7, 15 }, Of(CountKind.Cleared).Select(count => count.Cell));
            Assert.Single(listener.Counts.Select(c => c.Step).Distinct());

            listener.TurnEnd = s => { };
            listener.Counts.Clear();
            state = Open(new[] { "*SSS*" });
            runner.Step(state, PlayerInput.Click(0));
            runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(new[] { 0, 1 }, listener.Counts.Where(c => c.Count.Kind == CountKind.Cleared).Select(c => c.Step));
        }

        /// <summary>报数时发起的攻击排在后面，打完这一轮才下落。</summary>
        [Fact]
        public void An_attack_started_while_counting_waits_its_turn()
        {
            var state = Open(new[] { "RSSSS", "*SSS*" });
            listener.Counted = (s, count) => { if (count.Kind == CountKind.Cleared && count.Cell == 0) TriggerSystem.SetOff(s, s.Board.Top(9)); };
            runner.Step(state, PlayerInput.Click(5));
            Assert.Equal(new[] { 5, 0, 9 }, Of(CountKind.Cleared).Select(count => count.Cell));
        }

        /// <summary>另外三种由做这件事的系统来报。</summary>
        [Fact]
        public void Other_systems_report_through_the_same_place()
        {
            var state = Open(new[] { "Bo.", "S.." });
            Counts.Report(state, CountKind.Exited, state.Board.Top(0));
            Counts.Report(state, CountKind.Found, state.Board.Top(1), amount: 2);
            Counts.Report(state, CountKind.Eaten, state.Board.Top(1), cell: 5);
            Assert.Equal(new[] { "Exited fruit@0 x1", "Found block@1 x2", "Eaten block@5 x1" }, listener.Log);
            Assert.Equal(Colors.Blue, listener.Counts[0].Count.Color);
            Assert.Empty(state.Events);
        }

        /// <summary>「一轮打完」和「回合结束」里又报了数，没有新的攻击也会再来一次「一轮打完」，听的人不会漏掉。</summary>
        [Fact]
        public void A_count_reported_late_still_gets_one_more_round_end()
        {
            var state = Open(new[] { "RRGR", "SSRx" });
            var log = new List<string>();
            listener.AttacksDone = s =>
            {
                log.Add("打完");
                if (log.Count == 1) Counts.Report(s, CountKind.Found, s.Board.Top(7));
            };
            listener.TurnEnd = s =>
            {
                log.Add("回合结束");
                Counts.Report(s, CountKind.Found, s.Board.Top(7), 2);
            };
            runner.Step(state, PlayerInput.Swap(2, 6));
            Assert.Equal(new[] { "打完", "打完", "回合结束", "打完" }, log);
            Assert.Equal(new[] { 1, 2 }, Of(CountKind.Found).Select(count => count.Amount));
        }
    }
}
