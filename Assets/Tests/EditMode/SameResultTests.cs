using System.IO;
using System.Runtime.CompilerServices;
using Match3.Content;
using Match3.Game;
using NUnit.Framework;

namespace Match3.Tests.EditMode
{
    /// <summary>
    /// Unity 里和后端各跑一遍，结果要相同。同一份录像在 dotnet/Tests 里也跑，里面的校验码是在 .NET 上录下的。
    /// </summary>
    public class SameResultTests
    {
        [Test]
        public void The_shared_replay_gives_the_same_boards_in_unity()
        {
            var replay = Replay.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(ThisFile()), "demo-replay.json")));
            var config = new ContentPack(ContentFiles.FromDirectory("Assets/HotUpdate/Content")).Level(replay.Level);
            Assert.AreEqual(replay.ContentVersion, config.Version, "内容版本不同");
            Assert.AreEqual(replay.RulesVersion, BoardRunner.RulesVersion, "规则版本不同");

            var runner = new BoardRunner();
            var state = runner.NewGame(config, replay.Seed, replay.Keys);
            Assert.AreEqual(30, replay.Steps.Count);
            for (int i = 0; i < replay.Steps.Count; i++)
            {
                var result = runner.Step(state, replay.Steps[i].Input);
                Assert.IsTrue(result.Legal, "第 " + (i + 1) + " 步不合法");
                Assert.AreEqual(replay.Steps[i].Checksum, result.Checksum, "从第 " + (i + 1) + " 步开始不同");
            }
        }

        static string ThisFile([CallerFilePath] string path = "") => path;
    }
}
