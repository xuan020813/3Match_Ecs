using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>会自己动的都放在一个盘面上随便玩，看哪一步有没有乱。</summary>
    public class MovingTogetherTests
    {
        static GameConfig Board()
        {
            var config = MovingBoard.Config(
                new[] { "RGBYPRGB", "GTMYRGFP", "BPGRTBYR", "YRWPGYRG", "PG.BYRMB", "RYrGFPYG", "GBPrRGBY", "YRGBPYTZ" },
                cover: new[] { "........", "........", ".l....j.", "........", "..J.....", "...i....", "........", "........" },
                ground: new[] { "........", "........", ">>>v....", "^<<<....", "..).....", "........", "....>>>.", "........" },
                refill: true, moves: 1000, exits: new[] { 1, 6, 56, 58, 60 }, births: new[] { 50, 51, 52 },
                goals: new[] { new Goal(MovingBoard.IndexOf("bird"), CountKind.Exited, 50), new Goal(MovingBoard.IndexOf("turtle"), CountKind.Exited, 50) });
            config.Level.Spawns = new[] { new SpawnWeight(0, 20), new SpawnWeight(MovingBoard.IndexOf("turtle"), 1), new SpawnWeight(MovingBoard.IndexOf("feather"), 3) };
            return config;
        }

        [Fact]
        public void Random_play_stays_in_order_and_can_be_repeated()
        {
            int exits = 0, moved = 0, grown = 0;
            for (ulong seed = 1; seed <= 12; seed++)
            {
                BoardRunner first = new BoardRunner(), second = new BoardRunner();
                GameState a = first.NewGame(Board(), seed), b = second.NewGame(Board(), seed);
                var rng = new Rng(seed);
                for (int step = 0; step < 60 && RandomPlayer.TryStep(first, a, ref rng, out var input, out var result); step++)
                {
                    Assert.Equal(result.Checksum, second.Step(b, input).Checksum);
                    Check(a);
                    exits += a.Events.Count(e => e.Kind == EventKind.Exited);
                    moved += a.Events.Count(e => e.Kind == EventKind.Moved);
                    grown += a.Events.Count(e => e.Kind == EventKind.Released);
                }
            }
            Assert.True(exits > 20 && moved > 500 && grown > 50, exits + " " + moved + " " + grown);   // 真的都发生过
        }

        static void Check(GameState state)
        {
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                Assert.Equal(entity, state.Board.At(unit.Layer, unit.Cell));   // 都还在自己说的那一格
            }
            for (int cell = 0; cell < state.Board.CellCount; cell++)
                if (BeltSystem.KeepsOut(state, cell)) Assert.True(state.Board.At(Layer.Main, cell).IsNone);
            foreach (int cell in state.Config.Level.ExitCells)
            {
                var top = state.Board.Top(cell);
                Assert.False(!top.IsNone && state.World.Has<ExitCollect>(top));   // 停下来的时候，出口上没有该收的
            }
            Assert.All(state.Cleared, count => Assert.Equal(0, count));
        }
    }
}
