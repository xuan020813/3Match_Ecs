using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Authoring.Editor;
using Match3.Client;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    /// <summary>动画监视：记下来的理由要和真的播放对得上，看的人不能影响播放。</summary>
    public partial class BoardPlayerTests
    {
        PlannedStep planned;
        readonly List<(Entity Entity, PieceAct Act, float Time)> shown = new List<(Entity, PieceAct, float)>();

        void Observe(BoardPlayer one)
        {
            one.Planned += step => { planned = step; shown.Clear(); };
            one.Acted += (piece, act, _) => shown.Add((one.OwnerOf(piece), act, one.Time));
        }

        /// <summary>每一件都正好在它等的最晚那一样到了的时候开演；演出来的，都是排好的，时间也一样。还在路上的，谁也不碰它。</summary>
        void CheckPlan(float frame, string text)
        {
            const float Near = 0.002f;
            var before = new HashSet<PlannedAct>();   // 等的总是先排好的，所以理由不会绕圈
            foreach (var act in planned.Acts)
            {
                string who = act.Who.Piece?.Id + " " + act.Act + " " + act.At + "\n" + text;
                Assert.AreEqual(act.Waits.Count == 0 ? planned.Began : act.Waits.Max(wait => wait.Until), act.At, Near, who);
                foreach (var wait in act.Waits)
                {
                    Assert.AreNotEqual(WaitKind.None, wait.Kind, who);
                    Assert.IsTrue(before.Contains(wait.By), who);
                    Assert.LessOrEqual(wait.By.At, act.At + Near, who);
                }
                before.Add(act);
            }
            foreach (var own in planned.Acts.Where(act => !act.Who.Entity.IsNone).GroupBy(act => act.Who.Entity))
                foreach (var way in own.Where(act => act.Act == PieceAct.Drop || act.Act == PieceAct.Move || act.Act == PieceAct.Release))
                    foreach (var other in own)
                        Assert.IsFalse(other.At > way.At + Near && other.At < way.At + way.Seconds - Near, way.Who.Piece.Id + " " + way.Act + " " + way.At + " 还没有到，就 " + other.Act + " " + other.At + "\n" + text);
            var left = planned.Acts.Where(act => !act.Who.Entity.IsNone).ToList();   // 长草、道具敲下去，没有哪一颗在演
            foreach (var (entity, act, time) in shown)
            {
                int at = left.FindIndex(one => one.Act == act && one.Who.Entity == entity);
                if (at < 0 && (act == PieceAct.Land || act == PieceAct.Appear)) continue;   // 跟着别的一起来的，没有另外排
                Assert.GreaterOrEqual(at, 0, "没有排过：" + act + " " + time + "\n" + text);
                Assert.That(time - left[at].At, Is.InRange(-Near, frame + Near), act + "\n" + text);
                left.RemoveAt(at);
            }
            CollectionAssert.IsEmpty(left.Select(one => one.Who.Piece.Id + " " + one.Act + " " + one.At), "排了没有演\n" + text);
        }

        /// <summary>有没有人看，播出来的一模一样。</summary>
        [Test]
        public void Watching_does_not_change_what_is_played()
        {
            views = views.Select((view, i) => i < content.Pieces.Count ? view : Dressed(pieces[i])).ToList();
            var watched = Logged("Watched");
            var alone = Logged("Alone");
            watched.Player.Planned += _ => { };
            for (ulong seed = 101; seed <= 103; seed++)
            {
                var picker = new Rng(seed);
                var state = runner.NewGame(Mixture(ref picker), seed);
                watched.Player.Show(state);
                alone.Player.Show(state);
                while (RandomPlayer.TryStep(runner, state, ref picker, out _, out var result))
                    foreach (var (one, log) in new[] { watched, alone })
                    {
                        log.Clear();
                        PlayOut(one, result.Events);
                        if (one == alone.Player) CollectionAssert.AreEqual(alone.Log, watched.Log);
                    }
            }
        }

        /// <summary>另外摆一个盘面，把演出来的每一件都记下来。</summary>
        (BoardPlayer Player, List<string> Log) Logged(string name)
        {
            var board = new GameObject(name).transform;
            board.SetParent(root, false);
            var one = new BoardPlayer(board, Cell, Ground, Color.white, Color.white, new BoardTiming(), views, preparedFx: 0);
            var log = new List<string>();
            one.Acted += (piece, act, seconds) => log.Add(one.Time + " " + act + " " + seconds + " " + piece.name + " " + piece.transform.localPosition);
            return (one, log);
        }

        static void PlayOut(BoardPlayer one, IReadOnlyList<GameEvent> events)
        {
            one.Play(events);
            for (float left = 60f; one.Busy && left > 0f; left -= Frame) one.Advance(Frame);
        }

        /// <summary>开着收集活动，只是多几条事件，什么棋子都有的盘面也播得一模一样。</summary>
        [Test]
        public void Counting_for_an_activity_does_not_change_what_is_played()
        {
            views = views.Select((view, i) => i < content.Pieces.Count ? view : Dressed(pieces[i])).ToList();
            var plain = Logged("Plain");
            var counting = Logged("Counting");
            int told = 0;
            for (ulong seed = 101; seed <= 106; seed++)
            {
                var picker = new Rng(seed);
                var config = Mixture(ref picker, easy: seed % 2 == 0);
                var same = picker;
                GameState state = runner.NewGame(config, seed), other = runner.NewGame(config.WithActivity(ActivityTarget.RedFruit, ActivityTarget.Drone), seed);
                plain.Player.Show(state);
                counting.Player.Show(other);
                while (RandomPlayer.TryStep(runner, state, ref picker, out _, out var result))
                {
                    Assert.IsTrue(RandomPlayer.TryStep(runner, other, ref same, out _, out var counted));
                    plain.Log.Clear();
                    counting.Log.Clear();
                    PlayOut(plain.Player, result.Events);
                    PlayOut(counting.Player, counted.Events);
                    CollectionAssert.AreEqual(plain.Log, counting.Log, "第 " + seed + " 局\n" + string.Join("\n", counted.Events));
                    told += counted.Events.Count(e => e.Kind == EventKind.Tallied);
                }
            }
            Assert.Greater(told, 0);
        }

        static string Said(RecordedStep step, IEnumerable<PlannedAct> acts) => string.Join(" → ", acts.Select(act => step.NameOf(act.Who) + RecordedStep.NameOf(act.Act, act.Who)));

        /// <summary>点无人机，它飞去打中远处的箱子：箱子的来龙去脉就是这几件。炸到的彩球在射，和它不相干。</summary>
        /// <param name="all">下落等全部打完。</param>
        [Test]
        public void A_chain_tells_what_led_to_an_act([Values] bool all)
        {
            WaitForAll(falls: all);
            var recorder = new StepRecorder();
            recorder.Follow(player);
            Click(1, 2, new int[0], new[]
            {
                "xYGBYG",
                "YGBGRB",
                "Bd@YRG",
                "GYRBGR",
                "RBRGRY",
            }, recorder.Tick);
            var step = recorder.Steps.Single();
            Assert.AreEqual("点 无人机（2,3）", step.Title);
            Assert.IsTrue(step.Finished);
            Assert.IsTrue(step.Clips.All(clip => clip.Played));
            var hurt = step.Clips.Single(clip => clip.Who.Piece.Id == "box" && clip.Act == PieceAct.Hurt);
            Assert.AreEqual(TimeOf(0, 0, PieceAct.Hurt), hurt.Start, Frame * 1.5f);
            var chain = RecordedStep.Before(hurt.Plan);
            Assert.AreEqual("无人机（2,3）爆炸 → 无人机（2,3）飞行 → 无人机（2,3）命中 → 箱子（1,1）挨打", Said(step, chain));
            CollectionAssert.IsSubsetOf(chain, step.After(chain[0]));
            var shoot = step.Clips.Single(clip => clip.Act == PieceAct.Shoot);
            CollectionAssert.DoesNotContain(step.After(chain[1]), shoot.Plan);
            CollectionAssert.Contains(step.After(chain[0]), shoot.Plan);

            var fall = step.Clips.Where(clip => clip.Act == PieceAct.Drop).OrderBy(clip => clip.Start).First();
            var held = fall.Plan.Held.Value;
            if (!all)   // 最先掉的，等的是下面被十字炸掉的水果
            {
                Assert.AreEqual((WaitKind.Cell, "fruit", PieceAct.Die), (held.Kind, held.By.Who.Piece.Id, held.By.Act.Value));
                Assert.AreEqual(fall.Who.Cell % 6, held.By.Who.Cell % 6, "同一列的");
                CollectionAssert.Contains(step.After(chain[0]), fall.Plan);
                return;
            }
            // 等的是最后演完的那一件：彩球射完。
            Assert.AreEqual((WaitKind.Rest, "rainbow"), (held.Kind, held.By.Who.Piece.Id));
            CollectionAssert.DoesNotContain(step.After(chain[0]), fall.Plan, "等前面都演完的，不算是被它引起的");
        }

        /// <summary>一起下落的合成一行，一起被消掉的也是；合起来的和点开的，加起来正好是全部。</summary>
        [Test]
        public void Alike_acts_share_a_row()
        {
            var sandbox = Set(Laid(new[] { "GYBYG", "YBYBY", "RRBRG", "GYRYB" }));
            var recorder = new StepRecorder();
            recorder.Follow(player);
            var result = sandbox.Swap(12, 17);
            Assert.IsTrue(result.Legal);
            Watch(result.Events, Frame);
            var step = recorder.Steps.Single();
            Assert.AreEqual("交换 蓝水果（3,3） ↔ 红水果（3,4）", step.Title);
            var rows = StepRow.Of(step, _ => true);
            var names = rows.Select(row => row.Name).ToList();
            CollectionAssert.Contains(names, "下落 6 颗");
            CollectionAssert.Contains(names, "红水果 3 颗");
            Assert.AreEqual(3, rows.Single(row => row.Name == "红水果 3 颗").Members.Count);
            Assert.AreEqual(rows.Where(row => !row.Falls).Max(row => row.Clips[0].Start), rows.Last(row => !row.Falls).Clips[0].Start);
            CollectionAssert.AreEquivalent(step.Clips, rows.SelectMany(row => row.Clips));
            var swapped = step.Clips.First(clip => clip.Act == PieceAct.Swap);
            Assert.IsTrue(StepRow.Of(step, clip => clip.Who.Entity == swapped.Who.Entity).All(row => row.Members.Count == 0));
        }

        /// <summary>什么棋子都有的盘面随便玩：每一件都记到了，行里不多也不少，链条前后对得上。</summary>
        [Test]
        public void Every_act_is_recorded_once()
        {
            views = views.Select((view, i) => i < content.Pieces.Count ? view : Dressed(pieces[i])).ToList();
            player = new BoardPlayer(root, Cell, Ground, Color.white, Color.white, new BoardTiming(), views, preparedFx: 0);
            var recorder = new StepRecorder();
            recorder.Follow(player);
            for (ulong seed = 201; seed <= 204; seed++)
            {
                var picker = new Rng(seed);
                var state = runner.NewGame(Mixture(ref picker), seed);
                player.Show(state);
                int count = 0;
                while (RandomPlayer.TryStep(runner, state, ref picker, out _, out var result))
                {
                    string text = "第 " + seed + " 局第 " + state.StepCount + " 步";
                    player.Play(result.Events);
                    Assert.AreEqual(Mathf.Min(++count, StepRecorder.Kept), recorder.Steps.Count, "换了一局要从头记\n" + text);
                    var step = recorder.Steps.Last();
                    for (float left = 60f; player.Busy && left > 0f; left -= Frame)
                    {
                        recorder.Tick();
                        player.Advance(Frame);
                    }
                    recorder.Tick();
                    Assert.IsTrue(step.Finished, text);
                    Assert.AreEqual(state.StepCount, step.Plan.Number);
                    Assert.IsNotEmpty(step.Title, text);
                    CollectionAssert.IsEmpty(step.Clips.Where(clip => !clip.Played).Select(clip => clip.Who.Piece.Id + " " + clip.Act), text);
                    var rows = StepRow.Of(step, _ => true);
                    CollectionAssert.AreEquivalent(step.Clips, rows.SelectMany(row => row.Clips), text);
                    foreach (var row in rows.Where(row => row.Members.Count > 0)) CollectionAssert.AreEquivalent(row.Clips, row.Members.SelectMany(member => member.Clips), text);
                    foreach (var act in step.Plan.Acts.Where((_, i) => i % 7 == 0))
                        foreach (var later in step.After(act)) CollectionAssert.Contains(RecordedStep.Before(later), act, text);
                }
            }
        }

        /// <summary>没走成的也记，写明是怎么回事。只留最近五十步；不盯了就不记。</summary>
        [Test]
        public void Only_the_latest_steps_are_kept()
        {
            Set(Laid(new[] { "RYG", "YGR", "#RY" }));
            var recorder = new StepRecorder();
            recorder.Follow(player);
            player.PlaySwapBack(0, 1);
            Finish();
            var back = recorder.Steps.Single();
            Assert.AreEqual("交换 红水果（1,1） ↔ 黄水果（2,1），没有效果，换回来", back.Title);
            Assert.AreEqual(4, back.Clips.Count(clip => clip.Act == PieceAct.Swap && clip.Played));
            Assert.AreEqual(new BoardTiming().Swap, back.Clips.Max(clip => clip.Start), 0.001f);
            player.PlayBlocked(6, 7);
            Assert.AreEqual("石头（1,3）换不动", recorder.Steps.Last().Title);
            for (int i = 0; i < StepRecorder.Kept + 3; i++) player.PlayBlocked(6, 7);
            Assert.AreEqual(StepRecorder.Kept, recorder.Steps.Count);
            CollectionAssert.DoesNotContain(recorder.Steps, back);
            var last = recorder.Steps.Last();
            recorder.Follow(null);
            player.PlaySwapBack(0, 1);
            Assert.AreSame(last, recorder.Steps.Last());

            void Finish()
            {
                for (float left = 5f; player.Busy && left > 0f; left -= Frame)
                {
                    recorder.Tick();
                    player.Advance(Frame);
                }
                recorder.Tick();
            }
        }
    }
}
