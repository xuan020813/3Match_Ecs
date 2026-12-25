using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「颜色份数」：随机抽颜色时照份数，没有写就和以前一样，每种机会一样。</summary>
    public class ColorShareTests
    {
        static readonly ColorCounts Shares = new ColorCounts { Red = 40, Yellow = 25, Green = 15, Blue = 10, Purple = 6, Pink = 4 };
        /// <summary>几乎只会抽到红的和绿的。</summary>
        static readonly ColorCounts MostlyTwo = new ColorCounts { Red = 1000000, Yellow = 1, Green = 1000000, Blue = 1, Purple = 1, Pink = 1 };

        static GameConfig With(GameConfig config, ColorCounts shares) { config.Level.ColorShares = shares; return config; }

        static int[] Draw(GameState state, Colors from, int times)
        {
            var counts = new int[6];
            for (int i = 0; i < times; i++) counts[System.Numerics.BitOperations.TrailingZeroCount((int)ColorSystem.Pick(state, from))]++;
            return counts;
        }

        [Fact]
        public void Ten_thousand_draws_come_out_close_to_the_shares()
        {
            var state = new BoardRunner().NewGame(With(TestBoard.Config(new[] { "S" }), Shares), 1);
            var counts = Draw(state, TestBoard.AllColors, 10000);
            foreach (var (count, share) in counts.Zip(new[] { 40, 25, 15, 10, 6, 4 })) Assert.InRange(count, share * 100 - 200, share * 100 + 200);
        }

        /// <summary>只能是其中几种的，在这几种里照份数。</summary>
        [Fact]
        public void Fewer_choices_keep_their_shares()
        {
            var state = new BoardRunner().NewGame(With(TestBoard.Config(new[] { "S" }), Shares), 1);
            var counts = Draw(state, Colors.Red | Colors.Blue, 10000);
            Assert.InRange(counts[0], 7800, 8200);
            Assert.Equal(10000, counts[0] + counts[3]);
            Assert.Equal(Colors.None, ColorSystem.Pick(state, Colors.None));
        }

        /// <summary>没有写份数的，抽法和随机数用法都和以前一样，不然以前的录像对不上。</summary>
        [Fact]
        public void Without_shares_nothing_changes()
        {
            var state = new BoardRunner().NewGame(TestBoard.Config(new[] { "S" }), 7);
            var before = state.Rng;
            for (int from = 1; from < 64; from++)
            {
                Assert.Equal((Colors)before.PickBit(from), ColorSystem.Pick(state, (Colors)from));
                Assert.Equal(before.Range(1000), state.Rng.Range(1000));
            }
        }

        /// <summary>补充的、开局随机的都照份数。</summary>
        [Fact]
        public void New_fruit_follows_the_shares()
        {
            var state = new BoardRunner().Lay(With(TestBoard.Config(Enumerable.Repeat("....................", 20).ToArray(), refill: true), MostlyTwo));
            new FallSystem().Run(state);
            string all = string.Concat(TestBoard.Draw(state));
            Assert.InRange(all.Count(c => c == 'R'), 150, 250);
            Assert.Equal(400, all.Count(c => c == 'R' || c == 'G'));
        }

        /// <summary>开局为了不连成形状换颜色，也是在剩下的里面照份数：不能是红的，那就几乎总是绿的。</summary>
        [Fact]
        public void The_opening_recolors_by_the_shares()
        {
            for (ulong seed = 0; seed < 100; seed++)
            {
                var config = With(TestBoard.Config(new[] { "RR.", "SSS" }, refill: true), MostlyTwo);
                config.Level.RandomCells = new[] { 2 };
                Assert.Equal("RRG", TestBoard.Draw(new BoardRunner().NewGame(config, seed))[0]);
            }
        }

        /// <summary>固定颜色的障碍没有写次数，随机发的也照份数。</summary>
        [Fact]
        public void Random_hits_of_a_colored_box_follow_the_shares()
        {
            var box = new PieceDef("mushroom-box", "蘑菇箱", new Blueprint(GameComponents.All.Value(new Health { Max = 9, Takes = DamageKinds.Splash }), GameComponents.All.Value(new ColorHit { Kind = ColorHitKind.Fixed })));
            var state = new BoardRunner().NewGame(With(TestBoard.Config(new[] { "?" }, custom: box), MostlyTwo), 1);
            var counts = state.World.Get<ColorHit>(state.Board.Top(0)).Counts;
            Assert.Equal((9, 9), (counts.Total, counts.Red + counts.Green));
        }
    }
}
