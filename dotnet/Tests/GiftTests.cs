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
    /// <summary>开局送的：连胜奖励要全部放得下才一起放，备战道具放得下几颗先放几颗。放不下的，每走完一步再试。</summary>
    public class GiftTests
    {
        static readonly ContentPack Content = new ContentPack(ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content")));
        readonly BoardRunner runner = new BoardRunner();

        static GameConfig Board(string[] main, string[] cover = null, int moves = 10, int goal = 99, BoardRules rules = null)
            => MovingBoard.Config(main, cover, moves: moves, rules: rules ?? TestBoard.BallRules, goals: new[] { new Goal(0, CountKind.Cleared, goal) });
        static string[] Ids(params string[] ids) => ids;
        static GameEvent[] Of(GameState state, EventKind kind) => state.Events.Where(e => e.Kind == kind).ToArray();
        static string[] Given(GameState state) => Of(state, EventKind.Rewarded).Select(e => state.Config.Pieces[e.Piece].Id).ToArray();
        static int CountOf(GameState state, string id) => Enumerable.Range(0, state.Board.CellCount).Select(cell => state.Board.At(Layer.Main, cell)).Count(one => !one.IsNone && state.Config.Pieces[state.World.Get<Unit>(one).Piece].Id == id);

        // ---- 开局 ----

        /// <summary>开局就已经在盘面上，换掉的是普通棋子，不算收集到，也不花步数。事件里只有放它们的那几条。</summary>
        [Fact]
        public void They_are_on_the_board_from_the_start()
        {
            var plain = Board(new[] { "ZRYGxBRY" }, new[] { ".....i.." });
            var state = runner.NewGame(plain.WithGifts(Ids("bomb", "drone"), Ids("ball")), 1);
            Assert.Equal((1, 1, 1, 0), (CountOf(state, "bomb"), CountOf(state, "drone"), CountOf(state, "ball"), state.GiftsWaiting));
            Assert.Equal((10, 0, 99, Outcome.Playing), (state.MovesLeft, state.StepCount, state.Goals[0].Left, state.Outcome));
            Assert.Equal((EventKind.StreakGiven, 2), (state.Events[0].Kind, state.Events[0].Value));
            Assert.Equal(new[] { "bomb", "drone", "ball" }, Given(state));   // 连胜奖励先放
            Assert.All(Of(state, EventKind.Rewarded), e => Assert.Contains(e.To, new[] { 1, 2, 3, 6, 7 }));   // 冰盖着的不换
            Assert.All(Of(state, EventKind.Rewarded), e => Assert.Equal(-1, e.Value));
            Assert.Equal(1 + 3 * 3, state.Events.Count);
            Assert.All(Of(state, EventKind.Spawned), e => Assert.Equal(e.Entity, state.Board.Top(e.To)));

            // 原来的配置没有动：同一份再开一局，什么也不送。
            Assert.Empty(plain.Level.StreakGifts.Concat(plain.Level.PreBoosts));
            state = runner.NewGame(plain, 1);
            Assert.Empty(state.Events);
            Assert.Equal(new[] { "ZRYGxBRY" }, MovingBoard.Draw(state));
        }

        /// <summary>放在哪里、火箭是横是竖，都由种子定；种子不同就会不同。</summary>
        [Fact]
        public void The_seed_decides_where_and_which_way()
        {
            var config = Board(new[] { "ZRYGRYGR" }).WithGifts(preBoosts: Ids("rocket"));
            var seen = new HashSet<(int, Axes)>();
            for (ulong seed = 1; seed <= 60; seed++)
            {
                var made = Assert.Single(Of(runner.NewGame(config, seed), EventKind.Spawned));
                Assert.Equal((made.To, made.Traits), (Of(runner.NewGame(config, seed), EventKind.Spawned)[0].To, Of(runner.NewGame(config, seed), EventKind.Spawned)[0].Traits));
                seen.Add((made.To, made.Traits.Axis));
            }
            Assert.Equal(14, seen.Count);   // 七格，横竖都有
        }

        /// <summary>带着 key 开局的，送的也照「替换」换。</summary>
        [Fact]
        public void The_keys_replace_them_too()
        {
            var state = runner.NewGame(Board(new[] { "ZRYG" }, rules: TestBoard.SuperRules).WithGifts(Ids("ball"), Ids("ball")), 1, new[] { "super" });
            Assert.Equal((0, 2), (CountOf(state, "ball"), CountOf(state, "super-ball")));
        }

        /// <summary>有了送的就能走的，不用洗牌。洗也洗不出来的，照样输，等着的不要了。</summary>
        [Fact]
        public void They_come_before_the_shuffle()
        {
            var rules = new BoardRules(TestBoard.BallRules.Matches, TestBoard.BallRules.Combines, shuffles: true);
            Assert.Equal(Outcome.Stuck, runner.NewGame(Board(new[] { "RYG" }, rules: rules), 1).Outcome);
            Assert.Equal(Outcome.Playing, runner.NewGame(Board(new[] { "RYG" }, rules: rules).WithGifts(preBoosts: Ids("bomb")), 1).Outcome);

            var stuck = runner.NewGame(Board(new[] { "RYG" }, rules: rules).WithGifts(Ids("bomb", "bomb", "bomb", "bomb")), 1);
            Assert.Equal((Outcome.Stuck, 0), (stuck.Outcome, stuck.GiftsWaiting));
        }

        /// <summary>彩球要和旁边的换才能用。送到了孤零零的一格，还是走不了，照样洗牌。洗过以后，事件里也只有送的，它还在原来那一格。</summary>
        [Fact]
        public void A_shuffle_at_the_start_leaves_only_the_gifts_in_the_events()
        {
            var rules = new BoardRules(TestBoard.BallRules.Matches, TestBoard.BallRules.Combines, shuffles: true);
            var board = Board(new[] { "RYBxG", "YBRxx", "BRYxG" }, rules: rules);
            var C = GameComponents.All;
            var shy = new PieceDef("shy", "点不动的彩球", new Blueprint(C.Value(new Health { Max = 1, Takes = DamageKinds.Explosion }), C.Value<Swappable>(), C.Value<Fallable>(),
                C.Value(new Trigger { OnSwap = YesNo.Yes }), C.Value(new ColorBall { Count = 1 })));
            var config = new GameConfig(board.Pieces.Append(shy).ToArray(), rules, board.Level);
            Colors[] ColorsOf(GameState state) => Enumerable.Range(0, state.Board.CellCount).Select(cell => MatchSystem.ColorAt(state, cell)).ToArray();
            var before = ColorsOf(runner.NewGame(Board(new[] { "RYBxG", "YBRxx", "BRYxG" }), 1));
            bool shuffled = false;
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var state = runner.NewGame(config.WithGifts(preBoosts: Ids("shy")), seed);
                Assert.True(runner.AnyMove(state));
                Assert.Equal(new[] { EventKind.Rewarded, EventKind.Left, EventKind.Spawned }, state.Events.Select(e => e.Kind));
                var (ball, to) = (state.Events[2].Entity, state.Events[2].To);
                Assert.Equal("shy", state.Config.Pieces[state.World.Get<Unit>(ball).Piece].Id);
                Assert.Equal(to, state.World.Get<Unit>(ball).Cell);
                shuffled |= ColorsOf(state).Where((color, cell) => cell != to && color != before[cell]).Any();
            }
            Assert.True(shuffled);
        }

        // ---- 地方不够 ----

        /// <summary>树叶盖着三颗水果，只露着一颗；炸弹炸开以后才有地方。</summary>
        static readonly string[] Main = { "Z*RYGxB" }, Leaves = { "..lll.." };

        /// <summary>连胜奖励差一格也不放，全部等着；备战道具不等它，先放得下的。</summary>
        [Fact]
        public void The_streak_waits_until_all_of_it_fits()
        {
            var state = runner.NewGame(Board(Main, Leaves).WithGifts(Ids("ball", "drone")), 1);
            Assert.Empty(state.Events);
            Assert.Equal(2, state.GiftsWaiting);

            // 按一下按钮，还是只有一格：接着等。
            runner.Step(state, MovingBoard.Press(state));
            Assert.Equal((2, 0), (state.GiftsWaiting, Of(state, EventKind.Rewarded).Length));

            // 炸开了，这一步全部算完以后，一次放下。
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "ball", "drone" }, Given(state));
            Assert.Equal((2, 0), (Assert.Single(Of(state, EventKind.StreakGiven)).Value, state.GiftsWaiting));
            var events = state.Events.ToList();
            Assert.True(events.FindIndex(e => e.Kind == EventKind.StreakGiven) > events.FindLastIndex(e => e.Kind == EventKind.Died));

            // 放过了就没有了。
            runner.Step(state, MovingBoard.Press(state));
            Assert.Empty(Of(state, EventKind.Rewarded));
        }

        [Fact]
        public void Boosts_take_the_room_there_is_and_the_rest_waits()
        {
            var state = runner.NewGame(Board(Main, Leaves).WithGifts(preBoosts: Ids("ball", "rocket", "bomb")), 1);
            Assert.Equal(new[] { "ball" }, Given(state));
            Assert.Equal(2, state.GiftsWaiting);
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal((0, "rocket", "bomb"), (state.GiftsWaiting, Given(state)[0], Given(state)[1]));
            Assert.Empty(Of(state, EventKind.StreakGiven));
        }

        /// <summary>两样都有：连胜奖励放不下，备战道具照放；有地方了，先看连胜奖励。</summary>
        [Fact]
        public void The_streak_goes_first_but_does_not_hold_up_the_boosts()
        {
            var config = Board(new[] { "Z*RYGxB" }, new[] { "..lll.." }).WithGifts(Ids("drone", "drone"), Ids("ball", "rocket"));
            var state = runner.NewGame(config, 1);
            Assert.Equal((3, "ball"), (state.GiftsWaiting, Assert.Single(Given(state))));
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "drone", "drone" }, Given(state));   // 炸开了两格，火箭接着等
            Assert.Equal(1, state.GiftsWaiting);
        }

        /// <summary>步数用完了还留着，买步以后先放它，再放买步送的；赢了就不要了。</summary>
        [Fact]
        public void Waiting_gifts_outlive_the_moves_but_not_the_game()
        {
            var rules = new BoardRules(TestBoard.BallRules.Matches, TestBoard.BallRules.Combines, show: new[] { new ShowRule(TestBoard.IndexOf("bomb"), 1) });
            var state = runner.NewGame(Board(Main, Leaves, moves: 1, rules: rules).WithGifts(Ids("ball", "drone")), 1);
            Assert.Equal(Outcome.OutOfMoves, runner.Step(state, PlayerInput.Click(1)).Outcome);
            Assert.Equal((2, 0), (state.GiftsWaiting, Given(state).Length));   // 最后一步不放
            runner.Step(state, PlayerInput.Buy(5, "bomb"));
            Assert.Equal(new[] { "ball", "drone", "bomb" }, Given(state));

            state = runner.NewGame(Board(new[] { "RRBRt" }, goal: 3).WithGifts(Ids(Enumerable.Repeat("drone", 9).ToArray())), 1);
            Assert.Equal((Outcome.Playing, 9), (state.Outcome, state.GiftsWaiting));
            Assert.Equal(Outcome.Won, runner.Step(state, PlayerInput.Swap(2, 3)).Outcome);
            Assert.Equal(0, state.GiftsWaiting);
        }

        /// <summary>等着的算进校验码，等着的是连胜奖励还是备战道具也分得开。</summary>
        [Fact]
        public void What_is_waiting_is_part_of_the_board()
        {
            string[] main = { "Z*RYGx" }, leaves = { "..lll." };
            ulong After(string[] streak, string[] preBoosts)
            {
                var state = runner.NewGame(Board(main, leaves).WithGifts(streak, preBoosts), 1);
                Assert.Equal(streak.Length + preBoosts.Length, state.GiftsWaiting);
                return state.Checksum();
            }
            var sums = new[]
            {
                After(Ids(), Ids()), After(Ids("bomb"), Ids()), After(Ids(), Ids("bomb")), After(Ids("ball"), Ids()), After(Ids("bomb", "ball"), Ids()),
                After(Ids("bomb"), Ids("ball")), After(Ids("ball"), Ids("bomb")), After(Ids(), Ids("bomb", "ball")),
            };
            Assert.Equal(sums.Length, sums.Distinct().Count());
        }

        // ---- 能送什么 ----

        /// <summary>没有这种棋子的，放不进一格的，不是特殊棋子的，带着某个 key 会换成不行的，都不能送。</summary>
        [Fact]
        public void Only_special_pieces_can_be_given()
        {
            var config = Board(new[] { "ZRYG" }, rules: new BoardRules(TestBoard.BallRules.Matches, TestBoard.BallRules.Combines, new[] { TestBoard.Replace("odd", "drone", "iron") }));
            foreach (var id in new[] { "rocket", "bomb", "ball" }) Assert.True(config.CanGive(id), id);
            foreach (var id in new[] { "nothing", "", null, "block", "ice", "steady-bomb", "fruit", "iron", "drone" })
            {
                Assert.False(config.CanGive(id), id);
                Assert.Throws<ArgumentException>(() => config.WithGifts(Ids("bomb", id)));
                Assert.Throws<ArgumentException>(() => config.WithGifts(preBoosts: Ids(id)));
            }
        }

        /// <summary>送的这一局里本来不会有，画面也要备着；连它和别的组合出来的一起。</summary>
        [Fact]
        public void Their_pictures_are_loaded()
        {
            var plain = MovingBoard.Config(new[] { "ZRYG" }, rules: new BoardRules(new MatchRule[0], TestBoard.BallRules.Combines));
            string[] Added(GameConfig config) => PiecesInPlay.Of(config).Except(PiecesInPlay.Of(plain)).Select(piece => config.Pieces[piece].Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
            Assert.Contains("ball-bomb", Added(plain.WithGifts(Ids("ball"), Ids("bomb"))));
            Assert.Contains("bomb", Added(plain.WithGifts(Ids("bomb"))));
            Assert.Contains("bomb", Added(plain.WithGifts(preBoosts: Ids("bomb"))));
            Assert.Empty(Added(plain));
        }

        // ---- 录像和后端 ----

        /// <summary>录像里记着送了什么，后端照着重算；和后端自己的记录对不上的，或者送了不能送的，都不认。</summary>
        [Fact]
        public void The_backend_checks_what_was_given()
        {
            string[] streak = Ids("rocket", "bomb", "rocket"), boosts = Ids("rainbow", "drone");
            var config = Content.Level("demo").WithGifts(streak, boosts);
            Assert.Equal(Content.Level("demo").Version, config.Version);
            var replay = Replay.Start(config, 7);
            var state = runner.NewGame(config, 7);
            Assert.Equal(5, Given(state).Length);
            var picker = new Rng(7);
            while (state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out var input, out var result)) replay.Add(input, result.Checksum);

            string json = replay.ToJson();
            replay = Replay.Parse(json);
            Assert.Equal(json, replay.ToJson());
            Assert.Equal(streak, replay.Streak);
            Assert.Equal(boosts, replay.PreBoosts);
            var verifier = new ReplayVerifier(Content);
            foreach (var good in new[] { verifier.Verify(replay), verifier.Verify(replay, Ids(), Ids("bomb", "rocket", "rocket"), Ids("drone", "rainbow")) })
                Assert.Equal((Verdict.Valid, null, state.Checksum()), (good.Verdict, good.DifferentFrom, good.Checksum));

            foreach (var other in new[] { Ids(), Ids("rocket", "bomb"), Ids("rocket", "bomb", "bomb"), Ids("rocket", "bomb", "rocket", "rocket") })
                Assert.Equal(Verdict.WrongGifts, verifier.Verify(replay, streak: other).Verdict);
            foreach (var other in new[] { Ids(), Ids("drone"), streak }) Assert.Equal(Verdict.WrongGifts, verifier.Verify(replay, preBoosts: other).Verdict);

            replay.Streak = Ids("rocket", "fruit");
            Assert.Equal(Verdict.WrongGifts, verifier.Verify(replay).Verdict);
            (replay.Streak, replay.PreBoosts) = (Ids(), Ids());
            var without = verifier.Verify(replay);
            Assert.True(without.Verdict == Verdict.IllegalStep || without.DifferentFrom != null);
        }

        /// <summary>没有送的，录像里不写那两行，以前的录像照样读得了。写得不对的读不了。</summary>
        [Fact]
        public void A_replay_without_gifts_says_nothing_about_them()
        {
            string json = Replay.Start(Content.Level("demo"), 1).ToJson();
            Assert.DoesNotContain("streak", json);
            Assert.DoesNotContain("preBoosts", json);
            Assert.Empty(Replay.Parse(json).Streak.Concat(Replay.Parse(json).PreBoosts));
            foreach (var broken in new[] { "\"streak\":\"bomb\"", "\"streak\":[1]", "\"preBoosts\":null", "\"preBoosts\":[null]" })
                Assert.Throws<FormatException>(() => Replay.Parse("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"1\",\"keys\":[]," + broken + ",\"steps\":[]}"));
        }

        /// <summary>真的关卡，随便送，随便走：送的不多不少都放上去过，录像重算每一步都一样。</summary>
        [Fact]
        public void Random_games_with_gifts_give_the_same_result_again()
        {
            var ids = Content.Level("demo").Pieces.Select(piece => piece.Id).Where(Content.Level("demo").CanGive).ToArray();
            Assert.True(ids.Length >= 4);
            var verifier = new ReplayVerifier(Content);
            foreach (var level in Content.LevelIds)
                for (ulong seed = 1; seed <= 10; seed++)
                {
                    var picker = new Rng(seed);
                    string[] Some() { var some = new string[picker.Range(6)]; for (int i = 0; i < some.Length; i++) some[i] = ids[picker.Range(ids.Length)]; return some; }
                    var config = Content.Level(level).WithGifts(Some(), Some());
                    var state = runner.NewGame(config, seed);
                    var replay = Replay.Start(config, seed);
                    int all = replay.Streak.Count + replay.PreBoosts.Count, given = Given(state).Length;
                    Assert.Equal(all, given + state.GiftsWaiting);
                    for (int step = 0; step < 15 && state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out var input, out var result); step++)
                    {
                        replay.Add(input, result.Checksum);
                        given += Of(state, EventKind.Rewarded).Count(e => e.Value < 0);
                        if (state.Outcome == Outcome.Playing) Assert.Equal(all, given + state.GiftsWaiting);
                    }
                    var back = verifier.Verify(Replay.Parse(replay.ToJson()), Ids(), replay.Streak, replay.PreBoosts);
                    Assert.Equal((Verdict.Valid, null, state.Checksum()), (back.Verdict, back.DifferentFrom, back.Checksum));
                }
        }
    }
}
