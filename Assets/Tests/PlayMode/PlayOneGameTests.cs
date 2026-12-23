using System.Collections;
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

        [TearDown]
        public void RestoreSpeed() => Time.timeScale = 1f;
    }
}
