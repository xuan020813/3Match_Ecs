using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Match3.Server;
using Xunit;

namespace Match3.Tests
{
    /// <summary>关卡目标：怎么计，什么时候算完成，什么时候赢，文件怎么写。</summary>
    public class GoalTests
    {
        /// <summary>接「目标完成时」和「还会放出几颗」，另外几个时刻用来改局面。</summary>
        sealed class Probe : IOnGoalDone, IYields, IOnAttacksDone, IOnFirstFall, IOnTurnEnd, IOnDied
        {
            public readonly List<string> Log = new List<string>();
            public Action<GameState> AttacksDone = state => { }, FirstFall = state => { }, TurnEnd = state => { };
            public Action<GameState, Goal> GoalDone = (state, goal) => { };
            public Action<GameState, Entity> Died = (state, entity) => { };
            public Func<GameState, Entity, int, int> Yield = (state, entity, piece) => 0;

            void IOnGoalDone.OnGoalDone(GameState state, in Goal goal)
            {
                Log.Add("完成 " + state.Config.Pieces[goal.Piece].Id);
                GoalDone(state, goal);
            }

            int IYields.YieldOf(GameState state, Entity entity, int piece, Colors colors) => Yield(state, entity, piece);
            void IOnAttacksDone.OnAttacksDone(GameState state) { Log.Add("打完"); AttacksDone(state); }
            void IOnFirstFall.OnFirstFall(GameState state) { Log.Add("落定"); FirstFall(state); }
            void IOnTurnEnd.OnTurnEnd(GameState state) { Log.Add("回合结束"); TurnEnd(state); }
            void IOnDied.OnDied(GameState state, Entity entity) => Died(state, entity);
        }

        readonly Probe probe = new Probe();
        readonly BoardRunner runner;

        public GoalTests() { runner = new BoardRunner(GameSystems.Reactions.Append(probe).ToArray()); }

        static Goal Cleared(string id, int count, Colors colors = Colors.None) => new Goal(TestBoard.IndexOf(id), CountKind.Cleared, count, colors);
        static Goal Lost(string id, int count) => new Goal(TestBoard.IndexOf(id), CountKind.HealthLost, count);

        GameState Open(string[] main, Goal[] goals, string[] cover = null, string[] ground = null, int moves = 10, BoardRules rules = null, bool refill = false, PieceDef custom = null)
        {
            var config = TestBoard.Config(main, cover, refill, moves, rules, custom, ground);
            config.Level.Goals = goals;
            return runner.NewGame(config, 1);
        }

        static int[] Left(GameState state) => state.Goals.Select(progress => progress.Left).ToArray();
        static (int Goal, int Left, int Cell)[] Changes(GameState state) => state.Events.Where(e => e.Kind == EventKind.GoalChanged).Select(e => (e.To, e.Value, e.From)).ToArray();

        // ---- 收集几个 ----

        /// <summary>只算指定的颜色；每一颗紧跟在它死亡的后面报一次，画面照着飞。</summary>
        [Fact]
        public void Only_the_chosen_color_counts_and_each_one_is_told()
        {
            var state = Open(new[] { "RRGR", "SSRS", "Y*SS" }, new[] { Cleared("fruit", 20, Colors.Red) });
            runner.Step(state, PlayerInput.Swap(2, 6));
            Assert.Equal(new[] { (0, 19, 0), (0, 18, 1), (0, 17, 2), (0, 16, 3) }, Changes(state));
            for (int i = 0; i < state.Events.Count; i++)
                if (state.Events[i].Kind == EventKind.GoalChanged) Assert.Equal((EventKind.Died, state.Events[i].Entity), (state.Events[i - 1].Kind, state.Events[i - 1].Entity));

            runner.Step(state, PlayerInput.Click(9));   // 炸掉的是黄的和绿的
            Assert.Empty(Changes(state));
            Assert.Equal(new[] { 16 }, Left(state));
        }

