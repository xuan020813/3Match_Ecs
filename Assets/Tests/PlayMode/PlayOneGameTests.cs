using System.Collections;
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
    /// 在真正的场景里玩完一局并存下录像，之后可以交给后端校验（见 README）。
    /// 画面和核心不一致时会报错误日志，测试就不通过。
    /// </summary>
    public class PlayOneGameTests
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator A_whole_game_can_be_played_and_saved()
        {
            yield return SceneManager.LoadSceneAsync("Play");
            var play = Object.FindAnyObjectByType<PlayController>();
            for (float limit = Time.realtimeSinceStartup + 30f; play.State == null && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.IsNotNull(play.State, "资源没有载入");
            Time.timeScale = 10f;

            // 用同样的种子另开一局来找能走的操作，不碰正在玩的这一局。
            var scout = new BoardRunner();
            var copy = scout.NewGame(play.State.Config, play.Replay.Seed);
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

        /// <summary>把其中一格的占用调长：只有这一列晚掉，别的列照常。</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator A_held_cell_only_delays_its_own_column()
        {
            const float Long = 0.8f;
            yield return SceneManager.LoadSceneAsync("Play");
            var play = Object.FindAnyObjectByType<PlayController>();
            for (float limit = Time.realtimeSinceStartup + 30f; play.State == null && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.IsNotNull(play.State, "资源没有载入");
            typeof(PlayController).GetField("fixedSeed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(play, 20261223L);   // 这个种子第一步是横着三连
            play.NewGame();
            yield return null;

            var board = play.State.Board;
            var scout = new BoardRunner();
            var picker = new Rng(play.Replay.Seed);
            Assert.IsTrue(RandomPlayer.TryStep(scout, scout.NewGame(play.State.Config, play.Replay.Seed), ref picker, out var input, out var expected));
            var dead = expected.Events.TakeWhile(e => e.Kind != EventKind.Fell).Where(e => e.Kind == EventKind.Died).ToArray();
            int held = dead[0].To, free = dead.First(e => board.X(e.To) != board.X(held)).To;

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
                Assert.AreEqual(play.State.World.Count, shown.Length);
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
