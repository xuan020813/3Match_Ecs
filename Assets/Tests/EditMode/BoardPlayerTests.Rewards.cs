using System.Collections.Generic;
using System.Linq;
using Match3.Authoring.Editor;
using Match3.Client;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;

namespace Match3.Tests.EditMode
{
    /// <summary>胜利秀：前面的演完了，一颗接一颗地放，放好了一起引爆。买步送的、开局没有地方放的也是一颗接一颗。</summary>
    public partial class BoardPlayerTests
    {
        const float Near = 0.002f;

        /// <summary>开局，走一步，播完。换 2、3 两格消掉三个红的。</summary>
        IReadOnlyList<GameEvent> Win(ulong seed, int moves)
        {
            tweak = level => level.Moves = moves;
            falling = runner.NewGame(Laid(new[] { "RRBR...", "YBGYBGY", "GYBGYBG" }), seed);
            player.Show(falling);
            Meet();
            var events = runner.Step(falling, PlayerInput.Swap(2, 3)).Events;
            Watch(events, Frame);
            CheckPlan(Frame, "第 " + seed + " 局");
            return events;
        }

        /// <summary>这几颗出现的时候，照事件的先后。</summary>
        List<(Entity Made, float At)> Rewards(IReadOnlyList<GameEvent> events)
            => Enumerable.Range(0, events.Count).Where(i => events[i].Kind == EventKind.Rewarded).Select(i => events[i + 2].Entity)
                .Select(made => (made, planned.Acts.Single(act => act.Who.Entity == made && act.Act == PieceAct.Appear).At)).ToList();

        [Test]
        public void The_show_places_one_after_another_and_sets_them_off_together([Values] bool all)
        {
            WaitForAll(all, all, all);
            rules = new BoardRules(rules.Matches, rules.Combines, show: new[] { new ShowRule(KindOf("rocket"), 1), new ShowRule(KindOf("bomb"), 1) });
            goals = new[] { new Goal(KindOf("fruit"), CountKind.Cleared, 3) };
            Observe(player);
            var counted = new List<(int Left, float Time)>();
            player.ShowCounted += left => counted.Add((left, player.Time));
            for (ulong seed = 1; seed <= 10; seed++)
            {
                counted.Clear();
                var events = Win(seed, moves: 5);
                Assert.AreEqual(Outcome.Won, falling.Outcome);
                var made = Rewards(events);
                Assert.AreEqual(4, made.Count);
                float start = made[0].At, last = made[3].At;
                for (int i = 0; i < 4; i++) Assert.AreEqual(start + i * Timing.Reward, made[i].At, Near, "一颗接一颗");
                Assert.IsTrue(planned.Acts.Where(act => act.At < start - Near).All(act => act.At + act.Seconds <= start + Near), "前面的都演完了");

                CollectionAssert.AreEqual(new[] { 4, 3, 2, 1, 0 }, counted.Select(one => one.Left));
                Assert.AreEqual(counted[0].Time, counted[1].Time, "开始的时候就放第一颗");
                for (int i = 0; i < 4; i++) Assert.That(counted[i + 1].Time - made[i].At, Is.InRange(-Near, Frame + Near));

                // 放的时候没有别的在动；到了时候，四颗一起。
                Assert.IsTrue(planned.Acts.Where(act => act.At > start + Near && act.At < last + Timing.Reward - Near).All(act => act.Act == PieceAct.Appear));
                foreach (var (one, _) in made)
                    Assert.AreEqual(last + Timing.Reward, planned.Acts.Where(act => act.Who.Entity == one && act.Act != PieceAct.Appear).Min(act => act.At), Near, "一起引爆");
            }
        }

        /// <summary>开着收集活动，只是多几条事件：合成、过关、胜利秀，一样的东西在一样的时候演。</summary>
        [Test]
        public void Counting_for_an_activity_does_not_change_what_is_shown([Values] bool all)
        {
            WaitForAll(all, all, all);
            goals = new[] { new Goal(KindOf("fruit"), CountKind.Cleared, 4) };
            tweak = level => level.Moves = 4;
            Observe(player);
            for (ulong seed = 1; seed <= 5; seed++) CollectionAssert.AreEqual(Acts(seed, false), Acts(seed, true), "第 " + seed + " 局");

            List<string> Acts(ulong seed, bool counting)
            {
                var config = Laid(new[] { "RRYGYBG", "RGRBYBY", "YBGYBGY" });
                falling = runner.NewGame(counting ? config.WithActivity(ActivityTarget.RedFruit, ActivityTarget.Drone) : config, seed);
                player.Show(falling);
                float start = player.Time;
                var events = runner.Step(falling, PlayerInput.Swap(8, 9)).Events;
                Assert.AreEqual(Outcome.Won, falling.Outcome);
                Assert.AreEqual(counting, events.Any(e => e.Kind == EventKind.Tallied));
                if (counting) Assert.AreEqual(1, falling.Activity()[ActivityTarget.Drone]);
                Watch(events, Frame);
                return planned.Acts.Select(act => act.Who.Entity + " " + act.Act + " " + (act.At - start).ToString("F2")).ToList();
            }
        }