        /// <summary>可以写几种颜色；几条各算各的，同一颗每条都算。</summary>
        [Fact]
        public void Every_goal_counts_for_itself()
        {
            var state = Open(new[] { "RYB*S" }, new[] { Cleared("fruit", 9), Cleared("fruit", 9, Colors.Yellow | Colors.Blue), Cleared("fruit", 9, Colors.Red), Cleared("bomb", 9), Lost("fruit", 9) });
            runner.Step(state, PlayerInput.Click(3));
            Assert.Equal(new[] { 7, 7, 9, 8, 7 }, Left(state));
        }

        /// <summary>数够了就停在 0，多出来的不再说。</summary>
        [Fact]
        public void More_than_enough_is_still_done()
        {
            var state = Open(new[] { "RRGR", "SSRS" }, new[] { Cleared("fruit", 2) });
            runner.Step(state, PlayerInput.Swap(2, 6));
            Assert.Equal(new[] { 1, 0 }, Changes(state).Select(change => change.Left));
            Assert.Equal(Outcome.Won, state.Outcome);
        }

        /// <summary>打不坏的，挨一下算一下。</summary>
        [Fact]
        public void Blows_can_be_counted()
        {
            var hive = new PieceDef("hive", "打不坏", new Blueprint(GameComponents.All.Value(new Health { Max = 1, Takes = DamageKinds.Splash | DamageKinds.Explosion, KeepsHealth = YesNo.Yes })));
            var state = Open(new[] { "*?*" }, new[] { new Goal(TestBoard.Pieces.Count, CountKind.Struck, 3) }, custom: hive);
            runner.Step(state, PlayerInput.Click(0));   // 两个一起炸
            Assert.Equal(new[] { 1 }, Left(state));
            Assert.Equal(Outcome.Playing, state.Outcome);
        }

        /// <summary>到出口、拿出、被吃掉，谁做这件事谁报，目标照样听得到。</summary>
        [Theory]
        [InlineData(CountKind.Exited, 1)]
        [InlineData(CountKind.Found, 2)]
        [InlineData(CountKind.Eaten, 3)]
        public void What_other_systems_report_counts_too(CountKind kind, int amount)
        {
            var state = Open(new[] { "x.*S" }, new[] { new Goal(TestBoard.IndexOf("box"), kind, 5) });
            bool once = true;
            probe.FirstFall = s =>
            {
                if (once) Counts.Report(s, kind, s.Board.Top(0), amount);
                once = false;
            };
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { 5 - amount }, Left(state));
        }

        /// <summary>被放出来的顶替，不算收集到；清除全部的照样少一个。</summary>
        [Fact]
        public void A_replaced_piece_is_not_collected_but_is_gone()
        {
            var state = Open(new[] { "BBSSSS*" }, new[] { Cleared("fruit", 5), Cleared("fruit", Goal.All) });
            bool once = true;
            probe.AttacksDone = s =>
            {
                if (once) BoardActions.Release(s, Entity.None, 1, TestBoard.IndexOf("stone"), 0);
                once = false;
            };
            runner.Step(state, PlayerInput.Click(6));
            Assert.Equal(new[] { 5, 1 }, Left(state));
            Assert.Equal(new[] { (1, 1, 0) }, Changes(state));
        }

        // ---- 清除全部 ----

        /// <summary>要几个是开局落稳以后照场上算的，血量照每一颗自己的。开局里消掉的不算。</summary>
        [Fact]
        public void Everything_is_counted_once_the_opening_has_settled()
        {
            var config = TestBoard.Config(new[] { "RRR.", "SSSB" }, ground: new[] { "ss.s", "...." });
            config.Level.Goals = new[] { Cleared("fruit", Goal.All), Cleared("snow", Goal.All), Lost("snow", Goal.All), Cleared("fruit", 5), Cleared("box", Goal.All) };
            var snow = TestBoard.IndexOf("snow");
            config.Level.Placements = config.Level.Placements.Select(p => p.Piece == snow && p.Cell == 3 ? new Placement(snow, 3, new Opening(GameComponents.All.FindOpening("开局血量"), 1)) : p).ToArray();
            var state = runner.NewGame(config, 1);
            Assert.True(state.Board.Top(0).IsNone);
            Assert.Equal(new[] { 1, 3, 1 + 1 + 1, 5, 0 }, Left(state));   // 头两片雪在开局时各挨了一下
            Assert.Empty(state.Events);
            Assert.DoesNotContain(probe.Log, line => line.StartsWith("完成"));
        }

