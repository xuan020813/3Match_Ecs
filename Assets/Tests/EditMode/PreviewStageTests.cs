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
    public class PreviewStageTests
    {
        static PreviewStage Stage(PreviewMoment moment)
        {
            var fruit = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("fruit"));
            return new PreviewStage(fruit.Prefab.GetComponent<PieceView>(), fruit.ToDef(), new BoardTiming(), moment, PreviewDirection.Right, Colors.Red, Colors.Blue);
        }

        /// <summary>量出来的时间轴要包含水果在这个时刻真正播的东西，并且反复拖动、播完都不出错。</summary>
        [TestCase((int)PreviewMoment.Swap, "移动", "交换动画")]
        [TestCase((int)PreviewMoment.Blocked, "换不动动画")]
        [TestCase((int)PreviewMoment.Fall, "落下", "下落动画", "落地动画")]
        [TestCase((int)PreviewMoment.Die, "死亡特效", "落下", "下落动画", "落地动画")]
        public void The_timeline_lists_what_really_plays(int moment, params string[] expected)
        {
            int objects = SceneManager.GetActiveScene().rootCount;
            using (var stage = Stage((PreviewMoment)moment))
            {
                CollectionAssert.AreEquivalent(expected, stage.Spans.Select(span => span.Label));
                Assert.IsTrue(stage.Spans.All(span => span.Seconds > 0f && span.Start + span.Seconds <= stage.Length + 0.001f));
                foreach (float part in new[] { 0.5f, 0.1f, 1f, 0f }) stage.Seek(stage.Length * part);
            }
            Assert.AreEqual(objects, SceneManager.GetActiveScene().rootCount, "预览在打开的场景里留下了东西");
        }

        [Test]
        public void The_piece_above_waits_until_the_cell_is_free()
        {
            using (var stage = Stage(PreviewMoment.Die))
            {
                Assert.Greater(stage.Held, 0f);
                Assert.AreEqual(stage.Held, stage.Spans.Single(span => span.Label == "落下").Start, 1f / 60f);
            }
        }
    }
}
