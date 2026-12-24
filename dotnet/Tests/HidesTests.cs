using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「藏着东西」：被消除时、挨打时拿出来，每回合重新藏，跑到旁边的同种棋子里。</summary>
    public class HidesTests
    {
        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static Opening Set(string name, object value) => new Opening(GameComponents.All.Get<Hides>().Openings.Single(field => field.Name == name), value);
        static readonly Opening Has = Set("里面有东西", YesNo.Yes);
        static Opening Starts(int health) => TestBoard.Opening<Health>(health);

        static readonly int First = TestBoard.Pieces.Count;
        static readonly PieceDef Egg = GroupBoard.Piece("duck-egg", "小黄鸭蛋", GroupBoard.Health(3), C<Fallable>(), C(new Hides()));
        static readonly PieceDef Shrub = GroupBoard.Piece("shrub", "灌木", GroupBoard.Health(3), C(new Hides { Next = HideNext.Runs }));
        static readonly PieceDef Hole = GroupBoard.Piece("rabbit-hole", "兔子洞", GroupBoard.Hard, C(new Hides { When = FindWhen.Struck, Next = HideNext.Again }), C(new Becomes { GoalDone = Fate.Leaves, Waits = YesNo.Yes }));

        static Goal Finds(int count) => new Goal(First, CountKind.Found, count);

        readonly BoardRunner runner = new BoardRunner();
        GameState Start(GameConfig config, params Goal[] goals) => Start(config, 1, goals);
        GameState Start(GameConfig config, ulong seed, params Goal[] goals) { config.Level.Goals = goals; return runner.NewGame(config, seed); }
        /// <summary>里面有东西的是哪几格。</summary>
        static int[] Full(GameState state) => Enumerable.Range(0, state.Board.CellCount).Where(cell => state.Board.At(Layer.Main, cell) is { IsNone: false } entity && state.World.TryGet(entity, out Hides hides) && hides.Has == YesNo.Yes).ToArray();
        static (EventKind, int)[] Told(StepResult result, params EventKind[] kinds) => result.Events.Where(e => kinds.Contains(e.Kind)).Select(e => (e.Kind, e.To)).ToArray();

        // ---- 被消除时 ----

        /// <summary>小黄鸭蛋：打掉的那一下才拿出来，里面没有的就没有。先死亡，再拿出，再计目标。</summary>
        [Fact]
        public void An_egg_gives_its_duck_when_it_breaks()
        {
            var board = new GroupBoard().Add('d', Egg, 0, Has).Add('e', Egg);
            var config = board.Config(new[] { "deSS" });
            config.Level.Goals = new[] { Finds(Goal.All), Finds(1) };
            var sandbox = new Sandbox(config);
            Assert.Equal(new[] { 1, 1 }, sandbox.State.Goals.Select(goal => goal.Left));
            for (int i = 0; i < 3; i++) Assert.True(sandbox.Hit(1, DamageKinds.Explosion));
            for (int i = 0; i < 2; i++) Assert.True(sandbox.Hit(0, DamageKinds.Splash));
            Assert.Equal(new[] { 1, 1 }, sandbox.State.Goals.Select(goal => goal.Left));
            Assert.True(sandbox.Hit(0, DamageKinds.Splash));
            Assert.Equal(new[] { EventKind.Attacked, EventKind.Damaged, EventKind.Died, EventKind.Found, EventKind.GoalChanged, EventKind.GoalChanged }, sandbox.State.Events.Select(e => e.Kind));
            Assert.Equal(new[] { 0, 0 }, sandbox.State.Goals.Select(goal => goal.Left));
        }

        /// <summary>寻路按「关卡目标」选的时候，只有里面有的才算能推进。</summary>
        [Fact]
        public void A_seeker_goes_for_the_one_that_has_something()
        {
            var board = new GroupBoard().Add('d', Egg, 0, Has).Add('e', Egg).Add('?', TestBoard.Seeker(new Area(AreaShape.Cell), SeekRule.Goal));
            var state = Start(board.Config(new[] { "?eedee" }), Finds(1));
            Assert.Equal(3, runner.Step(state, PlayerInput.Click(0)).Events.Single(e => e.Kind == EventKind.Flew).To);
        }

        // ---- 挨打时，每回合重新藏 ----

        /// <summary>兔子洞：有就拿出来，洞留着；空了再打没有用，照样挡住下面。</summary>
        [Fact]
        public void A_hole_gives_its_rabbit_once_and_stays()
        {
            var board = new GroupBoard().Add('r', Hole, 0, Has);
            var config = board.Config(new[] { "r" }, ground: new[] { "s" });
            config.Level.Goals = new[] { Finds(5) };
            var sandbox = new Sandbox(config);
            for (int i = 0; i < 2; i++)
            {
                Assert.True(sandbox.Hit(0, DamageKinds.Explosion));
                Assert.Equal(i == 0 ? 1 : 0, sandbox.State.Events.Count(e => e.Kind == EventKind.Found));
                Assert.Equal((4, 2), (sandbox.State.Goals[0].Left, TestBoard.GroundAt(sandbox.State, 0)));
            }
        }

        /// <summary>每回合结束：先清空旧的，再重新挑几个洞。写了几颗就几颗，目标差得更少就照差的来。</summary>
        [Fact]
        public void Rabbits_hide_again_every_turn()
        {
            var count = Set("每回合藏几颗", 3);
            var board = new GroupBoard().Add('r', Hole, 0, Has, count).Add('o', Hole, 0, count);
            var state = Start(board.Config(new[] { "*SSSrooooSSS*SSS*SSS*" }), Finds(4));
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(3, Full(state).Length);
            Assert.Equal((EventKind.Hid, 4), Told(result, EventKind.Hid)[0]);
            Assert.Equal(new[] { 0, 1, 1, 1 }, result.Events.Where(e => e.Kind == EventKind.Hid).Select(e => e.Value));

            var places = new HashSet<int>(Full(state));
            foreach (int click in new[] { 12, 16, 20 }) { runner.Step(state, PlayerInput.Click(click)); Assert.Equal(3, Full(state).Length); places.UnionWith(Full(state)); }
            Assert.True(places.Count > 3);
        }

        [Fact]
        public void No_more_rabbits_hide_than_are_wanted()
        {
            var board = new GroupBoard().Add('o', Hole, 0, Set("每回合藏几颗", 8));
            var state = Start(board.Config(new[] { "*SSSoooo" }), Finds(2));
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(2, Full(state).Length);

            state = Start(board.Config(new[] { "*SSSoooo" }), Finds(9));
            ulong random = state.Rng.State;
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { 4, 5, 6, 7 }, Full(state));
            Assert.Equal(random, state.Rng.State);   // 全都选上，不用抽
        }

        /// <summary>目标完成了，洞在回合结束时离场，不会先藏一次。没有写几颗，就是一颗。</summary>
        [Fact]
        public void Holes_leave_once_every_rabbit_is_caught()
        {
            var board = new GroupBoard().Add('r', Hole, 0, Has).Add('o', Hole);
            var state = Start(board.Config(new[] { "*rSSoo" }), Finds(1), new Goal(0, CountKind.Cleared, 9));
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal("......", board.Draw(state)[0]);
            Assert.Equal(new[] { (EventKind.Found, 1), (EventKind.Left, 1), (EventKind.Left, 4), (EventKind.Left, 5) }, Told(result, EventKind.Found, EventKind.Left, EventKind.Hid));

            state = Start(board.Config(new[] { "*SSSoo" }), Finds(9));
            runner.Step(state, PlayerInput.Click(0));
            Assert.Single(Full(state));
        }

        // ---- 跑到相连的 ----

        /// <summary><c>f</c> 是露出来的狐狸，<c>F</c> 是还没露出来的，<c>1</c>、<c>3</c> 是空灌木，剩几点血。</summary>
        static GroupBoard Shrubs() => new GroupBoard().Add('f', Shrub, 0, Has, Starts(1)).Add('F', Shrub, 0, Has, Starts(2)).Add('1', Shrub, 0, Starts(1)).Add('3', Shrub);

        /// <summary>各个种子跑一回合，跑过哪几步。</summary>
        IEnumerable<GameEvent[]> Runs(params string[] main)
        {
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var state = Start(Shrubs().Config(main), seed, Finds(9));
                yield return runner.Step(state, PlayerInput.Click(0)).Events.Where(e => e.Kind == EventKind.Ran).ToArray();
            }
        }

        /// <summary>第一步一定跑，第二步 75%，第三步 50%，最多三步；血还多的空灌木也进得去。</summary>
        [Fact]
        public void A_fox_runs_one_to_three_steps()
        {
            var steps = Runs("*SSSf13113").Select(run => run.Length).ToList();
            Assert.Equal(new[] { 1, 2, 3 }, steps.Distinct().OrderBy(step => step));
            Assert.InRange(steps.Count(step => step == 1), 30, 70);      // 25%
            Assert.InRange(steps.Count(step => step == 3), 55, 95);      // 37.5%
        }

        [Fact]
        public void What_runs_is_still_there_afterwards()
        {
            var state = Start(Shrubs().Config(new[] { "*SSSf1S1" }), Finds(Goal.All));
            var before = (state.Board.Top(4), state.Board.Top(5));
            var e = runner.Step(state, PlayerInput.Click(0)).Events.Single(ev => ev.Kind == EventKind.Ran);   // 不走回头路，隔着的过不去
            Assert.Equal((before.Item1, before.Item2, 4, 5, 1), (e.Entity, e.Other, e.From, e.To, e.Value));
            Assert.Equal(new[] { 5 }, Full(state));
            Assert.Equal(1, state.Goals[0].Left);
        }

        /// <summary>还没有露出来的不跑，别的也进不去。</summary>
        [Fact]
        public void One_that_is_not_showing_stays()
        {
            Assert.All(Runs("*SSS1F1S1Ff"), Assert.Empty);
        }

        /// <summary>能接着直走就直走。</summary>
        [Fact]
        public void It_keeps_going_straight_if_it_can()
        {
            var straight = Runs("*SSSS1SS", "SSSSf111", "SSSSS1SS").Where(run => run.Length > 1).ToList();
            Assert.All(straight, run => Assert.Equal(run[0].To * 2 - run[0].From, run[1].To));
            var turned = Runs("*SSSS1SS", "SSSSf1SS", "SSSSS1SS").Where(run => run.Length > 1).Select(run => run[1].To).Distinct();
            Assert.Equal(new[] { 5, 21 }, turned.OrderBy(cell => cell));   // 前面没有路，才拐弯
        }

        /// <summary>有别的路就不挨着别的狐狸；一轮里每一个走一步，走完一轮再下一轮。</summary>
        [Fact]
        public void It_keeps_away_from_the_others()
        {
            foreach (var run in Runs("*SSS1f1f1"))
            {
                Assert.Equal((5, 4, 1), (run[0].From, run[0].To, run[0].Value));
                Assert.Equal((7, 1), (run[1].From, run[1].Value));
                Assert.Equal(run.Select(e => e.Value).OrderBy(round => round), run.Select(e => e.Value));
            }
        }

        // ---- 配置 ----

        [Fact]
        public void The_level_says_which_ones_have_something()
        {
            var board = new GroupBoard().Add('d', Egg, 0, Has).Add('e', Egg).Add('r', Hole, 0, Has, Set("每回合藏几颗", 8)).Add('o', Hole, 0, Set("每回合藏几颗", 8));
            foreach (var piece in new[] { Egg, Hole, Shrub }) Assert.Empty(board.ErrorsOf(piece));
            Assert.Empty(board.ErrorsOf(new[] { "dero" }));
            Assert.Contains("每一颗兔子洞的「每回合藏几颗」要写得一样", Assert.Single(board.Add('p', Hole).ErrorsOf(new[] { "op" })));
            Assert.Contains("小黄鸭蛋不能写「每回合藏几颗」", Assert.Single(board.Add('q', Egg, 0, Set("每回合藏几颗", 8)).ErrorsOf(new[] { "q" })));
            Assert.Contains("只能占 1x1", Assert.Single(board.ErrorsOf(new PieceDef("big", "大灌木", new Blueprint(GroupBoard.Health(1), C(new Hides { Next = HideNext.Runs })), width: 2, height: 2))));
        }

        [Fact]
        public void Goals_that_cannot_be_found_are_told()
        {
            string[] Errors(PieceDef piece, int count, string main)
            {
                var board = new GroupBoard().Add('d', piece, 0, Has).Add('e', piece);
                var config = board.Config(new[] { main });
                config.Level.Goals = new[] { Finds(count) };
                var errors = new List<string>();
                Content.LevelFile.Read(Content.LevelFile.Write(config.Level, config.Pieces), "test", config.Pieces, errors);
                return errors.ToArray();
            }
            Assert.Empty(Errors(Egg, 2, "dde"));
            Assert.Empty(Errors(Egg, Goal.All, "de"));
            Assert.Empty(Errors(Hole, 40, "e"));
            Assert.Contains("里拿出 3 个，写了「里面有东西」的只有 2 颗", Assert.Single(Errors(Egg, 3, "dde")));
            Assert.Contains("里拿出全部，写了「里面有东西」的只有 0 颗", Assert.Single(Errors(Egg, Goal.All, "e")));
            Assert.Contains("数不出一共有几个", Assert.Single(Errors(Hole, Goal.All, "d")));
            Assert.Contains("没有「藏着东西」", Assert.Single(Errors(GroupBoard.Piece("plain", "普通", GroupBoard.Health(1)), 1, "e")));
        }
    }
}
