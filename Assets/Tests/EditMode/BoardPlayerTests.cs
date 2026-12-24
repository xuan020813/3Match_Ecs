using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Authoring;
using Match3.Client;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Match3.Tests.EditMode
{
    /// <summary>
    /// 谁等谁：一件事只等引起它的，和它要碰的；不相干的同时演。
    /// 盘面用文字摆：大写字母是水果，<c>d</c> 无人机，<c>@</c> 彩球，<c>*</c> 炸弹，<c>x</c> 吃溅射的箱子（只在测试里有）。不补充，水果上面空了也没有新的掉下来。
    /// </summary>
    public class BoardPlayerTests
    {
        const float Frame = 1f / 60f;

        GameConfig content;
        List<PieceDef> pieces;
        List<PieceView> views;
        Scene scene;
        Transform root;
        BoardPlayer player;
        readonly BoardRunner runner = new BoardRunner();

        // 开局时在哪一格的棋子，什么时候做了什么。
        readonly Dictionary<PieceView, Vector2Int> places = new Dictionary<PieceView, Vector2Int>();
        readonly List<(Vector2Int Place, PieceAct Act, float Time)> acts = new List<(Vector2Int, PieceAct, float)>();
        float now;

        [SetUp]
        public void SetUp()
        {
            content = new ContentPack(ContentFiles.FromDirectory("Assets/HotUpdate/Content")).Level("demo");
            var health = new Health { Max = 3, Takes = DamageKinds.Splash | DamageKinds.Explosion };
            pieces = content.Pieces.Append(new PieceDef("box", "箱子", new Blueprint(GameComponents.All.Value(health))))
                .Append(new PieceDef("wide-box", "大箱子", new Blueprint(GameComponents.All.Value(health)), width: 3, height: 2))
                .Append(new PieceDef("snow", "雪", new Blueprint(GameComponents.All.Value(new Health { Max = 2, Takes = DamageKinds.Match | DamageKinds.Explosion })), Layer.Ground))
                .Append(new PieceDef("ice", "冰", new Blueprint(GameComponents.All.Value(new Health { Max = 1, Takes = DamageKinds.Match | DamageKinds.Explosion })), Layer.Cover)).ToList();
            var fallback = AssetDatabase.LoadAssetAtPath<GameObject>(GameAssets.Root + LevelAssets.Fallback);
            views = content.Pieces.Select(piece => AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(piece.Id)).Prefab)
                .Concat(Enumerable.Repeat(fallback, 4)).Select(prefab => prefab.GetComponent<PieceView>()).ToList();
            scene = EditorSceneManager.NewPreviewScene();
            root = new GameObject("Board").transform;
            SceneManager.MoveGameObjectToScene(root.gameObject, scene);
            player = new BoardPlayer(root, AssetDatabase.LoadAssetAtPath<SpriteRenderer>("Assets/Client/Cell.prefab"), Color.white, Color.white, new BoardTiming(), views, preparedFx: 0);
            player.Acted += (piece, act, _) => { if (places.TryGetValue(piece, out var place)) acts.Add((place, act, now)); };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root.gameObject);
            EditorSceneManager.ClosePreviewScene(scene);
        }

        int KindOf(string id) => pieces.FindIndex(piece => piece.Id == id);

        /// <summary>点这一格，一帧一帧播完。</summary>
        void Click(int x, int y, params string[] rows) => Click(x, y, new int[0], rows);

        /// <param name="snow">哪些格子下面铺着雪，血量 2。它们记在 (列, 行 + 100)。</param>
        void Click(int x, int y, int[] snow, string[] rows)
        {
            const string Letters = "RYGBPK";
            int width = rows[0].Length;
            var color = GameComponents.All.Get<PieceColor>().Openings.Single();
            var placements = rows.SelectMany(row => row).Select((letter, cell) => Letters.Contains(letter)
                ? new Placement(KindOf("fruit"), cell, new Opening(color, 1 << Letters.IndexOf(letter)))
                : new Placement(KindOf(letter == 'd' ? "drone" : letter == '@' ? "rainbow" : letter == '*' ? "bomb" : "box"), cell));
            var state = runner.NewGame(new GameConfig(pieces, content.Rules, new LevelDef
            {
                Id = "test", Width = width, Height = rows.Length, Moves = 9, Colors = (Colors)63,
                Exists = Enumerable.Repeat(true, width * rows.Length).ToArray(), Placements = placements.Concat(snow.Select(cell => new Placement(KindOf("snow"), cell))).ToArray(),
            }), 1);
            Assert.AreEqual(width * rows.Length + snow.Length, state.World.Count, "盘面一开局就消掉了一些");
            player.Show(state);
            places.Clear();
            acts.Clear();
            for (int cell = 0; cell < width * rows.Length; cell++)
            {
                Assert.IsTrue(player.TryGetView(state.Board.Top(cell), out var view));
                places.Add(view, new Vector2Int(cell % width, cell / width));
                if (player.TryGetView(state.Board.At(Layer.Ground, cell), out var ground)) places.Add(ground, new Vector2Int(cell % width, cell / width + 100));
            }
            now = 0f;
            var result = runner.Step(state, PlayerInput.Click(y * width + x));
            Assert.IsTrue(result.Legal);
            player.Play(result.Events);
            for (; player.Busy && now < 20f; now += Frame) player.Advance(Frame);
            Assert.IsFalse(player.Busy);
        }

        float TimeOf(int x, int y, PieceAct act) => acts.First(one => one.Place == new Vector2Int(x, y) && one.Act == act).Time;

        /// <summary>点无人机，十字炸到彩球：彩球还在射，无人机已经飞出去，打完了远处的箱子。下落等两边都完。</summary>
        [Test]
        public void A_drone_does_not_wait_for_a_ball_that_is_none_of_its_business()
        {
            Click(1, 2,
                "xYGBYG",
                "YGBGRB",
                "Bd@YRG",
                "GYRBGR",
                "RBRGRY");
            float left = TimeOf(1, 2, PieceAct.Die), over = TimeOf(2, 2, PieceAct.Die);
            Assert.AreEqual(0f, left);
            Assert.Less(TimeOf(1, 2, PieceAct.Fly), left + 0.1f);
            Assert.Less(TimeOf(1, 2, PieceAct.Hit), over - 0.5f);
            Assert.AreEqual(TimeOf(1, 2, PieceAct.Hit), TimeOf(0, 0, PieceAct.Hurt), Frame / 2f, "箱子没有死，被打中的那一刻要换样子");
            Assert.Greater(over, 1.5f, "彩球要射七根");
            Assert.GreaterOrEqual(acts.Where(one => one.Act == PieceAct.Drop).Min(one => one.Time), over);
        }

        /// <summary>箱子挨着被射中的，要先受溅射，才轮到无人机打它：早早起飞，慢慢飞，射完的那一刻落地。</summary>
        [Test]
        public void A_drone_flies_slower_when_its_target_is_not_ready()
        {
            Click(1, 2,
                "GYGBYG",
                "YGBGRB",
                "Bd@YRG",
                "xYRBGR",
                "GBRGRY");
            Assert.Less(TimeOf(1, 2, PieceAct.Fly), 0.1f);
            Assert.AreEqual(TimeOf(2, 2, PieceAct.Die), TimeOf(1, 2, PieceAct.Hit), Frame * 1.5f);
        }

        /// <summary>炸弹炸到两个彩球，选中的颜色不一样：一起射，各射各的。炸弹炸到的水果也不等它们。</summary>
        [Test]
        public void Two_balls_shoot_at_the_same_time()
        {
            Click(4, 2,
                "YR@RGRBYG",
                "GYRBRGRBY",
                "YGGR*RGYB",
                "BYRGRBRGY",
                "RBBRGR@YR");
            Assert.AreEqual(TimeOf(2, 0, PieceAct.Shoot), TimeOf(6, 4, PieceAct.Shoot), Frame * 1.5f);
            Assert.AreEqual((3, 9), (Rays(2, 0), Rays(6, 4)));
            Assert.Greater(TimeOf(6, 4, PieceAct.Die), TimeOf(2, 0, PieceAct.Die) + 0.5f);
            Assert.Less(TimeOf(4, 0, PieceAct.Die), 0.15f);

            int Rays(int x, int y) => acts.Count(one => one.Place == new Vector2Int(x, y) && one.Act == PieceAct.Ray);
        }

        /// <summary>雪跟着上面的一起挨打，不多射一根光线；它没了，也不拦着上面的往下掉。</summary>
        [Test]
        public void The_ground_is_hurt_together_with_what_lies_on_it()
        {
            var rows = new[] { "GYB", "R@R", "BGG" };   // 三个绿的，消掉以后不会再连上
            Click(1, 1, new int[0], rows);
            int rays = acts.Count(one => one.Act == PieceAct.Ray);
            float fell = acts.Where(one => one.Act == PieceAct.Drop).Min(one => one.Time);
            Click(1, 1, Enumerable.Range(0, 9).ToArray(), rows);
            Assert.AreEqual(rays, acts.Count(one => one.Act == PieceAct.Ray));
            Assert.AreEqual(fell, acts.Where(one => one.Act == PieceAct.Drop).Min(one => one.Time), Frame / 2f);
            var hurt = acts.Where(one => one.Act == PieceAct.Hurt && one.Place.y >= 100).ToList();
            var died = acts.Where(one => one.Act == PieceAct.Die && one.Place != new Vector2Int(1, 1)).ToList();
            CollectionAssert.AreEquivalent(died.Select(one => one.Place + new Vector2Int(0, 100)).Append(new Vector2Int(1, 101)), hurt.Select(one => one.Place));
            Assert.AreEqual(died[0].Time, hurt.Min(one => one.Time), Frame / 2f);
        }

        /// <summary>地面在格子和棋子之间，覆盖的在棋子上面；棋子层不并组，还是各画各的。换了别的棋子用过的，也要重新排。</summary>
        [Test]
        public void Layers_are_drawn_one_above_the_other()
        {
            player.Show(new Sandbox(new GameConfig(pieces, content.Rules, new LevelDef
            {
                Id = "test", Width = 1, Height = 1, Moves = 9, Colors = (Colors)63, Exists = new[] { true },
                Placements = new[] { new Placement(KindOf("bomb"), 0), new Placement(KindOf("snow"), 0), new Placement(KindOf("ice"), 0) },
            })).State);
            var groups = player.Pieces.Select(piece => piece.GetComponent<SortingGroup>()).ToList();
            Assert.AreEqual(3, groups.Count);
            Assert.IsTrue(groups[0] == null || !groups[0].enabled);
            int cell = SortingLayer.GetLayerValueFromName("Field"), gems = SortingLayer.GetLayerValueFromName("Gems"), special = SortingLayer.GetLayerValueFromName("SuperGem"), effects = SortingLayer.GetLayerValueFromName("VFX");
            Assert.That(SortingLayer.GetLayerValueFromID(groups[1].sortingLayerID), Is.GreaterThan(cell).And.LessThan(gems));
            Assert.That(SortingLayer.GetLayerValueFromID(groups[2].sortingLayerID), Is.GreaterThan(special).And.LessThan(effects));
        }

        /// <summary>占几格的棋子放在那几格的正中，边框正好盖住它们。打中哪一格都算打中它。</summary>
        [Test]
        public void A_piece_of_several_cells_sits_in_the_middle_of_them()
        {
            var sandbox = new Sandbox(new GameConfig(pieces, content.Rules, new LevelDef
            {
                Id = "test", Width = 5, Height = 4, Moves = 9, Colors = (Colors)63, Exists = Enumerable.Repeat(true, 20).ToArray(),
                Placements = new[] { new Placement(KindOf("wide-box"), 6) },
            }));
            player.Show(sandbox.State);
            now = 0f;
            places.Clear();
            acts.Clear();
            Assert.IsTrue(player.TryGetView(sandbox.State.Board.Top(6), out var view));
            Assert.AreEqual(new Vector3(2f, -1.5f, 0f), view.transform.localPosition, "左上角在第 2 列第 2 行，占 3×2");
            var border = view.GetComponentsInChildren<SpriteRenderer>().Single();
            Assert.AreEqual(view.transform.position, border.transform.position);
            Assert.That(border.size.x, Is.InRange(2.8f, 3f));

            places.Add(view, new Vector2Int(1, 1));
            Assert.IsTrue(sandbox.Hit(13, DamageKinds.Explosion));
            player.Play(sandbox.State.Events);
            for (; player.Busy && now < 5f; now += Frame) player.Advance(Frame);
            Assert.AreEqual(1, acts.Count(one => one.Act == PieceAct.Hurt));
        }

        /// <summary>
        /// 特殊棋子很多的盘面随便玩，每一步播完，画面都和局面一样（不一样会报错误日志，测试就不通过）。
        /// 一帧很长的时候，一帧里要演好几件事，也一样。
        /// </summary>
        [Test]
        public void The_screen_always_ends_up_like_the_board([Values(Frame, 0.35f)] float frame)
        {
            for (ulong seed = 1; seed <= 15; seed++)
            {
                var picker = new Rng(seed);
                var cells = Enumerable.Range(0, 81).ToList();
                var special = new List<Placement>();
                foreach (var id in new[] { "rainbow", "rainbow", "rainbow", "drone", "drone", "drone", "drone", "bomb", "bomb", "rocket", "rocket", "box", "box", "box" })
                {
                    int cell = cells[picker.Range(cells.Count)];
                    cells.Remove(cell);
                    special.Add(new Placement(KindOf(id), cell));
                }
                // 一半铺雪，再冻住几格。
                special.AddRange(Enumerable.Range(0, 81).Where(cell => (cell + (int)seed) % 2 == 0).Select(cell => new Placement(KindOf("snow"), cell)));
                special.AddRange(Enumerable.Range(0, 6).Select(i => new Placement(KindOf("ice"), 5 + i * 13)));
                var state = runner.NewGame(new GameConfig(pieces, content.Rules, new LevelDef
                {
                    Id = "test", Width = 9, Height = 9, Moves = 12, Colors = (Colors)31,
                    Exists = Enumerable.Repeat(true, 81).ToArray(), Placements = special.ToArray(), RandomCells = cells.ToArray(), Spawns = new[] { new SpawnWeight(KindOf("fruit"), 1) },
                }), seed, seed % 3 == 0 ? new[] { "super_ball" } : null);
                player.Show(state);
                while (RandomPlayer.TryStep(runner, state, ref picker, out _, out var result))
                {
                    player.Play(result.Events);
                    float left = 30f;
                    for (; player.Busy && left > 0f; left -= frame) player.Advance(frame);
                    Assert.IsFalse(player.Busy);
                }
            }
        }
    }
}