        /// <summary>没有东西可放，场上现成的也照样引爆。</summary>
        [Test]
        public void Without_moves_left_only_what_is_there_goes_off()
        {
            rules = new BoardRules(rules.Matches, rules.Combines, show: new[] { new ShowRule(KindOf("bomb"), 1) });
            goals = new[] { new Goal(KindOf("fruit"), CountKind.Cleared, 3) };
            tweak = level => level.Moves = 1;
            Observe(player);
            var counted = new List<int>();
            player.ShowCounted += counted.Add;
            falling = runner.NewGame(Laid(new[] { "RRBR....", "YBGYBG*Y", "GYBGYBGB" }), 1);
            player.Show(falling);
            Meet();
            var bomb = falling.Board.Top(14);
            Watch(runner.Step(falling, PlayerInput.Swap(2, 3)).Events, Frame);
            CollectionAssert.AreEqual(new[] { 0 }, counted);
            float blown = planned.Acts.Where(act => act.Who.Entity == bomb).Min(act => act.At);
            Assert.GreaterOrEqual(blown, planned.Acts.Where(act => act.Act == PieceAct.Die && act.Who.Cell < 3).Max(act => act.At + act.Seconds) - Near);
            Assert.IsFalse(player.TryGetView(bomb, out _));
        }

        /// <summary>开局送的，一开始就摆在盘面上。放不下的，后来某一步都演完了，再一颗接一颗出现。</summary>
        [Test]
        public void Gifts_are_there_from_the_start_or_come_after_a_step([Values] bool all)
        {
            WaitForAll(all, all, all);
            Observe(player);
            falling = runner.NewGame(Laid(new[] { "RYGBRYGB" }).WithGifts(new[] { "rocket", "bomb" }, new[] { "rainbow" }), 1);
            player.Show(falling);
            var given = falling.Events.Where(e => e.Kind == EventKind.Spawned).ToList();
            Assert.AreEqual(3, given.Count);
            foreach (var e in given) Assert.IsTrue(player.TryGetView(e.Entity, out _));

            // 全是炸弹，没有地方；炸开了，补下来的水果才换得掉。
            falling = runner.NewGame(Laid(new[] { "********" }, refill: true).WithGifts(new[] { "rocket", "bomb" }, new[] { "rainbow", "rocket" }), 1);
            Assert.AreEqual(4, falling.GiftsWaiting);
            player.Show(falling);
            Meet();
            var events = runner.Step(falling, PlayerInput.Click(1)).Events;
            Watch(events, Frame);
            CheckPlan(Frame, "补放");
            var made = Rewards(events);
            CollectionAssert.AreEqual(new[] { "rocket", "bomb", "rainbow", "rocket" }, made.Select(one => pieces[falling.World.Get<Unit>(one.Made).Piece].Id));
            for (int i = 0; i < made.Count; i++) Assert.AreEqual(made[0].At + i * Timing.Reward, made[i].At, Near);
            Assert.IsTrue(planned.Acts.Where(act => act.At < made[0].At - Near).All(act => act.At + act.Seconds <= made[0].At + Near), "前面的都演完了");
            foreach (var one in OnBoard(falling)) Assert.IsTrue(player.TryGetView(one, out _));
        }

        /// <summary>买步没有别的动静，送的马上一颗接一颗出现。不是胜利秀，不倒数。</summary>
        [Test]
        public void What_comes_with_bought_moves_appears_one_after_another([Values] bool some)
        {
            Observe(player);
            var recorder = new StepRecorder();
            recorder.Follow(player);
            player.ShowCounted += _ => Assert.Fail("不是胜利秀");
            goals = new[] { new Goal(KindOf("fruit"), CountKind.Cleared, 99) };
            Win(1, moves: 1);
            Assert.AreEqual(Outcome.OutOfMoves, falling.Outcome);

            var gifts = some ? new[] { "rocket", "bomb", "rainbow" } : new string[0];
            Meet();
            var result = runner.Step(falling, PlayerInput.Buy(5, gifts));
            Assert.AreEqual(Reject.None, result.Reject);
            Watch(result.Events, Frame, recorder.Tick);
            Assert.IsFalse(player.Busy);
            CheckPlan(Frame, "买步");
            Assert.AreEqual((5, 0), (planned.Bought, planned.Moved.Count));
            Assert.AreEqual("买 5 步", recorder.Steps.Last().Title);
            var made = Rewards(result.Events);
            CollectionAssert.AreEqual(gifts, made.Select(one => pieces[falling.World.Get<Unit>(one.Made).Piece].Id));
            for (int i = 0; i < made.Count; i++) Assert.AreEqual(planned.Began + i * Timing.Reward, made[i].At, Near);
            foreach (var one in OnBoard(falling)) Assert.IsTrue(player.TryGetView(one, out _));
        }
    }
}
