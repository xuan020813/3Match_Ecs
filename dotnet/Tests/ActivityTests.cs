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
    /// <summary>收集活动：数红色水果和合成出来的无人机。</summary>
    public class ActivityTests
    {
        static readonly ContentPack Content = new ContentPack(ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content")));
        static readonly ActivityTarget[] Both = { ActivityTarget.RedFruit, ActivityTarget.Drone };
        static readonly int Drone = TestBoard.IndexOf("drone");
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] cover = null, BoardRules rules = null, int moves = 10, Goal[] goals = null)
            => runner.NewGame(MovingBoard.Config(main, cover, rules: rules, moves: moves, goals: goals).WithActivity(Both), 1);

        static (int Red, int Drones) Counts(GameState state) => (state.Activity()[ActivityTarget.RedFruit], state.Activity()[ActivityTarget.Drone]);
        static GameEvent[] Told(GameState state, ActivityTarget target) => state.Events.Where(e => e.Kind == EventKind.Tallied && e.From == (int)target).ToArray();

        /// <summary>数值填在活动表里，改了就和表对不上。</summary>
        [Fact]
        public void The_numbers_are_those_of_the_table()
        {
            Assert.Equal(new[] { (1, "RedFruit"), (2, "Drone") }, Enum.GetValues(typeof(ActivityTarget)).Cast<ActivityTarget>().Select(target => ((int)target, target.ToString())));
            Assert.Throws<ArgumentException>(() => Content.Level("demo").WithActivity((ActivityTarget)3));
            Assert.Throws<ArgumentException>(() => Content.Level("demo").WithActivity(0));
            Assert.All(Both, target => Assert.True(ActivityRules.Has(target)));
            Assert.False(ActivityRules.Has((ActivityTarget)3));
        }

        /// <summary>四合一：四格都算，落点那一格也算，和关卡目标一样；合成的无人机算一个。</summary>
        [Fact]
        public void Every_cell_of_a_merge_counts_the_one_it_lands_on_as_well()
        {
            var state = Open(new[] { "RRYG", "RGRB" }, rules: TestBoard.DroneRules(), goals: new[] { new Goal(0, CountKind.Cleared, 9, Colors.Red) });
            Assert.True(runner.Step(state, PlayerInput.Swap(5, 6)).Legal);
            Assert.Equal((4, 1), Counts(state));
            Assert.Equal(4, 9 - state.Goals[0].Left);

            // 每一笔都说清楚是哪一颗、在哪一格、一共几个。
            var red = Told(state, ActivityTarget.RedFruit);
            Assert.Equal(new[] { 1, 2, 3, 4 }, red.Select(e => e.Value));
            Assert.Equal(new[] { 0, 1, 4, 5 }, red.Select(e => e.To).OrderBy(cell => cell));
            var made = Assert.Single(Told(state, ActivityTarget.Drone));
            Assert.Equal((5, 1), (made.To, made.Value));
            Assert.Equal(Drone, state.World.Get<Unit>(made.Entity).Piece);
        }

        /// <summary>别的颜色不算；被盖住的，打掉的是冰，也不算。</summary>
        [Fact]
        public void Only_red_fruit_that_is_really_cleared_counts()
        {
            var state = Open(new[] { "RYRG", "B*RP", "GKYB" }, new[] { "i...", "....", "...." });
            runner.Step(state, PlayerInput.Click(5));
            Assert.Equal((2, 0), Counts(state));
        }

        /// <summary>彩球直接打掉的算；变成炸弹的那几颗不是被消除，和关卡目标一样不算。</summary>
        [Fact]
        public void Fruit_a_ball_turns_into_something_else_is_not_cleared()
        {
            var state = Open(new[] { "R@RY", "SSSS", "RSSR" });
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal((4, 0), Counts(state));

            var rules = new BoardRules(TestBoard.Rules.Matches, new[] { new CombineRule(TestBoard.IndexOf("ball"), TestBoard.IndexOf("bomb"), TestBoard.IndexOf("ball-bomb")) });
            state = Open(new[] { "@*SSSSSS", "SSSSSSSS", "SSSSSSRS", "SSSSSSSS", "SSSRSSSS" }, rules: rules, goals: new[] { new Goal(0, CountKind.Cleared, 9, Colors.Red) });
            Assert.True(runner.Step(state, PlayerInput.Swap(0, 1)).Legal);
            Assert.Equal(2, state.Events.Count(e => e.Kind == EventKind.Left && (e.To == 22 || e.To == 35)));
            Assert.Equal((0, 0, 9), (Counts(state).Red, Counts(state).Drones, state.Goals[0].Left));
        }

        /// <summary>摆着的、送的、两颗组合的，都不是合成出来的无人机。</summary>
        [Fact]
        public void Only_drones_made_by_a_match_count()
        {
            var state = Open(new[] { "ddYG", "BYGB" }, rules: TestBoard.DroneRules());
            Assert.True(runner.Step(state, PlayerInput.Swap(0, 1)).Legal);
            Assert.Equal(0, Counts(state).Drones);

            var config = Content.Level("demo").WithGifts(new[] { "drone", "drone" }, new[] { "drone" }).WithActivity(Both);
            state = runner.NewGame(config, 3);
            Assert.Equal(3, state.Events.Count(e => e.Kind == EventKind.Rewarded));
            Assert.Equal((0, 0), Counts(state));
        }

        /// <summary>买步以后接着数，不从头来。</summary>
        [Fact]
        public void Bought_moves_go_on_counting()
        {
            var state = Open(new[] { "RRBR.", "YGYBG", "RRGRY" }, moves: 1, goals: new[] { new Goal(0, CountKind.Cleared, 99) });
            Assert.Equal(Outcome.OutOfMoves, runner.Step(state, PlayerInput.Swap(2, 3)).Outcome);
            Assert.Equal(3, Counts(state).Red);
            Assert.True(runner.Step(state, PlayerInput.Buy(2)).Legal);
            Assert.Equal(3, Counts(state).Red);
            Assert.True(runner.Step(state, PlayerInput.Swap(12, 13)).Legal);
            Assert.Equal(6, Counts(state).Red);
        }

        /// <summary>胜利秀里炸掉的红水果、掉下来又合成的无人机，都算。拿发生的事另外数一遍来对。</summary>
        [Fact]
        public void The_victory_show_counts_as_well()
        {
            var show = new[] { new ShowRule(TestBoard.IndexOf("rocket"), 1), new ShowRule(TestBoard.IndexOf("bomb"), 1) };
            var drones = TestBoard.DroneRules();
            var rules = new BoardRules(drones.Matches, drones.Combines, drones.Replaces, true, show);
            int redInShow = 0, dronesInShow = 0;
            for (ulong seed = 1; seed <= 150; seed++)
            {
                var state = runner.NewGame(Shuffled(seed, rules).WithActivity(Both), seed);
                var picker = new Rng(seed);
                var seen = new Recount(state);
                while (state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out _, out _))
                {
                    seen.Add(state);
                    Assert.Equal((seen.Red, seen.Drones), Counts(state));
                }
                redInShow += seen.RedInShow;
                dronesInShow += seen.DronesInShow;
            }
            Assert.True(redInShow > 100, "胜利秀里只消掉了 " + redInShow + " 颗红的");
            Assert.True(dronesInShow > 0, "胜利秀里一架无人机也没有合成过");
        }

        /// <summary>6×6 摆满四种颜色，收集 6 颗水果就赢，会补充。</summary>
        static GameConfig Shuffled(ulong seed, BoardRules rules)
        {
            var rng = new Rng(seed);
            var rows = new string[6];
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < 6; x++) rows[y] += "RYGB"[rng.Range(4)];
            return MovingBoard.Config(rows, refill: true, rules: rules, moves: 6, goals: new[] { new Goal(0, CountKind.Cleared, 6) });
        }

        /// <summary>只看事件，自己记着每一颗是什么，另外数一遍。</summary>
        sealed class Recount
        {
            readonly Dictionary<Entity, (int Piece, Colors Color)> known = new Dictionary<Entity, (int, Colors)>();
            public int Red, Drones, RedInShow, DronesInShow;

            public Recount(GameState state)
            {
                for (int i = 0; i < state.World.Count; i++) known[state.World.At(i)] = (state.World.Get<Unit>(state.World.At(i)).Piece, Traits.Of(state.World, state.World.At(i)).Color);
            }

            public void Add(GameState state)
            {
                bool show = false;
                var gathered = new HashSet<int>();   // 死掉以后合成到了哪几格；组合的原料是离场，不是死亡
                var dead = new HashSet<Entity>();
                foreach (var e in state.Events)
                {
                    if (e.Kind == EventKind.ShowStarted) show = true;
                    if (e.Kind == EventKind.Died) dead.Add(e.Entity);
                    if (e.Kind == EventKind.Merged && dead.Contains(e.Entity)) gathered.Add(e.To);
                    if (e.Kind == EventKind.Died && e.Value == 0 && known[e.Entity].Piece == 0 && known[e.Entity].Color == Colors.Red) { Red++; if (show) RedInShow++; }
                    if (e.Kind != EventKind.Spawned) continue;
                    known[e.Entity] = (e.Piece, e.Traits.Color);
                    if (gathered.Remove(e.To) && e.Piece == Drone) { Drones++; if (show) DronesInShow++; }
                }
            }
        }

        // ---- 不影响别的 ----

        /// <summary>有没有活动，每一步的盘面都一样，事件也只多出这几条；后端照着录像算出同样的数，录像里不写。</summary>
        [Fact]
        public void It_changes_nothing_and_the_backend_finds_the_same_numbers()
        {
            var verifier = new ReplayVerifier(Content);
            int red = 0, drones = 0;
            foreach (var level in Content.LevelIds)
                for (ulong seed = 1; seed <= 2; seed++)   // 一局不带 key，一局带
                {
                    var keys = seed % 2 == 0 ? new[] { "super_ball" } : new string[0];
                    GameConfig plain = Content.Level(level), counting = plain.WithActivity(Both);
                    Assert.Equal((plain.Version, 0), (counting.Version, plain.Tallies.Count));
                    GameState state = runner.NewGame(counting, seed, keys), other = runner.NewGame(plain, seed, keys);
                    Assert.Empty(other.Activity());
                    Assert.Equal(other.Checksum(), state.Checksum());
                    var replay = Replay.Start(counting, seed, keys);
                    Assert.Equal(Replay.Start(plain, seed, keys).ToJson(), replay.ToJson());

                    var picker = new Rng(seed);
                    for (int step = 0; step < 8 && state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out var input, out var result); step++)
                    {
                        replay.Add(input, result.Checksum);
                        Assert.Equal(result.Checksum, runner.Step(other, input).Checksum);
                        Assert.Equal(other.Events.Select(e => e.ToString()), state.Events.Where(e => e.Kind != EventKind.Tallied).Select(e => e.ToString()));
                    }

                    var back = verifier.Verify(Replay.Parse(replay.ToJson()), keys, activity: Both);
                    Assert.Equal((Verdict.Valid, null), (back.Verdict, back.DifferentFrom));
                    Assert.Equal(Counts(state), (back.Activity[ActivityTarget.RedFruit], back.Activity[ActivityTarget.Drone]));
                    Assert.Empty(verifier.Verify(replay, keys).Activity);
                    red += Counts(state).Red;
                    drones += Counts(state).Drones;
                }
            Assert.True(red > 0 && drones > 0, "红 " + red + "，无人机 " + drones);
        }
    }
}
