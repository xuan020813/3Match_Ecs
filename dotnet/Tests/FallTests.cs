using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>下落和补充：先直后斜，谁先谁后，事件够不够画面照着播。</summary>
    public class FallTests
    {
        /// <summary>照关卡摆好，只跑一次下落，不匹配。</summary>
        static GameState Fall(string[] main, string[] cover = null, bool refill = false, ulong draws = 0)
        {
            var state = new BoardRunner().Lay(TestBoard.Config(main, cover, refill));
            for (ulong i = 0; i < draws; i++) state.Rng.Range(2);
            new FallSystem().Run(state);
            return state;
        }

        /// <summary>每条下落写成：从哪到哪 @第几步起。补进来的前面加 +。</summary>
        static string[] Moves(GameState state) => state.Events.Select(e => (e.Kind == EventKind.Spawned ? "+" : "") + e.From + "→" + e.To + " @" + e.Value).ToArray();

        // ---- 先直后斜 ----

        [Fact]
        public void A_piece_drops_then_slides_under_what_is_in_the_way_then_drops_again()
        {
            var state = Fall(new[]
            {
                "SR",
                "S.",
                "S.",
                ".S",
                ".S",
            });
            Assert.Equal(new[] { "S.", "S.", "S.", ".S", "RS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { "1→5 @1", "5→6 @3", "6→8 @4" }, Moves(state));
        }

        [Fact]
        public void The_left_one_goes_before_the_right_one()
            => Assert.Equal(new[] { ".SG", "SRS" }, TestBoard.Draw(Fall(new[] { "RSG", "S.S" })));

        [Fact]
        public void A_piece_that_could_slide_either_way_goes_to_the_right()
            => Assert.Equal(new[] { "S.S", ".SR" }, TestBoard.Draw(Fall(new[] { "SRS", ".S." })));

        /// <summary>自己下面还空着，就先直落，不斜着走。</summary>
        [Fact]
        public void A_piece_with_room_below_does_not_slide()
        {
            Assert.Equal(new[] { ".S", "..", "RS" }, TestBoard.Draw(Fall(new[] { "RS", "..", ".S" })));
            Assert.Equal(new[] { ".S", " .", "R." }, TestBoard.Draw(Fall(new[] { "RS", " .", ".." })));   // 隔着没有格子的地方也一样；而且不会从没有格子的地方斜着穿过来
        }

        /// <summary>正上方还有能掉下来的，旁边的不抢，哪怕它一步就能到。</summary>
        [Fact]
        public void The_neighbour_waits_while_something_can_still_come_from_above()
        {
            var state = Fall(new[] { "R.", ".G", ".S", ".S" });
            Assert.Equal(new[] { "..", ".G", ".S", "RS" }, TestBoard.Draw(state));
        }

        /// <summary>挡着的下面隔了一格：左上那一列还有能绕进来的，右边的 B 就不抢最下面那一格。</summary>
        [Fact]
        public void The_neighbour_also_waits_for_what_comes_around()
        {
            Assert.Equal(new[] { "...", ".S.", "SRB", "SGS" }, TestBoard.Draw(Fall(new[] { "R..", "GS.", "S.B", "S.S" })));
            Assert.Equal(new[] { "...", ".S.", "BRS", "SGS" }, TestBoard.Draw(Fall(new[] { "..R", ".SG", "B.S", "S.S" })));
        }

        /// <summary>没有补充的关卡里，上面什么都没有挡着的一列，空着就空着。</summary>
        [Fact]
        public void Nothing_slides_into_a_column_that_is_open_to_the_top()
            => Assert.Equal(new[] { ".R", ".G" }, TestBoard.Draw(Fall(new[] { ".R", ".G" })));

        // ---- 补充 ----

        [Fact]
        public void New_pieces_slide_in_under_what_is_in_the_way()
        {
            var state = Fall(new[] { "S.", ".S" }, refill: true);
            Assert.Equal(new[] { "+-1→1 @1", "1→2 @2", "+-2→1 @1" }, Moves(state));
            Assert.Equal(state.Events[0].Entity, state.Events[1].Entity);
        }

        [Fact]
        public void New_pieces_fill_everything_they_can_reach()
        {
            var rows = TestBoard.Draw(Fall(new[]
            {
                ".....",
                ".SS..",
                ".....",
                "SSS..",
                ".....",
            }, refill: true));
            var gaps = Enumerable.Range(0, 25).Where(cell => string.Concat(rows)[cell] == '.');
            Assert.Equal(new[] { 20, 21 }, gaps);   // 左下角这两格的斜上方也都是石头，到不了
        }

        // ---- 随机的盘面 ----

        /// <summary>没有东西挡路时，和每一列自己掉、自己补一样：一颗只有一段，全部从第 1 步开始。</summary>
        [Fact]
        public void With_nothing_in_the_way_every_piece_falls_once_straight_down()
        {
            for (ulong seed = 0; seed < 300; seed++)
            {
                var random = new Rng(seed);
                bool refill = random.Range(2) == 0;
                var main = Scatter(ref random, "RYG... ");
                var expected = new List<string>();
                for (int x = 0; x < main[0].Length; x++)
                {
                    int landing = main.Length, entrance = 0;
                    void Land(int from, string prefix)
                    {
                        do landing--; while (landing >= 0 && main[landing][x] == ' ');
                        if (landing >= 0 && landing != from) expected.Add(prefix + (from < 0 ? from : from * main[0].Length + x) + "→" + (landing * main[0].Length + x) + " @1");
                    }
                    for (int y = main.Length - 1; y >= 0; y--) if (main[y][x] != '.' && main[y][x] != ' ') Land(y, "");
                    while (refill && landing > 0) Land(--entrance, "+");
                }
                Assert.Equal(expected.OrderBy(move => move), Moves(Fall(main, refill: refill)).OrderBy(move => move));
            }
        }

        /// <summary>落完以后，哪一格空着都说得出为什么；同一个种子两次一样；只看事件就能播，哪一刻都不会有两颗在同一格。</summary>
        [Fact]
        public void Whatever_the_board_every_gap_has_a_reason_and_the_events_play_back()
        {
            int gaps = 0, slides = 0, pauses = 0;
            for (ulong seed = 0; seed < 3000; seed++)
            {
                var random = new Rng(seed);
                bool refill = random.Range(4) > 0;
                var main = Scatter(ref random, "RYGBPK....SSx ");
                var cover = main.Select(row => string.Concat(row.Select(c => c == ' ' || random.Range(8) > 0 ? '.' : 'i'))).ToArray();
                var state = Fall(main, cover, refill, seed);
                try
                {
                    gaps += CheckGaps(state, refill);
                    var again = Fall(main, cover, refill, seed);
                    Assert.Equal(state.Checksum(), again.Checksum());
                    Assert.Equal(string.Join("\n", state.Events), string.Join("\n", again.Events));
                    var play = new Playback(new BoardRunner().Lay(TestBoard.Config(main, cover, refill)));
                    play.Run(state);
                    slides += play.Slides;
                    pauses += play.Pauses;
                }
                catch (Exception problem)
                {
                    throw new Exception("种子 " + seed + "\n" + string.Join("\n", main) + "\n覆盖\n" + string.Join("\n", cover) + "\n落成\n" + string.Join("\n", TestBoard.Draw(state)) + "\n" + string.Join("\n", state.Events), problem);
                }
            }
            Assert.True(gaps > 500 && slides > 5000 && pauses > 200, gaps + " 个空格，" + slides + " 次斜着滑，" + pauses + " 次停下又走");
        }

        /// <summary>整局里也一样：有合成、爆炸、连消，每一批下落都接得上。</summary>
        [Fact]
        public void Whole_games_play_back_from_their_events()
        {
            var runner = new BoardRunner();
            for (ulong seed = 0; seed < 30; seed++)
            {
                var random = new Rng(seed);
                var main = Scatter(ref random, "RYGBPK....**S ", 9, 9);
                var state = runner.NewGame(TestBoard.Config(main, refill: true, moves: 1000), seed);
                for (int i = 0; i < 40; i++)
                {
                    var play = new Playback(state);
                    if (!RandomPlayer.TryStep(runner, state, ref random, out _, out _)) break;
                    play.Run(state);
                    CheckGaps(state, true);
                }
            }
        }

        /// <summary>每格从 <paramref name="letters"/> 里随便挑一个。</summary>
        static string[] Scatter(ref Rng random, string letters, int width = 0, int height = 0)
        {
            var rows = new string[height > 0 ? height : 1 + random.Range(9)];
            if (width == 0) width = 1 + random.Range(7);
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < width; x++) rows[y] += letters[random.Range(letters.Length)];
            return rows;
        }

        /// <summary>每一个空格，正上方和两侧斜上都没有能来的。返回有几个空格。</summary>
        static int CheckGaps(GameState state, bool refill)
        {
            var board = state.Board;
            bool Falls(int cell) => !board.Top(cell).IsNone && board.At(Layer.Cover, cell).IsNone && state.World.Has<Fallable>(board.Top(cell));
            int gaps = 0;
            for (int cell = 0; cell < board.CellCount; cell++)
            {
                if (!board.Exists(cell) || !board.Top(cell).IsNone) continue;
                gaps++;
                int up = cell;
                do up -= board.Width; while (up >= 0 && (!board.Exists(up) || board.Top(up).IsNone));
                Assert.False(up < 0 ? refill : Falls(up), "第 " + cell + " 格的正上方还有能来的");
                if (up < 0) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    int x = board.X(cell) + side, y = board.Y(cell) - 1;
                    if (board.Inside(x, y) && board.Exists(board.Cell(x, y))) Assert.False(Falls(board.Cell(x, y)), "第 " + cell + " 格的斜上方还有能来的");
                }
            }
            return gaps;
        }

        /// <summary>
        /// 像画面那样，只看事件把棋子搬一遍：同一批下落照同一个时钟，一步一行。每走一步都看有没有两颗在同一格。
        /// </summary>
        sealed class Playback
        {
            readonly Board board;
            readonly Dictionary<Entity, (int X, int Y)> at = new Dictionary<Entity, (int, int)>();
            public int Slides, Pauses;

            /// <param name="before">事件发生以前的盘面。</param>
            public Playback(GameState before)
            {
                board = before.Board;
                foreach (var (entity, unit) in Units(before)) at.Add(entity, Of(unit.Cell));
            }

            static IEnumerable<(Entity, Unit)> Units(GameState state) => Enumerable.Range(0, state.World.Count)
                .Select(i => state.World.At(i)).Select(entity => (entity, state.World.Get<Unit>(entity))).Where(u => u.Item2.Layer == Layer.Main);

            (int X, int Y) Of(int cell) => (board.X(cell), board.Y(cell));

            static bool Falls(GameEvent e) => e.Kind == EventKind.Fell || (e.Kind == EventKind.Spawned && e.From < 0);

            /// <summary>放完，盘面要和核心算出来的一样。</summary>
            public void Run(GameState after)
            {
                var events = after.Events.ToList();
                for (int i = 0; i < events.Count; i++)
                {
                    var e = events[i];
                    if (Falls(e))
                    {
                        var batch = events.Skip(i).TakeWhile(Falls).ToList();
                        Drop(batch);
                        i += batch.Count - 1;
                    }
                    else if (e.Kind == EventKind.Swapped) (at[e.Entity], at[e.Other]) = (at[e.Other], at[e.Entity]);
                    else if (e.Kind == EventKind.Spawned) at.Add(e.Entity, Of(e.To));
                    else if (e.Kind == EventKind.Died || e.Kind == EventKind.Left) at.Remove(e.Entity);
                }
                Assert.Equal(Units(after).ToDictionary(u => u.Item1, u => Of(u.Item2.Cell)), at);
            }

            void Drop(List<GameEvent> batch)
            {
                foreach (var e in batch.Where(e => e.Kind == EventKind.Spawned)) at.Add(e.Entity, (board.X(e.To), e.From));
                var left = batch.GroupBy(e => e.Entity).ToDictionary(g => g.Key, g => new Queue<GameEvent>(g));
                var walking = new Dictionary<Entity, GameEvent>();
                for (int step = 1; left.Count > 0 || walking.Count > 0; step++)
                {
                    Assert.True(step < 200, "一直没有播完");
                    var crossing = new HashSet<(int, int)>();
                    foreach (var (entity, segments) in left.ToList())
                    {
                        if (walking.ContainsKey(entity)) continue;
                        var e = segments.Peek();
                        Assert.True(e.Value >= step, "还没走到就要走下一段：" + e);
                        if (e.Value > step) { if (e.Kind == EventKind.Fell && at[entity] == Of(e.From)) Pauses++; continue; }
                        Assert.Equal(e.Kind == EventKind.Fell ? Of(e.From) : (board.X(e.To), e.From), at[entity]);
                        walking.Add(entity, segments.Dequeue());
                        if (segments.Count == 0) left.Remove(entity);
                    }
                    foreach (var (entity, e) in walking.ToList())
                    {
                        var (x, y) = at[entity];
                        int side = board.X(e.To) - x;
                        if (side != 0)
                        {
                            Slides++;
                            Assert.Equal((1, y + 1), (Math.Abs(side), board.Y(e.To)));
                            Assert.True(crossing.Add((Math.Min(x, x + side), y)), "两颗在半空交叉：" + e);
                        }
                        at[entity] = (x + side, y + 1);
                        if (y + 1 == board.Y(e.To)) walking.Remove(entity);
                    }
                    var shared = at.GroupBy(p => p.Value).FirstOrDefault(g => g.Count() > 1);
                    Assert.True(shared == null, "第 " + step + " 步走完，两颗在同一格：" + (shared == null ? "" : shared.Key + " " + string.Join(" ", shared.Select(p => p.Key))));
                }
            }
        }
    }
}
