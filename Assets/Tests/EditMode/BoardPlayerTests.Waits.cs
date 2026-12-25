using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    /// <summary>要不要等整个棋盘：平常都不等，<see cref="BoardTiming"/> 里可以一处一处地改成等。</summary>
    public partial class BoardPlayerTests
    {
        /// <summary>这几处改成等整个棋盘，没有写的不等。</summary>
        void WaitForAll(bool falls = false, bool rounds = false, bool others = false) => Set(pace, falls, rounds, others);

        static void Set(BoardTiming timing, bool falls, bool rounds, bool others)
        {
            JsonUtility.FromJsonOverwrite("{\"fallsWaitForAll\":" + (falls ? "true" : "false") + ",\"roundsWaitForAll\":" + (rounds ? "true" : "false") + ",\"othersWaitForAll\":" + (others ? "true" : "false") + "}", timing);
            Assert.AreEqual((falls, rounds, others), (timing.FallsWaitForAll, timing.RoundsWaitForAll, timing.OthersWaitForAll));
        }

        /// <summary>没有另外设过的，一处也不等整个棋盘。</summary>
        [Test]
        public void Nothing_waits_for_the_whole_board_unless_told_to()
            => Assert.AreEqual((false, false, false), (Timing.FallsWaitForAll, Timing.RoundsWaitForAll, Timing.OthersWaitForAll));

        /// <summary>十字先炸空了三格，火箭飞到远处才炸这一整排：炸过去以前，上面的不掉进这一排。</summary>
        [Test]
        public void Nothing_falls_into_a_cell_that_a_blast_has_yet_to_reach([Values] bool all)
        {
            WaitForAll(falls: all);
            Say('+', "drone-rocket", With("开局方向", Axes.Horizontal));
            var sandbox = Set(Laid(new[]
            {
                "RYGBYRG",
                "YGBGRGB",
                "B+GYBRx",
                "GBYRGBY",
                "RGBYRGR",
            }));
            var above = new[] { (Piece: Main(falling, 7), X: 0), (Piece: Main(falling, 1), X: 1), (Piece: Main(falling, 9), X: 2) };
            var result = sandbox.Destroy(15);
            Assert.IsTrue(result.Legal);
            Watch(result.Events, Frame);
            float hit = this.all.Single(one => one.Act == PieceAct.Hit).Time;
            int center = result.Events.Single(e => e.Kind == EventKind.Flew).To % 7;
            Assert.Greater(hit, 0.4f);
            foreach (var (piece, x) in above)
            {
                float start = DropsOf(piece).First().Start;
                if (all) Assert.GreaterOrEqual(start, hit);
                else Assert.AreEqual(hit + Timing.Spread * (center - x), start, Frame * 1.5f, "第 " + x + " 列");
            }
        }

        /// <summary>左边掉一格就凑成三个，右边要掉五格：左边的不等右边落稳就消除。选了等全盘的就要等。</summary>
        [Test]
        public void The_next_match_waits_only_for_its_own_pieces([Values] bool all)
        {
            WaitForAll(rounds: all);
            var sandbox = Set(Laid(new[]
            {
                "    GBY",
                "  R YGB",
                "RRG#BYG",
                "####YGB",
                "####*YG",
                "####BGY",
                "####GBY",
            }));
            var red = Main(falling, 9);
            var result = sandbox.Destroy(32);
            Assert.IsTrue(result.Legal);
            Watch(result.Events, Frame);
            float matched = this.all.Where(one => one.Act == PieceAct.Die).Max(one => one.Time), landed = this.all.Where(one => one.Act == PieceAct.Land).Max(one => one.Time);
            var own = this.all.Where(one => one.Act == PieceAct.Drop && player.OwnerOf(one.Piece) == red).Single();
            Assert.GreaterOrEqual(matched, own.Time + own.Seconds - 0.001f, "自己落稳了才消");
            if (all) Assert.GreaterOrEqual(matched, landed);
            else
            {
                Assert.AreEqual(own.Time + own.Seconds, matched, Frame * 1.5f);
                Assert.Less(matched, landed - 0.05f);
            }
        }

        /// <summary>打完以后有一颗换了颜色，说不出是谁引起的：跟着前一件，也就是无人机打中，不等彩球射完。选了等全盘的就要等。</summary>
        [Test]
        public void What_has_no_known_cause_follows_the_act_before_it([Values] bool all)
        {
            WaitForAll(others: all);
            var doer = new Doer();
            bool done = false;
            doer.AttacksDone = state =>
            {
                if (!done) Doer.Recolor(state, Main(state, 24), Colors.Pink);
                done = true;
            };
            runner = doer.Runner();
            Click(1, 2, "xYGBYG", "YGBGRB", "Bd@YRG", "GYRBGR", "RBRGRY");
            float over = TimeOf(2, 2, PieceAct.Die), recolored = TimeOf(0, 4, PieceAct.Recolor);
            if (all) Assert.GreaterOrEqual(recolored, over);
            else Assert.AreEqual(TimeOf(1, 2, PieceAct.Hit), recolored, Frame * 1.5f);
        }

        /// <summary>
        /// 三处随便怎么选，随便玩：播完都和局面一样，每一件都说得清在等什么，掉的时候谁也不撞上谁。
        /// 都不选的，别的测试已经玩过很多局。
        /// </summary>
        /// <param name="ways">哪几处等，一位一处。</param>
        [Test]
        public void Any_way_of_waiting_ends_up_like_the_board([NUnit.Framework.Range(1, 7)] int ways)
        {
            var (falls, rounds, others) = ((ways & 1) != 0, (ways & 2) != 0, (ways & 4) != 0);
            WaitForAll(falls, rounds, others);
            FallAnyhow(30, 33, Frame, middle: false);
            FallAnyhow(34, 36, Frame, middle: true);
            tweak = null;

            views = views.Select((view, i) => i < content.Pieces.Count ? view : Dressed(pieces[i])).ToList();
            var timing = new BoardTiming();
            Set(timing, falls, rounds, others);
            player = new BoardPlayer(root, Cell, Ground, Color.white, Color.white, timing, views, preparedFx: 0);
            Observe(player);
            for (ulong seed = 40; seed <= 43; seed++)
            {
                var picker = new Rng(seed);
                var state = runner.NewGame(Mixture(ref picker), seed);
                player.Show(state);
                while (RandomPlayer.TryStep(runner, state, ref picker, out _, out var result))
                {
                    string text = "第 " + seed + " 局第 " + state.StepCount + " 步\n" + string.Join("\n", result.Events);
                    try { player.Play(result.Events); for (float left = 60f; player.Busy && left > 0f; left -= Frame) player.Advance(Frame); }
                    catch (Exception e) { throw new Exception(text, e); }
                    Assert.IsFalse(player.Busy, text);
                    CheckPlan(Frame, text);
                    var played = Looks(state).Concat(GroundShown()).ToList();
                    player.Show(state);
                    CollectionAssert.AreEqual(Looks(state).Concat(GroundShown()), played, text);
                }
            }
        }
    }
}
