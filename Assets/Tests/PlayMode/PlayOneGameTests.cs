using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Match3.Authoring;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Match3.Tests.PlayMode
{
    /// <summary>
    /// 在真正的场景里玩完一局并存下录像，之后可以交给后端校验（见 README）。挑的这一局里合成、寻路、组合都有。
    /// 画面和核心不一致时会报错误日志，测试就不通过。
    /// </summary>
    public class PlayOneGameTests
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator A_whole_game_can_be_played_and_saved([Values(false, true)] bool super)
        {
            yield return SceneManager.LoadSceneAsync("Play");
            var play = Object.FindAnyObjectByType<PlayController>();
            for (float limit = Time.realtimeSinceStartup + 30f; play.State == null && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.IsNotNull(play.State, "资源没有载入");
            var config = play.State.Config;
            var keys = super ? new[] { "super_ball" } : new string[0];
            typeof(PlayController).GetField("keys", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(play, keys);
            UseSeed(play, SeedWithEverything(config, keys));
            CollectionAssert.AreEqual(keys, play.Replay.Keys);
            Time.timeScale = 10f;

            // 用同样的种子另开一局来找能走的操作，不碰正在玩的这一局。
            var scout = new BoardRunner();
            var copy = scout.NewGame(config, play.Replay.Seed, keys);
            var picker = new Rng(play.Replay.Seed);
            while (play.State.Outcome == Outcome.Playing
                   && RandomPlayer.TryStep(scout, copy, ref picker, out var input, out var expected))
            {
                var result = play.Submit(input);
                Assert.IsTrue(result.Legal);
                Assert.AreEqual(expected.Checksum, result.Checksum);
                while (play.Busy) yield return null;
            }

            Assert.Greater(play.Replay.Steps.Count, 0);
            Debug.Log("录像：" + play.SaveReplay());
        }

        /// <summary>图很占内存，所以只载入这一关可能出现的棋子，别的放底板。带着 key 才会换成的也要有，重开时换 key 不用重新载入。</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator Only_the_pieces_this_level_can_use_are_loaded()
        {
            yield return SceneManager.LoadSceneAsync("Play");
            var play = Object.FindAnyObjectByType<PlayController>();
            for (float limit = Time.realtimeSinceStartup + 30f; play.State == null && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.IsNotNull(play.State, "资源没有载入");
            var loaded = (LevelAssets)typeof(PlayController).GetField("loaded", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(play);
            var used = PiecesInPlay.Of(loaded.Config, anyKey: true);
            Assert.IsTrue(used.Any(piece => loaded.Config.Pieces[piece].Id == "super-rainbow"));
            Assert.Less(used.Count, loaded.Config.Pieces.Count / 2);
            string fallback = System.IO.Path.GetFileNameWithoutExtension(LevelAssets.Fallback);
            for (int i = 0; i < loaded.Views.Count; i++) Assert.AreEqual(used.Contains(i), loaded.Views[i].name != fallback, loaded.Config.Pieces[i].Id);
        }

        /// <summary>把其中一格的占用调长：只有这一列晚掉，别的列照常。</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator A_held_cell_only_delays_its_own_column()
        {
            const float Long = 0.8f;
            yield return SceneManager.LoadSceneAsync("Play");
            var play = Object.FindAnyObjectByType<PlayController>();
            for (float limit = Time.realtimeSinceStartup + 30f; play.State == null && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.IsNotNull(play.State, "资源没有载入");
            UseSeed(play, SeedStartingWithALine(play.State.Config));
            yield return null;

            var board = play.State.Board;
            var scout = new BoardRunner();
            var picker = new Rng(play.Replay.Seed);
            Assert.IsTrue(RandomPlayer.TryStep(scout, scout.NewGame(play.State.Config, play.Replay.Seed), ref picker, out var input, out var expected));
            var dead = expected.Events.TakeWhile(e => e.Kind != EventKind.Fell).Where(e => e.Kind == EventKind.Died).ToArray();
            int held = dead.First(e => e.To != input.From && e.To != input.To).To;   // 换过来的那颗，这时还在别的格子上
            int free = dead.First(e => board.X(e.To) != board.X(held)).To;

            var view = PieceAt(play, held);
            typeof(PieceView).GetField("holdSeconds", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, Long);
            play.Submit(input);
            float heldRefilled = 0f, freeRefilled = 0f, emptied = 0f;
            while (play.Busy)
            {
                if (emptied == 0f && PieceAt(play, held) == null) emptied = Time.time;
                if (emptied > 0f && heldRefilled == 0f && PieceAt(play, held) != null) heldRefilled = Time.time;
                if (emptied > 0f && freeRefilled == 0f && PieceAt(play, free) != null) freeRefilled = Time.time;
                yield return null;
            }
            Assert.GreaterOrEqual(heldRefilled - emptied, Long - 0.05f);
            Assert.Less(freeRefilled - emptied, Long / 2f);
        }

        static void UseSeed(PlayController play, ulong seed)
        {
            typeof(PlayController).GetField("fixedSeed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(play, (long)seed);
            play.NewGame();
        }

        /// <summary>照着随机走完整一局，合成、寻路、组合、彩球都出现过；换成超级彩球的，要一次选中两种颜色。</summary>
        static ulong SeedWithEverything(GameConfig config, string[] keys)
        {
            var wanted = new[] { EventKind.Merged, EventKind.Flew, EventKind.Left };
            var scout = new BoardRunner();
            for (ulong seed = 1; seed < 3000; seed++)
            {
                var game = scout.NewGame(config, seed, keys);
                var picker = new Rng(seed);
                var seen = new HashSet<EventKind>();
                bool ball = false;
                while (game.Outcome == Outcome.Playing && RandomPlayer.TryStep(scout, game, ref picker, out _, out var result))
                    foreach (var e in result.Events)
                    {
                        seen.Add(e.Kind);
                        ball |= e.Kind == EventKind.Attacked && !e.Entity.IsNone && Count(e.Traits.Color) == (keys.Length > 0 ? 2 : 1);
                    }
                if (ball && wanted.All(seen.Contains)) return seed;
            }
            throw new AssertionException("没有找到这样的一局");

            static int Count(Colors colors)
            {
                int count = 0;
                for (int bits = (int)colors; bits != 0; bits &= bits - 1) count++;
                return count;
            }
        }

        /// <summary>第一步是横着三连，什么也没有生成，也没有接着连消。</summary>
        static ulong SeedStartingWithALine(GameConfig config)
        {
            var scout = new BoardRunner();
            for (ulong seed = 1; seed < 3000; seed++)
            {
                var game = scout.NewGame(config, seed);
                var picker = new Rng(seed);
                if (!RandomPlayer.TryStep(scout, game, ref picker, out _, out var result)) continue;
                var dead = result.Events.Where(e => e.Kind == EventKind.Died).Select(e => e.To).ToArray();
                if (dead.Length == 3 && dead.All(cell => game.Board.Y(cell) == game.Board.Y(dead[0]))) return seed;
            }
            throw new AssertionException("没有找到这样的一局");
        }

        /// <summary>棋盘上有几颗，装在别的里面的不算。</summary>
        static int OnBoard(GameState state) => Enumerable.Range(0, state.World.Count).Count(i => state.World.Get<Unit>(state.World.At(i)).OnBoard);

        static PieceView PieceAt(PlayController play, int cell)
        {
            var board = play.State.Board;
            var position = new Vector3(board.X(cell), -board.Y(cell), 0f);
            return Object.FindObjectsByType<PieceView>(FindObjectsSortMode.None).FirstOrDefault(view => (view.transform.localPosition - position).magnitude < 0.6f);
        }

#if UNITY_EDITOR
        /// <summary>把水果的预制体临时拿掉（只改内存，不存盘），开局应该全部显示成边框和名字，并且照样能玩。</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator A_piece_without_a_prefab_shows_a_border_and_its_name()
        {
            var fruit = UnityEditor.AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("fruit"));
            var prefab = typeof(PieceAsset).GetField("prefab", BindingFlags.NonPublic | BindingFlags.Instance);
            var original = prefab.GetValue(fruit);
            prefab.SetValue(fruit, null);
            try
            {
                yield return SceneManager.LoadSceneAsync("Play");
                var play = Object.FindAnyObjectByType<PlayController>();
                for (float limit = Time.realtimeSinceStartup + 30f; play.State == null && Time.realtimeSinceStartup < limit;) yield return null;
                Assert.IsNotNull(play.State, "资源没有载入");

                var shown = Object.FindObjectsByType<FallbackView>(FindObjectsSortMode.None);
                Assert.AreEqual(OnBoard(play.State), shown.Length);
                Assert.IsTrue(shown.All(view => view.GetComponentInChildren<TextMesh>().text == fruit.DisplayName));

                var picker = new Rng(play.Replay.Seed);
                var scout = new BoardRunner();
                var copy = scout.NewGame(play.State.Config, play.Replay.Seed);
                Assert.IsTrue(RandomPlayer.TryStep(scout, copy, ref picker, out var input, out _));
                Assert.IsTrue(play.Submit(input).Legal);
                while (play.Busy) yield return null;
            }
            finally { prefab.SetValue(fruit, original); }
        }
#endif

        [TearDown]
        public void RestoreSpeed() => Time.timeScale = 1f;
    }
}
