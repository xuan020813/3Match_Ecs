using System;
using System.IO;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Match3.Server;
using Xunit;

namespace Match3.Tests
{
    public class ReplayTests
    {
        static readonly ContentPack Content = new ContentPack(ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content")));
        static string Fixture() => File.ReadAllText(Repo.Path("Assets/Tests/EditMode/demo-replay.json"));
        static Verification Verify(string json) => new ReplayVerifier(Content).Verify(Replay.Parse(json));

        /// <summary>
        /// 这份录像固定不变，Unity 里也用它跑一遍（Assets/Tests/EditMode）。有意改了规则或内容时，用 Tools 的 record 重录。
        /// </summary>
        [Fact]
        public void The_shared_replay_gives_the_same_boards_here()
        {
            var result = Verify(Fixture());
            Assert.Equal((Verdict.Valid, ""), (result.Verdict, result.Detail));
            Assert.Null(result.DifferentFrom);
            Assert.Equal((30, 0, Outcome.OutOfMoves), (result.Step, result.MovesLeft, result.Outcome));
        }

        [Fact]
        public void A_replay_survives_being_written_and_read()
        {
            string json = Fixture().Replace("\r\n", "\n");
            Assert.Equal(json, Replay.Parse(json).ToJson());
        }

        [Fact]
        public void An_illegal_step_makes_it_invalid()
        {
            var replay = Replay.Parse(Fixture());
            replay.Steps.Insert(3, new ReplayStep(PlayerInput.Swap(0, 80), 0));
            var result = new ReplayVerifier(Content).Verify(replay);
            Assert.Equal((Verdict.IllegalStep, 4), (result.Verdict, result.Step));
        }

        [Fact]
        public void Steps_after_the_end_make_it_invalid()
        {
            var replay = Replay.Parse(Fixture());
            replay.Add(PlayerInput.Swap(0, 1), 0);
            Assert.Equal((Verdict.IllegalStep, 31), (new ReplayVerifier(Content).Verify(replay).Verdict, replay.Steps.Count));
        }

        [Fact]
        public void A_different_board_is_pinned_to_the_step_it_starts_at()
        {
            var replay = Replay.Parse(Fixture());
            replay.Steps[4] = new ReplayStep(replay.Steps[4].Input, 1);
            var result = new ReplayVerifier(Content).Verify(replay);
            Assert.Equal((Verdict.Valid, 5), (result.Verdict, result.DifferentFrom));
        }

        /// <summary>每一关随便玩到完，交给后端都算得一样。示范关把每种棋子都用到了。</summary>
        [Fact]
        public void Every_level_can_be_played_and_checked()
        {
            foreach (string name in ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content")).Keys.Where(name => name.StartsWith("levels/")))
            {
                string level = name.Substring("levels/".Length);
                var runner = new BoardRunner();
                var replay = Replay.Start(Content.Level(level), 7);
                var state = runner.NewGame(Content.Level(level), 7);
                var picker = new Rng(7);
                while (state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out var input, out var result)) replay.Add(input, result.Checksum);
                var checkedBack = new ReplayVerifier(Content).Verify(Replay.Parse(replay.ToJson()));
                Assert.Equal((level, Verdict.Valid, null, state.Checksum()), (level, checkedBack.Verdict, checkedBack.DifferentFrom, checkedBack.Checksum));
            }
        }

        [Fact]
        public void Another_version_is_refused()
        {
            var replay = Replay.Parse(Fixture());
            replay.ContentVersion = "0";
            Assert.Equal(Verdict.WrongVersion, new ReplayVerifier(Content).Verify(replay).Verdict);
            replay.RulesVersion++;
            Assert.Equal(Verdict.WrongVersion, new ReplayVerifier(Content).Verify(replay).Verdict);
        }

        /// <summary>带着 key 开的一局：录像里记着，后端照着重算；后端自己判断的和它不一样，就不认。</summary>
        [Fact]
        public void The_keys_a_game_opened_with_are_recorded_and_checked()
        {
            var files = ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content"));
            files["levels/demo"] = files["levels/demo"].Replace("{ \"fruit\": 1 }", "{ \"fruit\": 20, \"rainbow\": 1 }");
            var content = new ContentPack(files);
            var config = content.Level("demo");
            var runner = new BoardRunner();
            var replay = Replay.Start(config, 3, new[] { "super_ball", "other", "super_ball" });
            var state = runner.NewGame(config, 3, replay.Keys);
            var picker = new Rng(3);
            while (state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out var input, out var result)) replay.Add(input, result.Checksum);
            Assert.Equal(new[] { "other", "super_ball" }, replay.Keys);

            replay = Replay.Parse(replay.ToJson());
            Assert.Equal(new[] { "other", "super_ball" }, replay.Keys);
            var verifier = new ReplayVerifier(content);
            foreach (var verification in new[] { verifier.Verify(replay), verifier.Verify(replay, new[] { "super_ball", "other" }) })
                Assert.Equal((Verdict.Valid, null, state.Checksum()), (verification.Verdict, verification.DifferentFrom, verification.Checksum));
            Assert.Equal(Verdict.WrongKeys, verifier.Verify(replay, new string[0]).Verdict);
            Assert.Equal(Verdict.WrongKeys, verifier.Verify(replay, new[] { "super_ball" }).Verdict);

            replay.Keys = new string[0];
            var without = verifier.Verify(replay);
            Assert.True(without.Verdict == Verdict.IllegalStep || without.DifferentFrom != null);
        }

        [Theory]
        [InlineData("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"1\",\"steps\":[]}")]
        [InlineData("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"1\",\"keys\":[1],\"steps\":[]}")]
        [InlineData("")]
        [InlineData("[]")]
        [InlineData("{}")]
        [InlineData("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"-1\",\"keys\":[],\"steps\":[]}")]
        [InlineData("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"1\",\"keys\":[],\"steps\":[\"swap 1\"]}")]
        [InlineData("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"1\",\"keys\":[],\"steps\":[{}]}")]
        public void Broken_files_are_refused(string json) => Assert.Throws<FormatException>(() => Replay.Parse(json));
    }
}
