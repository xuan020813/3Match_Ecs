using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>系统对棋盘做的动作：放出、变成、搬动、回血、换色，各自改了什么、记了什么事件。</summary>
    public class BoardActionTests
    {
        /// <summary>在某个时刻做一件事，每次操作都会来。</summary>
        sealed class Probe : IOnDied, IOnEmptied, IOnAttacksDone
        {
            public Action<GameState, Entity> Died = (state, entity) => { };
            public Func<GameState, Entity, bool> Emptied = (state, entity) => false;
            public Action<GameState> AttacksDone = state => { };

            void IOnDied.OnDied(GameState state, Entity entity) => Died(state, entity);
            bool IOnEmptied.OnEmptied(GameState state, Entity entity) => Emptied(state, entity);
            void IOnAttacksDone.OnAttacksDone(GameState state) => AttacksDone(state);
        }

        readonly Probe probe = new Probe();
        readonly BoardRunner runner;

        public BoardActionTests() { runner = new BoardRunner(GameSystems.Reactions.Append(probe).ToArray()); }

        GameState Open(string[] main, string[] cover = null, string[] ground = null, PieceDef custom = null)
            => runner.NewGame(TestBoard.Config(main, cover, custom: custom, ground: ground), 1);

        static int Piece(string id) => TestBoard.IndexOf(id);
        static bool Is(GameState state, Entity entity, string id) => state.World.Get<Unit>(entity).Piece == Piece(id);
        static GameEvent[] Of(GameState state, EventKind kind) => state.Events.Where(e => e.Kind == kind).ToArray();

        // ---- 放出 ----

        [Fact]
        public void A_piece_released_onto_an_empty_cell_tells_where_it_came_from()
        {
            var state = Open(new[] { "xSS", "SS." });
            var source = state.Board.Top(0);
            var made = BoardActions.Release(state, source, 0, 0, 5, Colors.Blue);

            Assert.Equal(new[] { "xSS", "SSB" }, TestBoard.Draw(state));
            var e = Assert.Single(state.Events);
            Assert.Equal((EventKind.Released, made, source, 0, 5), (e.Kind, e.Entity, e.Other, e.From, e.To));
            Assert.Equal((0, Colors.Blue), (e.Piece, e.Traits.Color));
        }

        /// <summary>没有指定的颜色照样随机，事件里写的是抽中的那一种。</summary>
        [Fact]
        public void What_is_not_given_is_drawn_like_for_any_new_piece()
        {
            var state = Open(new[] { "x." });
            var made = BoardActions.Release(state, state.Board.Top(0), 0, 0, 1);
            Assert.NotEqual(Colors.None, state.World.Get<PieceColor>(made).Value);
            Assert.Equal(state.World.Get<PieceColor>(made).Value, state.Events[0].Traits.Color);
        }

        [Fact]
        public void Pieces_released_together_share_a_batch_and_others_do_not()
        {
            var state = Open(new[] { "x...." });
            var source = state.Board.Top(0);
            int batch = BoardActions.NewBatch(state);
            BoardActions.Release(state, source, 0, Piece("stone"), 1, batch: batch);
            BoardActions.Release(state, source, 0, Piece("stone"), 2, batch: batch);
            BoardActions.Release(state, source, 0, Piece("stone"), 3);
            BoardActions.Release(state, source, 0, Piece("stone"), 4);
            var batches = Of(state, EventKind.Released).Select(e => e.Value).ToArray();
            Assert.Equal(batches[0], batches[1]);
            Assert.Equal(3, batches.Distinct().Count());
            Assert.DoesNotContain(0, batches);
        }

        /// <summary>顶替是死亡：特殊的照样发动。顺序是先死亡、再放出，两条的批号一样。</summary>
        [Fact]
        public void A_released_piece_replaces_what_is_there_and_a_replaced_bomb_still_goes_off()
        {
            bool once = true;
            var state = Open(new[] { "*SSSSSS", "SSSS*xS", "SSSSSSS" });
            probe.AttacksDone = s =>
            {
                if (once) BoardActions.Release(s, Entity.None, 20, Piece("stone"), 11);
                once = false;
            };
            var bomb = state.Board.Top(11);
            runner.Step(state, PlayerInput.Click(0));

            Assert.Equal(new[] { ".SSSSSS", "SSSSSxS", "SSSSSSS" }, TestBoard.Draw(state));
            Assert.Equal(8, TestBoard.HealthAt(state, 5, 1));
            var events = state.Events.ToList();
            int died = events.FindIndex(e => e.Kind == EventKind.Died && e.Entity == bomb);
            Assert.Equal(EventKind.Released, events[died + 1].Kind);
            Assert.True(events[died].Value > 0 && events[died].Value == events[died + 1].Value);
            Assert.Equal(0, events.First(e => e.Kind == EventKind.Died).Value);   // 点掉的那个不是被顶替的
        }

        [Fact]
        public void A_big_piece_replaces_everything_under_it_on_its_own_layer()
        {
            var state = Open(new[] { "RYS", "GSS" }, ground: new[] { "s..", "..." });
            BoardActions.Release(state, Entity.None, 2, Piece("block"), 0);
            Assert.Equal(new[] { "ooS", "ooS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { 0, 1, 3, 4 }, Of(state, EventKind.Died).Select(e => e.To));
            Assert.Equal(2, TestBoard.GroundAt(state, 0));

            // 只顶替自己那一层的：盖上去，下面的不动。
            BoardActions.Release(state, Entity.None, 2, Piece("ice"), 0);
            Assert.True(Is(state, state.Board.At(Layer.Main, 0), "block") && Is(state, state.Board.Top(0), "ice"));
        }

        /// <summary>死亡的那一刻就能在原地放出来。炸掉外面的那一下打不到它，后面的打得到。</summary>
        [Fact]
        public void A_dying_piece_can_leave_another_one_in_its_place()
        {
            probe.Died = (s, entity) => { if (Is(s, entity, "green-block")) BoardActions.Release(s, entity, s.World.Get<Unit>(entity).Cell, Piece("box"), s.World.Get<Unit>(entity).Cell); };
            var state = Open(new[] { "gS*" });
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { "xS." }, TestBoard.Draw(state));
            Assert.Equal(9, TestBoard.HealthAt(state, 0, 0));

            state = Open(new[] { "gS*", "SS*" });   // 第二个被第一个引爆
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(8, TestBoard.HealthAt(state, 0, 0));
        }

        /// <summary>一个死亡带走另一个，另一个又回头带走它，也只各死一次。</summary>
        [Fact]
        public void Pieces_that_take_each_other_along_die_once()
        {
            probe.Died = (s, entity) =>
            {
                for (int i = s.World.Count - 1; i >= 0; i--)
                    if (i < s.World.Count && Is(s, s.World.At(i), "green-block")) Lifecycle.Die(s, s.World.At(i));
            };
            var state = Open(new[] { "gSg*g" });
            runner.Step(state, PlayerInput.Click(3));
            Assert.Equal(new[] { ".S..." }, TestBoard.Draw(state));
            Assert.Equal(4, Of(state, EventKind.Died).Length);
        }

        [Fact]
        public void A_piece_cannot_be_put_where_there_is_no_room()
        {
            var state = Open(new[] { "S .", "SSS" });
            foreach (int cell in new[] { 1, 2, 5, 6 })   // 没有这个格子；伸到棋盘外面
                Assert.Throws<InvalidOperationException>(() => BoardActions.Release(state, Entity.None, 0, Piece("block"), cell));
        }

        // ---- 能不能顶替 ----

        [Fact]
        public void Only_plain_pieces_in_the_open_can_be_replaced()
        {
            var state = Open(new[] { "RYG", "*xg", "So.", "..." }, new[] { ".i.", "...", "...", "..." }, new[] { "..s", "...", "...", "..." });
            var can = Enumerable.Range(0, 12).Where(cell => BoardActions.CanBeReplaced(state, cell));
            Assert.Equal(new[] { 0, 2 }, can);   // 盖着冰的、特殊的、箱子、不可匹配的绿色障碍、空格、占四格的、石头都不行；铺着雪不碍事
        }

        [Fact]
        public void A_matchable_piece_that_cannot_be_swapped_is_not_plain()
        {
            var set = GameComponents.All;
            var stuck = new PieceDef("stuck", "钉住的", new Blueprint(
                set.Value(new PieceColor { Options = TestBoard.AllColors, Matchable = YesNo.Yes }), set.Value(new Health { Max = 1, Takes = DamageKinds.Match })));
            Assert.False(BoardActions.CanBeReplaced(Open(new[] { "?" }, custom: stuck), 0));
        }

        // ---- 变成 ----

        [Fact]
        public void A_turned_piece_keeps_what_the_new_one_can_have_and_does_not_die()
        {
            int died = 0;
            probe.Died = (s, entity) => died++;
            var state = Open(new[] { "BS|" });
            var other = new[] { state.Board.Top(0), state.Board.Top(2) };
            BoardActions.Turn(state, other[0], 0);
            BoardActions.Turn(state, other[1], Piece("drone-rocket"));
            Assert.Equal(new[] { "BS!" }, TestBoard.Draw(state));
            Assert.Equal(new[] { EventKind.Left, EventKind.Spawned, EventKind.Left, EventKind.Spawned }, state.Events.Select(e => e.Kind));
            Assert.Equal(new[] { 0, 0, 2, 2 }, state.Events.Select(e => e.To));
            Assert.Equal((other[0], other[1], 0), (state.Events[0].Entity, state.Events[2].Entity, died));

            BoardActions.Turn(state, state.Board.Top(0), Piece("green-block"));   // 它不能是蓝的，就照它自己的
            Assert.Equal(new[] { "GS!" }, TestBoard.Draw(state));
        }

        // ---- 搬动 ----

        [Fact]
        public void Two_pieces_change_places_at_the_same_time()
        {
            var state = Open(new[] { "RS*", "xSS" });
            Entity a = state.Board.Top(0), b = state.Board.Top(3);
            BoardActions.Exchange(state, a, b);
            Assert.Equal(new[] { "xS*", "RSS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { (EventKind.Moved, a, 0, 3), (EventKind.Moved, b, 3, 0) }, state.Events.Select(e => (e.Kind, e.Entity, e.From, e.To)));
            Assert.Equal(state.Events[0].Value, state.Events[1].Value);

            BoardActions.Exchange(state, a, b);
            Assert.NotEqual(state.Events[1].Value, state.Events[2].Value);
        }

        /// <summary>一整圈一起往前送一格，盖在上面的跟着走。</summary>
        [Fact]
        public void A_whole_ring_moves_together()
        {
            var state = Open(new[] { "RY", "BG" }, new[] { "i.", ".." });
            var next = new Dictionary<int, int> { [0] = 1, [1] = 3, [3] = 2, [2] = 0 };
            var moves = next.Select(step => (state.Board.At(Layer.Main, step.Key), step.Value)).Append((state.Board.At(Layer.Cover, 0), 1)).ToArray();
            BoardActions.Move(state, moves);
            Assert.Equal(new[] { "BR", "GY" }, TestBoard.Draw(state));
            Assert.True(state.Board.At(Layer.Cover, 0).IsNone);
            Assert.True(Is(state, state.Board.At(Layer.Cover, 1), "ice"));
            Assert.Equal(5, state.Events.Count);
            Assert.Single(state.Events.Select(e => e.Value).Distinct());
        }

        [Fact]
        public void A_big_piece_can_move_onto_cells_it_was_on()
        {
            var state = Open(new[] { "o..", "..." });
            BoardActions.Move(state, new[] { (state.Board.Top(0), 1) });
            Assert.Equal(new[] { ".oo", ".oo" }, TestBoard.Draw(state));
        }

        [Fact]
        public void Moving_onto_another_piece_is_refused()
        {
            var state = Open(new[] { "RYS" });
            Assert.Throws<InvalidOperationException>(() => BoardActions.Move(state, new[] { (state.Board.Top(0), 1) }));
        }

        // ---- 回血、换色 ----

        [Fact]
        public void Healing_stops_at_the_maximum()
        {
            var state = Open(new[] { "S*x" });
            runner.Step(state, PlayerInput.Click(1));
            int before = state.Events.Count;
            BoardActions.Heal(state, state.Board.Top(2), 5);
            BoardActions.Heal(state, state.Board.Top(2), 5);   // 已经满了
            Assert.Equal(9, TestBoard.HealthAt(state, 2, 0));
            var e = Assert.Single(state.Events.Skip(before));
            Assert.Equal((EventKind.Healed, 2, 9), (e.Kind, e.To, e.Value));
        }

        /// <summary>打空了留下来的，回过血就又能挨打。</summary>
        [Fact]
        public void An_emptied_piece_that_is_healed_is_hurt_again()
        {
            probe.Emptied = (s, entity) =>
            {
                if (!Is(s, entity, "green-block")) return false;
                BoardActions.Heal(s, entity, int.MaxValue);
                return true;
            };
            var state = Open(new[] { "gS*", "SS*" });
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { (EventKind.Damaged, 0), (EventKind.Healed, 1), (EventKind.Damaged, 0), (EventKind.Healed, 1) },
                state.Events.Where(e => e.To == 0 && e.Kind != EventKind.Attacked).Select(e => (e.Kind, e.Value)));
        }

        [Fact]
        public void A_recolored_piece_says_its_new_color()
        {
            var state = Open(new[] { "RYS" });
            BoardActions.Recolor(state, state.Board.Top(0), Colors.Red);   // 本来就是红的
            BoardActions.Recolor(state, state.Board.Top(1), Colors.Red);
            Assert.Equal(new[] { "RRS" }, TestBoard.Draw(state));
            var e = Assert.Single(state.Events);
            Assert.Equal((EventKind.Recolored, 1, Colors.Red), (e.Kind, e.To, e.Traits.Color));
        }
    }
}
