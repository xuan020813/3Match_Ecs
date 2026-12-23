using System;
using System.IO;
using Match3.Content;
using Match3.Game;
using Match3.Server;
using Xunit;

namespace Match3.Tests
{
    public class ReplayTests
    {
        static readonly ContentPack Content = new ContentPack(ContentFiles.FromDirectory(Repo.Path("Assets/Resources/Content")));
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

        [Fact]
        public void Another_version_is_refused()
        {
            var replay = Replay.Parse(Fixture());
            replay.ContentVersion = "0";
            Assert.Equal(Verdict.WrongVersion, new ReplayVerifier(Content).Verify(replay).Verdict);
            replay.RulesVersion++;
            Assert.Equal(Verdict.WrongVersion, new ReplayVerifier(Content).Verify(replay).Verdict);
        }

        [Theory]
        [InlineData("")]
        [InlineData("[]")]
        [InlineData("{}")]
        [InlineData("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"-1\",\"steps\":[]}")]
        [InlineData("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"1\",\"steps\":[\"swap 1\"]}")]
        [InlineData("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"1\",\"steps\":[{}]}")]
        public void Broken_files_are_refused(string json) => Assert.Throws<FormatException>(() => Replay.Parse(json));
    }
}
