using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    /// <summary>洗牌：前面的都演完了，再一起滑到新的格子。</summary>
    public partial class BoardPlayerTests
    {
        /// <summary>换一下消掉三个红的，剩下的走不了。左下两格铺着传送，它只在自己送的时候动。</summary>
        [Test]
        public void A_shuffle_slides_everything_at_once([Values] bool all)
        {
            WaitForAll(all, all, all);
            rules = content.Rules;
            Say('>', "belt", With("开局朝向", Directions.Right));
            var slid = new System.Collections.Generic.List<(float Time, float Seconds)>();
            player.Shuffling += seconds => slid.Add((now, seconds));
            var config = Laid(new[] { "RRBR...", "YBGYBGY" }, ground: new[] { ".......", ">>....." });
            for (ulong seed = 1; seed <= 5; seed++)
            {
                falling = runner.NewGame(config, seed);
                player.Show(falling);
                Meet();
                var events = runner.Step(falling, PlayerInput.Swap(2, 3)).Events;
                var moves = events.SkipWhile(e => e.Kind != EventKind.Shuffled).Where(e => e.Kind == EventKind.Moved).ToList();
                Assert.Greater(moves.Count, 2);
                Assert.AreEqual(1, events.Count(e => e.Kind == EventKind.Shuffled));
                Assert.IsFalse(events.SkipWhile(e => e.Kind != EventKind.Shuffled).Any(e => e.Kind == EventKind.Died), "这几盘洗完没有正好连上的");
                Watch(events, Frame);

                var slides = this.all.Where(one => one.Act == PieceAct.Shuffle).ToList();
                CollectionAssert.AreEquivalent(moves.Select(e => ViewOf(e.Entity)), slides.Select(one => one.Piece));
                Assert.AreEqual(1, slides.Select(one => (one.Time, one.Seconds)).Distinct().Count(), "同时动身，一样久");
                var (start, seconds) = (slides[0].Time, slides[0].Seconds);
                Assert.AreEqual(Timing.Shuffle, seconds);
                CollectionAssert.AreEqual(new[] { (start, seconds) }, slid, "说一声开始洗牌了，只说一次");
                slid.Clear();
                Assert.IsTrue(this.all.Where(one => one.Act != PieceAct.Shuffle).All(one => one.Time + one.Seconds <= start + Frame), "前面的都演完了");
                Assert.AreEqual(2, this.all.Count(one => one.Act == PieceAct.Move), "传送只送了它自己的那一次");

                // 走的是直线，正好一半的时候在正中间。
                var middle = frames.OrderBy(frame => Mathf.Abs(frame.Time - start - seconds / 2f)).First();
                foreach (var e in moves)
                {
                    var center = new Vector2(e.From % 7 + e.To % 7, e.From / 7 + e.To / 7) / 2f;
                    Assert.Less((middle.At[e.Entity] - center).magnitude, 0.2f);
                    Assert.AreEqual(new Vector2(e.To % 7, e.To / 7), frames.Last().At[e.Entity]);
                }
            }
        }
    }
}
