using System.Linq;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Client;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.SceneManagement;

namespace Match3.Tests.EditMode
{
    /// <summary>5 列 4 行的预览棋盘，本棋子是水果，一开始在最下面一行中间（第 17 格）。</summary>
    public class PreviewStageTests
    {
        const int Focus = 17, Above = 12, Right = 18;
        const float Frame = 1f / 60f;

        PieceAsset fruit;
        PreviewStage stage;
        int objects;

        [SetUp]
        public void SetUp()
        {
            objects = SceneManager.GetActiveScene().rootCount;
            fruit = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("fruit"));
            stage = new PreviewStage(fruit, 5, 4, new BoardTiming());
        }

        [TearDown]
        public void TearDown()
        {
            stage.Dispose();
            Assert.AreEqual(objects, SceneManager.GetActiveScene().rootCount, "预览在打开的场景里留下了东西");
        }

        PreviewMove Fruit(int cell, Colors color = Colors.Blue) => PreviewMove.Place(fruit, cell, color);

        /// <summary>演一遍，再来回拖几次，回到同一刻看到的要一样。</summary>
        PreviewTimeline Show(PreviewMove gesture, params PreviewMove[] done)
        {
            stage.Show(done, gesture);
            var timeline = stage.Timeline;
            Assert.IsTrue(timeline.Own.Concat(timeline.Others).SelectMany(row => row.Spans).All(span => span.Seconds >= 0f && span.End <= timeline.Length + 0.001f));
            stage.Seek(timeline.Length * 0.5f);
            var half = stage.Others.ToArray();
            foreach (float part in new[] { 0.1f, 1f, 0f, 0.5f }) stage.Seek(timeline.Length * part);
            CollectionAssert.AreEqual(half, stage.Others.ToArray());
            return timeline;
        }

        static string[] Names(System.Collections.Generic.IEnumerable<PreviewTimeline.Row> rows) => rows.Select(row => row.Name).ToArray();
        static string[] Spans(PreviewTimeline.Row row) => row.Spans.Select(span => span.Name).ToArray();

        [Test]
        public void A_dropped_piece_falls_onto_the_focused_one_and_is_only_a_reference()
        {
            Assert.AreEqual(Above, stage.LandingOf(new PreviewMove[0], fruit, 2));
            Assert.AreEqual(-1, stage.LandingOf(new PreviewMove[0], fruit, Focus));
            var timeline = Show(Fruit(2));
            Assert.IsEmpty(timeline.Own);
            CollectionAssert.AreEqual(new[] { "新放的棋子" }, Names(timeline.Others));
            CollectionAssert.AreEqual(new[] { "下落", "落地" }, Spans(timeline.Others[0]));
        }

        [Test]
        public void Destroying_the_focused_piece_holds_the_cell_before_the_one_above_falls()
        {
            var timeline = Show(PreviewMove.Destroy(Focus), Fruit(Above));
            CollectionAssert.AreEqual(new[] { "死亡特效" }, Names(timeline.Own));
            CollectionAssert.AreEqual(new[] { "上面的棋子" }, Names(timeline.Others));
            Assert.AreEqual(0f, timeline.DiedAt);
            Assert.Greater(timeline.HoldSeconds, 0f);
            Assert.AreEqual(timeline.HoldSeconds, timeline.Others[0].Spans[0].Start, Frame);
            Assert.IsFalse(stage.FocusAlive);
            stage.Seek(timeline.HoldSeconds * 0.5f);
            Assert.AreEqual(Focus, stage.HeldCell);
            stage.Seek(timeline.Length);
            Assert.AreEqual(-1, stage.HeldCell);
        }

        [Test]
        public void A_swap_without_a_line_goes_there_and_back()
        {
            var timeline = Show(PreviewMove.Swap(Focus, Right), Fruit(Right));
            CollectionAssert.AreEqual(new[] { "移动", "交换动画" }, Names(timeline.Own));
            Assert.IsTrue(timeline.Own.All(row => row.Spans.Count == 2));
            CollectionAssert.AreEqual(new[] { "右边的棋子" }, Names(timeline.Others));
            StringAssert.StartsWith("本棋子往右换", timeline.Title);
        }

        [Test]
        public void Dragging_to_an_empty_cell_shows_that_it_cannot_move()
        {
            var timeline = Show(PreviewMove.Swap(Focus, Right));
            CollectionAssert.AreEqual(new[] { "换不动动画" }, Names(timeline.Own));
            Assert.IsEmpty(timeline.Others);
        }

        /// <summary>把上面的红色换下来，和本棋子、左边的连成一行：本棋子跟着一起死。</summary>
        [Test]
        public void A_swap_that_makes_a_line_kills_the_focused_piece()
        {
            var timeline = Show(PreviewMove.Swap(Right - 5, Right), Fruit(Right), Fruit(Right - 5, Colors.Red), Fruit(Focus - 1, Colors.Red));
            Assert.Greater(timeline.DiedAt, 0f);
            CollectionAssert.Contains(Names(timeline.Own), "死亡特效");
            Assert.AreEqual(3, timeline.Others.Count);
        }

        [Test]
        public void The_next_piece_of_the_same_kind_takes_over_after_the_focused_one_is_gone()
        {
            var timeline = Show(Fruit(2), PreviewMove.Destroy(Focus));
            CollectionAssert.AreEqual(new[] { "落下", "下落动画", "落地动画" }, Names(timeline.Own));
            Assert.IsTrue(stage.FocusAlive);
        }

        [Test]
        public void Painting_changes_the_color_without_playing_anything()
        {
            stage.Show(new[] { PreviewMove.Paint(Focus, Colors.Green) }, null);
            Assert.AreEqual(0f, stage.Timeline.Length);
            var state = stage.Replay(new[] { PreviewMove.Paint(Focus, Colors.Green) }).State;
            Assert.AreEqual(Colors.Green, state.World.Get<PieceColor>(state.Board.Top(Focus)).Value);
        }
    }
}
