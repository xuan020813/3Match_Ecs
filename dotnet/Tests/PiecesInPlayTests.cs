using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>画面只载入 <see cref="PiecesInPlay"/> 算出来的棋子，漏一种，那一种就只有边框和名字。</summary>
    public class PiecesInPlayTests
    {
        const int Games = 6, Steps = 25;
        static readonly ContentPack Content = new ContentPack(ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content")));
        static readonly string[] Keys = Content.BoardRules.Replaces.Select(rule => rule.Key).Distinct().ToArray();

        public static IEnumerable<object[]> Levels() => Content.LevelIds.Select(id => new object[] { id });

        static List<string> Ids(GameConfig config, IEnumerable<int> pieces) => pieces.Select(piece => config.Pieces[piece].Id).OrderBy(id => id).ToList();

        /// <summary>每一关随机玩好几局，带 key 和不带都玩：出现过的，算出来的里面都有。</summary>
        [Theory, MemberData(nameof(Levels))]
        public void Nothing_shows_up_that_was_not_expected(string level)
        {
            var config = Content.Level(level);
            var loaded = PiecesInPlay.Of(config, anyKey: true);
            for (int game = 0; game < Games; game++)
            {
                var runner = new BoardRunner();
                var state = runner.NewGame(config, (ulong)game + 1, game % 2 == 0 ? Keys : null);
                var exact = PiecesInPlay.Of(state.Config);
                Assert.Subset(loaded, exact);
                var seen = new HashSet<int>();
                var picker = new Rng((ulong)game + 1);
                Look();
                for (int step = 0; step < Steps && state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out _, out var result); step++)
                {
                    foreach (var e in result.Events) if (e.Kind == EventKind.Spawned || e.Kind == EventKind.Released || e.Kind == EventKind.Flew) seen.Add(e.Piece);
                    Look();
                }
                Assert.Empty(Ids(config, seen.Except(exact)));

                void Look() { for (int i = 0; i < state.World.Count; i++) seen.Add(state.World.Get<Unit>(state.World.At(i)).Piece); }
            }
        }

        /// <summary>
        /// 组件里每个选棋子的参数，都想过它会不会让那种棋子出现。新加了参数会停在这里：会的，在 <see cref="PiecesInPlay"/> 里写上，再记到 makes；不会的记到 only。
        /// </summary>
        [Fact]
        public void Every_choice_of_a_piece_is_known_to_make_it_or_not()
        {
            var makes = new[] { "Becomes.EachTurn", "Becomes.GoalDone", "Becomes.Spent", "ColorBall.Into", "Container.Allowed", "Container.Piece", "Producer.Pieces" };
            var only = new[] { "Becomes.Whose", "Belt.Only", "ClearTogether.Kind", "Climb.Cleared", "PieceGoal.Allowed", "Seek.Pieces" };
            var all = GameComponents.All.Types.Where(type => type.Type.Assembly == typeof(Container).Assembly).SelectMany(type => type.Type.GetFields().Where(field => !field.IsStatic
                && (field.FieldType == typeof(PieceRef) || field.FieldType == typeof(PieceSet) || field.FieldType == typeof(Fate))).Select(field => type.Type.Name + "." + field.Name));
            Assert.Equal(makes.Concat(only).OrderBy(name => name, System.StringComparer.Ordinal), all.OrderBy(name => name, System.StringComparer.Ordinal));
        }

        /// <summary>只有水果的一关，算出来的就是水果和它能合成、组合、转换出来的，别的不算；会换成超级彩球的那几种只在带 key 时才有。</summary>
        [Fact]
        public void A_plain_level_needs_only_the_fruit_and_what_it_makes()
        {
            var config = Content.Level("demo");
            var usual = new[] { "bomb", "bomb-bomb", "double-drone", "drone", "drone-bomb", "drone-rocket", "fruit", "plain-drone", "rainbow", "rainbow-bomb", "rainbow-drone", "rainbow-rainbow",
                "rainbow-rocket", "rocket", "rocket-bomb", "rocket-rocket" };
            Assert.Equal(usual.OrderBy(id => id), Ids(config, PiecesInPlay.Of(config)));
            Assert.Equal(new[] { "super-rainbow", "super-rainbow-bomb", "super-rainbow-drone", "super-rainbow-rainbow", "super-rainbow-rocket" }.OrderBy(id => id),
                Ids(config, PiecesInPlay.Of(config, anyKey: true).Except(PiecesInPlay.Of(config))));
        }
    }
}