        [Fact]
        public void Health_goes_down_point_by_point()
        {
            var state = Open(new[] { "R*Y" }, new[] { Lost("snow", Goal.All) }, ground: new[] { "sss" });
            Assert.Equal(new[] { 6 }, Left(state));
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { (0, 5, 0), (0, 4, 1), (0, 3, 2) }, Changes(state));
        }

        /// <summary>没有打掉、只是变成了别的，也不用再清了：没有报数，等打完重新数出来。</summary>
        [Fact]
        public void A_piece_that_turned_into_another_is_gone_as_well()
        {
            var state = Open(new[] { "@dSR", "SSSR", "SxSY" }, new[] { Cleared("fruit", Goal.All), Cleared("fruit", 5) }, rules: TestBoard.BallRules);
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal(new[] { 1, 5 }, Left(state));
            Assert.Equal(new[] { (0, 1, -1) }, Changes(state));
            Assert.True(state.Events.Single(e => e.Kind == EventKind.GoalChanged).Entity.IsNone);
        }

        /// <summary>开局算不准的，出现了才加上去；清完才算完成。收集几个的不变。</summary>
        [Fact]
        public void More_can_turn_up_on_the_way()
        {
            int box = TestBoard.IndexOf("green-block");
            var state = Open(new[] { "g*SSSSS*S" }, new[] { Cleared("green-block", Goal.All), Cleared("green-block", 9) });
            bool once = true;
            probe.AttacksDone = s =>
            {
                if (once) foreach (int cell in new[] { 6, 8 }) BoardActions.Release(s, Entity.None, 0, box, cell);
                once = false;
            };
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { 0, 2 }, Changes(state).Where(change => change.Goal == 0).Select(change => change.Left));
            Assert.Equal(Outcome.Playing, state.Outcome);
            Assert.DoesNotContain("完成 green-block", probe.Log);   // 打到一半时的 0 不算

            runner.Step(state, PlayerInput.Click(7));
            Assert.Equal(new[] { 0, 6 }, Left(state));
            Assert.Contains("完成 green-block", probe.Log);
        }

        /// <summary>
        /// 以后会放出来的先算进去：放出来时总数不变；地方不够少放了，那几个就不用清了。铁块在这里当成能放两片雪的盒子。
        /// </summary>
        [Theory]
        [InlineData(2)]
        [InlineData(1)]
        [InlineData(0)]
        public void What_is_still_to_come_is_counted_first(int placed)
        {
            int snow = TestBoard.IndexOf("snow"), box = TestBoard.IndexOf("iron");
            probe.Yield = (s, entity, piece) => piece == snow && s.World.Get<Unit>(entity).Piece == box ? 2 : 0;
            int due = 0;
            probe.Died = (s, entity) => { if (s.World.Get<Unit>(entity).Piece == box) due = placed; };
            probe.AttacksDone = s =>
            {
                for (; due > 0; due--) BoardActions.Release(s, Entity.None, 0, snow, 2 + due);
            };
            var state = Open(new[] { "t*SSS" }, new[] { Cleared("snow", Goal.All), Lost("snow", Goal.All), Cleared("snow", 9) }, ground: new[] { "..s.." });
            Assert.Equal(new[] { 1 + 2, 2 + 2 * 2, 9 }, Left(state));
            state.World.Get<Health>(state.Board.Top(0)).Current = 1;
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { 1 + placed, 2 + 2 * placed, 9 }, Left(state));
            Assert.Equal(placed == 2 ? 0 : 2, Changes(state).Length);
        }

        /// <summary>装在别的棋子里的那一颗，活着，只是不在棋盘上，也要清掉。</summary>
        [Fact]
        public void A_living_piece_that_is_not_on_the_board_yet_is_counted()
        {
            var state = Open(new[] { "Y*S" }, new[] { Cleared("fruit", Goal.All) });
            bool once = true;
            probe.AttacksDone = s =>
            {
                if (!once) return;
                once = false;
                var inside = s.World.Create(TestBoard.Fruit.Components);
                s.World.Set(inside, new Unit { Piece = 0, Cell = 2, Width = 1, Height = 1 });
            };
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { 1 }, Left(state));
            Assert.Equal(Outcome.Playing, state.Outcome);
        }

        // ---- 赢和输 ----

        [Fact]
        public void The_game_is_won_when_every_goal_is_done()
        {
            var state = Open(new[] { "Y*SSS*g" }, new[] { Cleared("fruit", 1), Cleared("green-block", Goal.All) });
            Assert.Equal(Outcome.Playing, runner.Step(state, PlayerInput.Click(1)).Outcome);
            var result = runner.Step(state, PlayerInput.Click(5));
            Assert.Equal((Outcome.Won, 8), (result.Outcome, result.MovesLeft));
            Assert.Equal(Reject.GameOver, runner.Step(state, PlayerInput.Click(0)).Reject);
        }

        /// <summary>最后一步完成也算赢；步数用完还没完成才输。没有写目标的照旧，只会步数用完。</summary>
        [Theory]
        [InlineData(1, Outcome.Won)]
        [InlineData(2, Outcome.OutOfMoves)]
        [InlineData(null, Outcome.OutOfMoves)]
        public void The_last_move_can_still_win(int? count, Outcome outcome)
        {
            var state = Open(new[] { "Y*S" }, count == null ? new Goal[0] : new[] { Cleared("fruit", count.Value) }, moves: 1);
            Assert.Equal(outcome, runner.Step(state, PlayerInput.Click(1)).Outcome);
        }

        /// <summary>中途完成不提前停，后面的连消照样算完。</summary>
        [Fact]
        public void A_goal_done_halfway_does_not_stop_the_step()
        {
            var state = Open(new[] { "GSS", "RSS", "YRS", "RGG" }, new[] { Cleared("fruit", 1, Colors.Red) });
            runner.Step(state, PlayerInput.Swap(7, 6));   // 红的消掉以后，绿的掉下来又连上
            Assert.Equal(Outcome.Won, state.Outcome);
            Assert.Equal(new[] { ".SS", ".SS", "..S", ".Y." }, TestBoard.Draw(state));
        }

        /// <summary>开局就满足的，也要玩家走过一步才赢。</summary>
        [Fact]
        public void A_goal_that_starts_done_wins_only_after_a_move()
        {
            var state = Open(new[] { "Y*S" }, new[] { Cleared("snow", Goal.All) });
            Assert.True(state.Goals[0].Done);
            Assert.Equal(Outcome.Playing, state.Outcome);
            Assert.Equal(Reject.NotClickable, runner.Step(state, PlayerInput.Click(0)).Reject);
            Assert.Equal(Outcome.Playing, state.Outcome);
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(Outcome.Won, state.Outcome);
            Assert.Single(probe.Log, "完成 snow");
        }

        [Fact]
        public void A_rejected_move_changes_nothing()
        {
            var state = Open(new[] { "RYG" }, new[] { Cleared("fruit", 5) });
            ulong before = state.Checksum();
            Assert.Equal(Reject.NoEffect, runner.Step(state, PlayerInput.Swap(0, 1)).Reject);
            Assert.Equal((before, 5), (state.Checksum(), Left(state)[0]));
        }

        // ---- 目标完成时 ----

        /// <summary>打完这一轮、下落之前通知；整局一次。</summary>
        [Fact]
        public void The_moment_comes_after_the_round_and_before_the_fall()
        {
            var state = Open(new[] { "Y*SSB*" }, new[] { Cleared("fruit", 1), Cleared("fruit", 9), Cleared("bomb", 1) });
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "打完", "完成 fruit", "完成 bomb", "落定", "回合结束" }, probe.Log);
            probe.Log.Clear();
            runner.Step(state, PlayerInput.Click(5));
            Assert.Equal(new[] { "打完", "落定", "回合结束" }, probe.Log);
        }

        /// <summary>这时能改棋盘：剩下的都离场，上面的在同一步里掉下来；也能发起攻击，接着打完。</summary>
        [Fact]
        public void The_board_can_be_changed_at_that_moment()
        {
            var state = Open(new[] { "YSSSS", "xSSS*", "SSSSB" }, new[] { Cleared("fruit", 1), Cleared("fruit", 9) });
            probe.GoalDone = (s, goal) => Lifecycle.Leave(s, s.Board.Top(5));
            runner.Step(state, PlayerInput.Click(9));
            Assert.Equal(new[] { ".SSSS", "YSSS.", "SSSS." }, TestBoard.Draw(state));

            state = Open(new[] { "*SSSSB*" }, new[] { Cleared("fruit", 1), Cleared("fruit", 9) });
            probe.Log.Clear();
            probe.GoalDone = (s, goal) => TriggerSystem.SetOff(s, s.Board.Top(0));
            runner.Step(state, PlayerInput.Click(6));
            Assert.True(state.Board.Top(0).IsNone);
            Assert.Equal(new[] { "打完", "完成 fruit", "打完", "落定", "回合结束" }, probe.Log);
        }

        /// <summary>落下来以后才满足的，等停下来通知，在「回合结束」前面；回合结束里满足的也通知得到。</summary>
        [Fact]
        public void A_goal_done_late_is_told_when_the_board_stops()
        {
            var goals = new[] { new Goal(TestBoard.IndexOf("box"), CountKind.Exited, 1), Cleared("fruit", 9) };
            var state = Open(new[] { "x*S" }, goals);
            probe.TurnEnd = s => Counts.Report(s, CountKind.Exited, s.Board.Top(0));
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "打完", "落定", "回合结束", "打完", "完成 box" }, probe.Log);

            state = Open(new[] { "S*" }, new[] { Cleared("stone", Goal.All), Cleared("fruit", 9) });
            probe.Log.Clear();
            probe.TurnEnd = s => { };
            probe.FirstFall = s => Lifecycle.Leave(s, s.Board.Top(0));   // 离场，没有报数
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "打完", "落定", "完成 stone", "回合结束" }, probe.Log);
        }

        /// <summary>清除全部的又多出来，就又没有完成；再清完，再通知一次。</summary>
        [Fact]
        public void Clearing_everything_again_is_told_again()
        {
            var state = Open(new[] { "Y*SSS*" }, new[] { Cleared("fruit", Goal.All), Cleared("box", 1) });
            runner.Step(state, PlayerInput.Click(1));
            Assert.Single(probe.Log, "完成 fruit");
            bool once = true;
            probe.TurnEnd = s =>
            {
                if (once) BoardActions.Release(s, Entity.None, 0, 0, 0);
                once = false;
            };
            state = Open(new[] { "Y*SSS*" }, new[] { Cleared("fruit", Goal.All), Cleared("box", 1) });
            runner.Step(state, PlayerInput.Click(1));
            Assert.False(state.Goals[0].Done);
            probe.Log.Clear();
            probe.AttacksDone = s => { if (!s.Board.Top(0).IsNone) Lifecycle.Die(s, s.Board.Top(0)); };
            runner.Step(state, PlayerInput.Click(5));
            Assert.Single(probe.Log, "完成 fruit");
        }

        // ---- 寻路：关卡目标 ----

        /// <summary>六十个种子里飞去过的所有终点，从小到大。飞的是第 0 格那个，只比「关卡目标」。</summary>
        int[] Ends(string main, Goal[] goals, string ground = null, AreaShape shape = AreaShape.Cell, int size = 1, int finished = -1, params SeekRule[] order)
        {
            var seeker = TestBoard.Seeker(new Area(shape, size), order.Length == 0 ? new[] { SeekRule.Goal } : order);
            var ends = new HashSet<int>();
            for (ulong seed = 0; seed < 60; seed++)
            {
                var config = TestBoard.Config(new[] { main }, ground: ground == null ? null : new[] { ground }, custom: seeker);
                config.Level.Goals = goals;
                var state = runner.NewGame(config, seed);
                if (finished >= 0) state.GoalList[finished].Left = 0;
                runner.Step(state, PlayerInput.Click(0));
                ends.UnionWith(state.Events.Where(e => e.Kind == EventKind.Flew).Select(e => e.To));
            }
            return ends.OrderBy(cell => cell).ToArray();
        }

        [Fact]
        public void A_flight_prefers_what_a_goal_still_wants()
        {
            Assert.Equal(new[] { 3 }, Ends("?.xRYt", new[] { Cleared("fruit", 9, Colors.Red) }));
            Assert.Equal(new[] { 2, 3, 4 }, Ends("?.xRYt", new[] { Cleared("fruit", 9), Lost("box", Goal.All) }));
            Assert.Equal(new[] { 2 }, Ends("?.xRYt", new[] { Cleared("fruit", 9), Lost("box", Goal.All) }, finished: 0));   // 完成了的不再看
            Assert.Equal(new[] { 2, 3, 4, 5 }, Ends("?.xRYt", new Goal[0]));
            Assert.Equal(new[] { 2, 5 }, Ends("?.xRYt", new[] { Cleared("fruit", 9) }, order: new[] { SeekRule.Obstacle, SeekRule.Goal }));   // 照排的先后比
        }

        /// <summary>要走到出口的、要被吃掉的，打它没有用；打了能放出目标来的，算。</summary>
        [Fact]
        public void Only_what_a_hit_brings_closer_counts()
        {
            int box = TestBoard.IndexOf("box"), iron = TestBoard.IndexOf("iron");
            Assert.Equal(new[] { 2, 3 }, Ends("?.xR", new[] { new Goal(box, CountKind.Exited, 1) }));
            Assert.Equal(new[] { 2, 3 }, Ends("?.xR", new[] { new Goal(box, CountKind.Eaten, 1) }));
            probe.Yield = (s, entity, piece) => piece == box && s.World.Get<Unit>(entity).Piece == iron ? 1 : 0;
            Assert.Equal(new[] { 3 }, Ends("?.Rt", new[] { Cleared("box", 1) }));
        }

        /// <summary>站在要清的地面上的，比普通的优先。上面的挡住了打不到地面，就不算。</summary>
        [Fact]
        public void Pieces_on_a_wanted_ground_come_first()
        {
            var goals = new[] { Lost("snow", Goal.All) };
            Assert.Equal(new[] { 4 }, Ends("?.RxYG", goals, "...ss."));
            Assert.Equal(new[] { 2, 3, 4, 5 }, Ends("?.RxYG", new[] { Lost("ice", 3) }, "...ss."));   // 雪不是目标
            // 打一片的，空格下面、特殊棋子下面的也打得到；落点还是要有打得动的。
            Assert.Equal(new[] { 7 }, Ends("?.RSSS*R.", goals, "..ss..s.s", AreaShape.Square, 3));
        }

        // ---- 校验码和录像 ----

        /// <summary>进度是局面的一部分；没有写目标的，校验码和以前一样，由固定的录像来查。</summary>
        [Fact]
        public void Progress_is_part_of_the_checksum()
        {
            ulong Sum(params Goal[] goals) => Open(new[] { "Y*S" }, goals).Checksum();
            Assert.Equal(3, new[] { Sum(), Sum(Cleared("fruit", 1)), Sum(Cleared("fruit", 2)) }.Distinct().Count());
        }

        /// <summary>后端照同一份内容重算，得出一样的输赢；赢了以后还接着走的不认。</summary>
        [Fact]
        public void The_server_finds_the_same_winner()
        {
            var files = ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content"));
            files["levels/demo"] = files["levels/demo"].Replace("  \"棋盘\"", "  \"目标\": [\n    { \"棋子\": \"fruit\", \"颜色\": [\"红\"], \"计\": \"消除\", \"数量\": 20 },\n    { \"棋子\": \"fruit\", \"计\": \"扣血\", \"数量\": 60 }\n  ],\n  \"棋盘\"");
            var content = new ContentPack(files);
            var config = content.Level("demo");
            Assert.Equal(files["levels/demo"], LevelFile.Write(config.Level, content.PieceDefs));

            var outcomes = new HashSet<Outcome>();
            for (ulong seed = 0; seed < 20; seed++)
            {
                var own = new BoardRunner();
                var state = own.NewGame(config, seed);
                var replay = Replay.Start(config, seed);
                var picker = new Rng(seed);
                while (state.Outcome == Outcome.Playing && RandomPlayer.TryStep(own, state, ref picker, out var input, out var result)) replay.Add(input, result.Checksum);
                outcomes.Add(state.Outcome);
                Assert.Equal(state.Outcome == Outcome.Won, state.Goals.All(goal => goal.Done));

                var verification = new ReplayVerifier(content).Verify(Replay.Parse(replay.ToJson()));
                Assert.Equal((Verdict.Valid, null, state.Outcome, state.Checksum()), (verification.Verdict, verification.DifferentFrom, verification.Outcome, verification.Checksum));
                if (state.Outcome != Outcome.Won) continue;
                replay.Add(PlayerInput.Swap(0, 1), 0);
                Assert.Equal(Verdict.IllegalStep, new ReplayVerifier(content).Verify(replay).Verdict);
            }
            Assert.Contains(Outcome.Won, outcomes);
        }

        // ---- 关卡文件 ----

        static readonly PieceDef[] Pieces =
        {
            Piece("fruit", "水果", Set(new Health { Max = 1, Takes = DamageKinds.Match }), Set(new PieceColor { Options = Colors.Red | Colors.Blue, Matchable = YesNo.Yes })),
            Piece("rocket", "火箭", Set(new Health { Max = 1, Takes = DamageKinds.Explosion })),
            Piece("hive", "蜂巢", Set(new Health { Max = 1, Takes = DamageKinds.Explosion, KeepsHealth = YesNo.Yes })),
            Piece("stone", "石头"),
        };

        static PieceDef Piece(string id, string name, params ComponentValue[] components) => new PieceDef(id, name, new Blueprint(components));
        static ComponentValue Set<T>(T value) where T : unmanaged => GameComponents.All.Value(value);

        const string File = "{\n  \"名字\": \"有目标\",\n  \"步数\": 12,\n  \"颜色\": [\"红\"],\n  \"补充\": { \"fruit\": 1 },\n"
            + "  \"目标\": [\n    { \"棋子\": \"hive\", \"计\": \"挨打\", \"数量\": 50 },\n    { \"棋子\": \"fruit\", \"颜色\": [\"红\", \"蓝\"], \"计\": \"消除\", \"数量\": 20 },\n"
            + "    { \"棋子\": \"rocket\", \"计\": \"扣血\", \"数量\": \"全部\" }\n  ],\n  \"棋盘\": [\n    \"..\"\n  ]\n}\n";

        static List<string> ErrorsOf(string text, out LevelDef level)
        {
            var errors = new List<string>();
            level = LevelFile.Read(text, "test", Pieces, errors);
            return errors;
        }

        [Fact]
        public void Goals_are_written_the_way_they_were_read()
        {
            Assert.Empty(ErrorsOf(File, out var level));
            Assert.Equal(new[] { (2, CountKind.Struck, 50, Colors.None), (0, CountKind.Cleared, 20, Colors.Red | Colors.Blue), (1, CountKind.HealthLost, Goal.All, Colors.None) },
                level.Goals.Select(goal => (goal.Piece, goal.Kind, goal.Count, goal.Colors)));
            Assert.Equal(File, LevelFile.Write(level, Pieces));
        }

        /// <summary>整局换成另一种的，目标也跟着换；换成的没有颜色，就什么颜色都算。</summary>
        [Fact]
        public void Goals_follow_the_pieces_that_are_replaced()
        {
            ErrorsOf(File, out var level);
            var config = new GameConfig(Pieces, new BoardRules(new MatchRule[0], replaces: new[] { new ReplaceRule("k", 0, 1), new ReplaceRule("k", 1, 3) }), level);
            Assert.Equal(new[] { (2, Colors.None), (1, Colors.None), (3, Colors.None) }, runner.NewGame(config, 1, new[] { "k" }).Goals.Select(progress => (progress.Goal.Piece, progress.Goal.Colors)));
        }

        [Theory]
        [InlineData("\"hive\"", "\"hives\"", "test 的「目标」第 1 个：没有「hives」这个棋子")]
        [InlineData("[\"红\", \"蓝\"]", "[\"红\", \"绿\"]", "test 的「目标」第 2 个：「颜色」里有水果没有的颜色")]
        [InlineData("\"rocket\", ", "\"rocket\", \"颜色\": [\"红\"], ", "「颜色」里有火箭没有的颜色")]
        [InlineData("[\"红\", \"蓝\"]", "\"红\"", "「颜色」要写成一串")]
        [InlineData("[\"红\", \"蓝\"]", "[]", "「颜色」至少要选一个")]
        [InlineData("\"计\": \"消除\", ", "", "test 的「目标」第 2 个：缺少「计」")]
        [InlineData("\"消除\"", "\"消灭\"", "「计」能选的有：消除、扣血、挨打、到出口、拿出、被吃掉")]
        [InlineData("\"数量\": 20", "\"数量\": 0", "「数量」要写不小于 1 的整数，或者写 \"全部\"")]
        [InlineData("\"数量\": 20", "\"数量\": \"所有\"", "「数量」要写不小于 1 的整数，或者写 \"全部\"")]
        [InlineData(", \"数量\": 20", "", "test 的「目标」第 2 个：缺少「数量」")]
        [InlineData("\"数量\": 20", "\"数量\": \"全部\"", "「补充」里还会掉下来水果，永远清不完")]
        [InlineData("\"数量\": 50", "\"数量\": \"全部\"", "这样计的数不出一共有几个")]
        [InlineData("\"计\": \"挨打\"", "\"计\": \"扣血\"", "蜂巢勾了「不扣血」，「计」要改成「挨打」")]
        [InlineData("\"hive\", \"计\"", "\"stone\", \"计\"", "石头没有「血量」")]
        [InlineData("\"计\": \"扣血\", \"数量\": \"全部\"", "\"计\": \"被吃掉\", \"数量\": 3", "火箭不会被「链条」吃掉")]
        [InlineData("\"hive\", \"计\": \"挨打\", \"数量\": 50", "\"rocket\", \"计\": \"扣血\", \"数量\": 1", "test 的「目标」第 3 个：和前面的重复了")]
        [InlineData("\"数量\": 20", "\"数量\": 20, \"分数\": 1", "不认识「分数」，能写的有：棋子、颜色、计、数量")]
        public void Mistakes_are_explained(string from, string to, string message)
        {
            Assert.Contains(from, File);
            Assert.Contains(ErrorsOf(File.Replace(from, to), out _), error => error.Contains(message));
        }

        /// <summary>补充下来的不会是这种颜色，就清得完。</summary>
        [Fact]
        public void Clearing_a_color_that_never_drops_in_is_allowed()
            => Assert.Empty(ErrorsOf(File.Replace("[\"红\", \"蓝\"]", "[\"蓝\"]").Replace("\"数量\": 20", "\"数量\": \"全部\""), out _));
    }
}
