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
            pieces = content.Pieces.Append(new PieceDef("box", "箱子", new Blueprint(GameComponents.All.Value(health)))).ToList();
            views = content.Pieces.Select(piece => AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(piece.Id)).Prefab)
                .Append(AssetDatabase.LoadAssetAtPath<GameObject>(GameAssets.Root + LevelAssets.Fallback)).Select(prefab => prefab.GetComponent<PieceView>()).ToList();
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
        void Click(int x, int y, params string[] rows)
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
                Exists = Enumerable.Repeat(true, width * rows.Length).ToArray(), Placements = placements.ToArray(),
            }), 1);
            Assert.AreEqual(width * rows.Length, state.World.Count, "盘面一开局就消掉了一些");
            player.Show(state);
            places.Clear();
            acts.Clear();
            for (int cell = 0; cell < width * rows.Length; cell++)
            {
                Assert.IsTrue(player.TryGetView(state.Board.Top(cell), out var view));
                places.Add(view, new Vector2Int(cell % width, cell / width));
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
