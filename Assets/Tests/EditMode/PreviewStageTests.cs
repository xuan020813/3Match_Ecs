using System.Collections.Generic;
using System.Linq;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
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

        static string[] Names(IEnumerable<PreviewTimeline.Row> rows) => rows.Select(row => row.Name).ToArray();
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

        /// <summary>打一次伤害：吃的扣血，死了和平常一样播；不吃的什么也不播，标题说明原因。</summary>
        [Test]
        public void Hitting_with_one_kind_of_damage_says_what_happened()
        {
            var timeline = Show(PreviewMove.Hit(Focus, DamageKinds.Explosion), Fruit(Right));
            Assert.AreEqual("点击本棋子：受到 1 点爆炸伤害，血量 1 → 0", timeline.Title);
            CollectionAssert.AreEqual(new[] { "死亡特效" }, Names(timeline.Own));
            Assert.IsEmpty(timeline.Others);
            Assert.IsFalse(stage.FocusAlive);

            timeline = Show(PreviewMove.Hit(Focus, DamageKinds.Splash));
            Assert.AreEqual("点击本棋子：不吃溅射伤害，没有反应", timeline.Title);
            Assert.AreEqual(0f, timeline.Length);
            Assert.IsTrue(stage.FocusAlive);

            // 不扣血的，不能写成少了一点血。
            var stone = Object.Instantiate(fruit);
            var data = new SerializedObject(stone);
            data.FindProperty("cards").GetArrayElementAtIndex(stone.Cards.ToList().FindIndex(card => card is HealthCard)).FindPropertyRelative("value.KeepsHealth").intValue = (int)YesNo.Yes;
            data.ApplyModifiedPropertiesWithoutUndo();
            stage.Dispose();
            stage = new PreviewStage(stone, 5, 4, new BoardTiming(), alone: true);
            Assert.AreEqual("点击本棋子：受到 1 点爆炸伤害，不扣血", Show(PreviewMove.Hit(Focus, DamageKinds.Explosion)).Title);
            Assert.IsTrue(stage.FocusAlive);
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

        /// <summary>右边的红色换进来凑成田字：四个滑到一起，原地变成无人机。</summary>
        [Test]
        public void Four_in_a_square_slide_together_and_become_a_drone()
        {
            var timeline = Show(PreviewMove.Swap(14, 13), Fruit(Right, Colors.Red), Fruit(19), Fruit(Above, Colors.Red), Fruit(13, Colors.Green), Fruit(14, Colors.Red));
            CollectionAssert.AreEqual(new[] { "滑去合成" }, Names(timeline.Own));
            Assert.AreEqual(3, timeline.Others.Count(row => Spans(row).Contains("合成")));
            var made = timeline.Others.Single(row => row.Name == "新放的棋子").Spans[0];
            Assert.AreEqual("上场", made.Name);
            Assert.AreEqual(timeline.Own[0].Spans[0].End, made.Start, Frame);
            Assert.IsFalse(stage.FocusAlive);
        }

        /// <summary>两个炸弹组合：拖的那个移过去，盖在对方上面；对方一直不动。到位以后两个一起不见，新的马上出现。</summary>
        [Test]
        public void Combining_moves_only_the_dragged_piece()
        {
            stage.Dispose();
            var bomb = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("bomb"));
            var earlier = Resources.FindObjectsOfTypeAll<PieceView>();
            stage = new PreviewStage(bomb, 5, 4, new BoardTiming());
            var timeline = Show(PreviewMove.Swap(Focus, Right), PreviewMove.Place(bomb, Right, default));
            CollectionAssert.AreEqual(new[] { "移动", "交换动画" }, Names(timeline.Own));
            float arrival = timeline.Own[0].Spans.Single().End;
            Assert.AreEqual(arrival, timeline.Others.Single(row => row.Name == "新放的棋子").Spans[0].Start, Frame);

            foreach (float part in new[] { 0.3f, 0.7f })
            {
                stage.Seek(arrival * part);
                var both = Resources.FindObjectsOfTypeAll<PieceView>().Except(earlier).Where(piece => piece.gameObject.activeInHierarchy).OrderBy(piece => piece.transform.localPosition.x).ToArray();
                Assert.AreEqual(2, both.Length);
                Assert.That(both[0].transform.localPosition.x, Is.GreaterThan(2f).And.LessThan(3f));
                Assert.AreEqual(new Vector3(3f, -3f, 0f), both[1].transform.localPosition);
                CollectionAssert.AreEqual(new[] { true, false }, both.Select(piece => piece.TryGetComponent(out SortingGroup raised) && raised.enabled));
            }
        }

        /// <summary>试道具：第一行是它自己的特效，敲到以后棋盘上才有动静；用不了的说清楚，什么也不演。</summary>
        [Test]
        public void Trying_a_booster_shows_what_it_causes_after_it_lands()
        {
            stage.Dispose();
            var hammer = AssetDatabase.LoadAssetAtPath<BoosterAsset>(BoosterAsset.Folder + "/star-hammer.asset");
            stage = new PreviewStage(hammer, new BoardTiming());
            var timeline = Show(PreviewMove.Use(12));
            Assert.AreEqual("星锤 → （3,3）", timeline.Title);
            Assert.AreEqual(hammer.HitAt, timeline.HitAt);
            var fx = timeline.Own.Single();
            Assert.AreEqual(("星锤 特效", 0f), (fx.Name, fx.Spans.Single().Start));
            CollectionAssert.AreEquivalent(new[] { "水果 死亡", "炸弹 爆炸" }, Names(timeline.Others), "同一列的炸弹把上面三排都炸没了，没有要掉的");
            Assert.AreEqual(hammer.HitAt, timeline.Others.SelectMany(row => row.Spans).Min(span => span.Start), Frame);

            var hits = new List<BoosterHit>();
            stage.Look(new PreviewMove[0], PreviewMove.Use(12), hits);
            Assert.AreEqual(9, hits.Count(hit => !hit.Passing));

            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<BoosterAsset>(BoosterAsset.Folder + "/hammer.asset"), new BoardTiming());
            timeline = Show(PreviewMove.Use(22));
            CollectionAssert.AreEqual(new[] { "水果 死亡", "下落" }, Names(timeline.Others));

            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<BoosterAsset>(BoosterAsset.Folder + "/rainbow.asset"), new BoardTiming());
            Assert.IsFalse(stage.CanPick(new PreviewMove[0], 15), "盖着冰");
            timeline = Show(PreviewMove.Use(15));
            Assert.AreEqual(("彩虹：这一格用不了", 0f), (timeline.Title, timeline.Length));
        }

        /// <summary>点无人机：先炸十字，再飞出去，落地才打到最远的那一个。</summary>
        [Test]
        public void A_drone_blows_up_flies_and_then_hits()
        {
            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("drone")), 5, 4, new BoardTiming());
            var timeline = Show(PreviewMove.Destroy(Focus), Fruit(Right), Fruit(15));
            CollectionAssert.AreEqual(new[] { "死亡特效", "飞行特效", "命中特效" }, Names(timeline.Own));
            var flight = timeline.Own[1].Spans.Single();
            Assert.Greater(flight.Start, 0f);
            Assert.Greater(flight.Seconds, 0.1f);
            Assert.AreEqual(flight.End, timeline.Own[2].Spans.Single().Start, Frame);
            var far = timeline.Others.Single(row => row.Name == "左2的棋子");
            Assert.GreaterOrEqual(far.Spans.Single().Start, flight.End - Frame);
            stage.Seek(timeline.Length);
            Assert.IsEmpty(stage.Others);
        }

        /// <summary>炸弹+炸弹：先演完前摇才爆炸，周围的离得越远死得越晚。</summary>
        [Test]
        public void A_double_bomb_winds_up_and_then_blows_up_outwards()
        {
            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("bomb-bomb")), 5, 4, new BoardTiming());
            var timeline = Show(PreviewMove.Destroy(Focus), Fruit(Right), Fruit(15));
            CollectionAssert.AreEqual(new[] { "前摇特效", "死亡特效" }, Names(timeline.Own));
            var windUp = timeline.Own[0].Spans.Single();
            Assert.AreEqual(windUp.End, timeline.DiedAt, Frame);
            float spread = new BoardTiming().Spread;
            Assert.AreEqual(timeline.DiedAt + spread, StartOf("右边的棋子"), Frame * 1.5f);
            Assert.AreEqual(timeline.DiedAt + spread * 2f, StartOf("左2的棋子"), Frame * 1.5f);
            stage.Seek(timeline.Length);
            Assert.IsEmpty(stage.Others);

            float StartOf(string name) => timeline.Others.Single(row => row.Name == name).Spans.Single().Start;
        }

        /// <summary>火箭从中间往两头打，竖着的不碰左右的。换横竖不演什么，只是换了方向。</summary>
        [Test]
        public void A_rocket_flies_along_the_direction_it_was_turned_to()
        {
            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("rocket")), 5, 4, new BoardTiming());
            float spread = new BoardTiming().Spread;
            var lying = Show(PreviewMove.Destroy(Focus), Fruit(Right), Fruit(15), Fruit(Above), PreviewMove.Change(Focus, Axes.Horizontal));
            CollectionAssert.AreEqual(new[] { "死亡特效" }, Names(lying.Own));
            Assert.AreEqual(lying.DiedAt + spread, StartOf(lying, "右边的棋子"), Frame * 1.5f);
            Assert.AreEqual(lying.DiedAt + spread * 2f, StartOf(lying, "左2的棋子"), Frame * 1.5f);
            stage.Seek(lying.Length);
            Assert.AreEqual(1, stage.Others.Count(), "上面那个只是掉下来");

            var upright = Show(PreviewMove.Destroy(Focus), Fruit(Right), Fruit(15), Fruit(Above), PreviewMove.Change(Focus, Axes.Vertical));
            Assert.AreEqual(upright.DiedAt + spread, StartOf(upright, "上面的棋子"), Frame * 1.5f);
            stage.Seek(upright.Length);
            Assert.AreEqual(2, stage.Others.Count());

            float StartOf(PreviewTimeline timeline, string name) => timeline.Others.Single(row => row.Name == name).Spans.Single(span => span.Name == "死亡").Start;
        }

        /// <summary>彩球一根一根射，射中的亮着等，射完再和它一起死。没射到的只是掉下来。</summary>
        [Test]
        public void A_ball_shoots_one_by_one_and_then_everything_dies_together()
        {
            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("rainbow")), 5, 4, new BoardTiming());
            var timeline = Show(PreviewMove.Destroy(Focus), Fruit(Right), Fruit(15), Fruit(16, Colors.Red), Fruit(Above));
            CollectionAssert.AreEqual(new[] { "发射动画", "光线", "收尾特效" }, Names(timeline.Own));
            var rays = timeline.Own[1].Spans;
            Assert.AreEqual(3, rays.Count);
            Assert.Greater(rays[1].Start, rays[0].Start + 0.05f);
            Assert.Greater(rays[2].Start, rays[1].Start + 0.05f);

            var struck = timeline.Others.Where(row => Spans(row).Contains("亮着等")).ToArray();
            CollectionAssert.AreEquivalent(new[] { "右边的棋子", "左2的棋子", "上面的棋子" }, Names(struck));
            Assert.AreEqual(3, struck.Select(row => row.Spans[0].Start).Distinct().Count());
            foreach (var row in struck)
            {
                Assert.AreEqual(timeline.DiedAt, row.Spans[0].End, Frame * 1.5f);
                Assert.AreEqual(timeline.DiedAt, row.Spans.Single(span => span.Name == "死亡").Start, Frame * 1.5f);
            }
            stage.Seek(timeline.Length);
            Assert.AreEqual(1, stage.Others.Count(), "左边那个红的不是这种颜色");
        }

        /// <summary>超级彩球：最多的两种颜色一起选中，一起死；第三种留着。</summary>
        [Test]
        public void A_super_ball_strikes_two_colors()
        {
            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("super-rainbow")), 5, 4, new BoardTiming());
            var timeline = Show(PreviewMove.Destroy(Focus), Fruit(Right), Fruit(15), Fruit(16, Colors.Red), Fruit(Above, Colors.Red), Fruit(19, Colors.Green));
            Assert.AreEqual(4, timeline.Own.Single(row => row.Name == "光线").Spans.Count);
            var struck = timeline.Others.Where(row => Spans(row).Contains("亮着等")).ToArray();
            Assert.AreEqual(4, struck.Length);
            Assert.IsTrue(struck.All(row => Mathf.Abs(row.Spans.Single(span => span.Name == "死亡").Start - timeline.DiedAt) < Frame * 1.5f));
            stage.Seek(timeline.Length);
            Assert.AreEqual(1, stage.Others.Count());
        }

        /// <summary>全盘炸两遍：炸完一遍，等够间隔，再炸一遍；上面的等两遍都炸完才掉。</summary>
        [Test]
        public void A_double_blast_waits_and_blows_up_again()
        {
            stage.Dispose();
            var piece = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("super-rainbow-rainbow"));
            stage = new PreviewStage(piece, 5, 4, new BoardTiming());
            var timeline = Show(PreviewMove.Destroy(Focus), Fruit(Right), Fruit(15));
            CollectionAssert.AreEqual(new[] { "前摇特效", "死亡特效", "间隔特效", "再炸特效" }, Names(timeline.Own));
            var between = timeline.Own[2].Spans.Single();
            Assert.AreEqual(timeline.DiedAt, timeline.Own[1].Spans.Single().Start, Frame * 1.5f);
            Assert.AreEqual(timeline.DiedAt, between.Start, Frame * 1.5f);
            Assert.AreEqual(between.End, timeline.Own[3].Spans.Single().Start, Frame * 1.5f);
            Assert.AreEqual(1.9f, between.Seconds, Frame * 1.5f);
            Assert.IsTrue(timeline.Others.All(row => row.Spans.Single().Start < timeline.DiedAt + 0.5f), "第一遍就都打掉了");
        }

        /// <summary>用不上的那几格，画面卡片里不显示：只炸一遍的没有「每遍间隔」和「间隔特效」，不分横竖的没有「按方向」，没有前摇的不问怎么换成的。</summary>
        [TestCase("bomb", "fxByAxis", "interval", "between", "windUpSideways", "windUpUpright")]
        [TestCase("rocket", "interval", "between", "windUpSideways", "windUpUpright")]
        [TestCase("super-rainbow-rainbow", "fxByAxis")]
        public void The_blast_card_only_asks_for_what_the_piece_can_use(string id, params string[] unused)
        {
            var piece = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(id));
            CollectionAssert.AreEqual(unused, piece.Prefab.GetComponent<ExplosionView>().UnusedBy(piece.ToDef()));
        }

        /// <summary>勾了「开局带有」，五连做出来的就是换过的那一种。</summary>
        [TestCase(null, "rainbow")]
        [TestCase("super_ball", "super-rainbow")]
        public void A_line_of_five_makes_what_the_opening_key_says(string key, string made)
        {
            stage.Dispose();
            stage = new PreviewStage(fruit, 5, 4, new BoardTiming(), key == null ? null : new[] { key });
            var sandbox = stage.Replay(new[]
            {
                PreviewMove.Change(Focus, Colors.Red), Fruit(15), Fruit(16), Fruit(Right), Fruit(19), Fruit(Above), PreviewMove.Swap(Focus, Above),
            });
            Assert.AreEqual(made, stage.PieceAt(sandbox, Focus).name);
        }

        /// <summary>转换为炸弹：射中就变，全部变完才一起炸，自己的格子里也有一个。</summary>
        [Test]
        public void A_converting_ball_changes_each_one_when_it_is_struck()
        {
            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("rainbow-bomb")), 5, 4, new BoardTiming());
            var timeline = Show(PreviewMove.Destroy(Focus), Fruit(Right), Fruit(15), Fruit(16, Colors.Red));
            var made = timeline.Others.Where(row => row.Name == "新放的棋子").ToArray();
            Assert.AreEqual(3, made.Length);
            Assert.AreEqual(2, made.Count(row => Spans(row).Contains("亮着等") && row.Spans[0].Start < timeline.DiedAt - 0.3f));
            Assert.IsTrue(made.All(row => row.Spans.Single(span => span.Name == "死亡").Start >= timeline.DiedAt - Frame));
            stage.Seek(timeline.Length);
            Assert.IsEmpty(stage.Others);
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
            stage.Show(new[] { PreviewMove.Change(Focus, Colors.Green) }, null);
            Assert.AreEqual(0f, stage.Timeline.Length);
            var state = stage.Replay(new[] { PreviewMove.Change(Focus, Colors.Green) }).State;
            Assert.AreEqual(Colors.Green, state.World.Get<PieceColor>(state.Board.Top(Focus)).Value);
        }

        /// <summary>占两格的，转成朝左、朝右就横过来；转过去放不下的，不转。</summary>
        [Test]
        public void A_long_piece_turns_its_cells_too()
        {
            stage.Dispose();
            stage = new PreviewStage(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("anchor-launcher")), 5, 4, new BoardTiming());
            stage.Show(new PreviewMove[0], null);
            Assert.AreEqual(new Rect(2f, 2f, 1f, 2f), stage.FocusArea);
            var right = PreviewMove.Change(Above, Directions.Right);
            stage.Show(new[] { right }, null);
            Assert.AreEqual(new Rect(2f, 2f, 2f, 1f), stage.FocusArea);
            Assert.AreEqual((Right, Right - 10), (stage.LandingOf(new PreviewMove[0], fruit, 3), stage.LandingOf(new[] { right }, fruit, 3)), "横过来就接得住右边这一列的");
            stage.Show(new[] { Fruit(Right), Fruit(Right - 5), right }, null);
            Assert.AreEqual(new Rect(2f, 2f, 1f, 2f), stage.FocusArea);
        }

        /// <summary>无人机是几张图拼的，左边那片螺旋桨也要在。</summary>
        [Test]
        public void A_picture_shows_the_whole_piece_as_on_the_board()
        {
            Assert.IsTrue(IsWarm(PixelOf("fruit", 0.5f, 0.5f)));
            Assert.IsTrue(IsWarm(PixelOf("drone", 0.28f, 0.58f)));
            Assert.IsFalse(IsWarm(PixelOf("drone", 0.1f, 0.1f)), "角上是格子，蓝的");

            bool IsWarm(Color color) => color.r > color.b * 1.5f;
            Color PixelOf(string id, float x, float y)
            {
                var picture = PreviewStage.PictureOf(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(id)), 64);
                Assert.AreEqual((64, 64), (picture.width, picture.height));
                var pixel = picture.GetPixel((int)(x * 64), (int)(y * 64));
                Object.DestroyImmediate(picture);
                return pixel;
            }
        }
    }
}
