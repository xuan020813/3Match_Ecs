using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Match3.Tests.EditMode
{
    /// <summary>每一种组件的棋子怎么演。棋子是这里现造的，画面都是边框和名字。</summary>
    public partial class BoardPlayerTests
    {
        const DamageKinds Struck = DamageKinds.Splash | DamageKinds.Explosion;

        /// <param name="before">排在前面的那些，里面互相要用到。</param>
        static List<PieceDef> Kinds(List<PieceDef> before)
        {
            var set = GameComponents.All;
            var made = new List<PieceDef>();
            ComponentValue Health(int most, DamageKinds takes = Struck, bool keeps = false) => set.Value(new Health { Max = most, Takes = takes, KeepsHealth = keeps ? YesNo.Yes : YesNo.No });
            ComponentValue Group() => set.Value(new PieceGroup());
            PieceRef Ref(string id) => PieceRef.To(before.Concat(made).ToList().FindLastIndex(piece => piece.Id == id));
            PieceSet Refs(params string[] ids) => PieceSet.Of(ids.Select(Ref));
            void Add(string id, Layer layer, params ComponentValue[] components) => made.Add(new PieceDef(id, id, new Blueprint(components), layer));

            Add("chest", Layer.Main, Health(1), set.Value(new Container { Allowed = Refs("fruit", "bomb", "rocket", "box"), Random = YesNo.Yes }));
            Add("cage", Layer.Main, Health(1, DamageKinds.Explosion), set.Value(new Container { Allowed = Refs("fruit", "chest"), Matches = YesNo.Yes, Random = YesNo.Yes }));
            Add("cart", Layer.Main, Health(1), set.Value(new Swappable()), set.Value(new Fallable()), set.Value(new Container { Allowed = Refs("fruit", "cage"), Matches = YesNo.Yes, Random = YesNo.Yes }));
            Add("harvester", Layer.Main, Health(1, keeps: true), Group(), set.Value(new Chain { Kind = ChainKind.HeadWalks }));
            Add("wheat", Layer.Main, Group());
            Add("nest", Layer.Main, Health(1), set.Value(new Producer { Pieces = Refs("vase"), Count = 1, Where = ProduceWhere.Anywhere }), set.Value(new Becomes { EachTurn = Fate.Turns(Ref("haystack")) }));
            Add("turtle", Layer.Main, set.Value(new Swappable()), set.Value(new Fallable()), set.Value(new ExitCollect { Refills = YesNo.Yes }));
            Add("frog", Layer.Main, set.Value(new Swappable()), set.Value(new Fallable()), set.Value(new Climb()), set.Value(new ExitCollect()));
            Add("belt", Layer.Ground, set.Value(new PieceDirection()), set.Value(new Belt()));
            Add("bamboo", Layer.Main, Health(1), set.Value(new Spread()));
            // 开着和关着，每回合互相变。
            Add("shut", Layer.Main, Health(1), set.Value(new Becomes { EachTurn = Fate.Turns(PieceRef.To(before.Count + made.Count + 1)) }));
            Add("open", Layer.Main, Health(1), set.Value(new Becomes { EachTurn = Fate.Turns(Ref("shut")) }));
            Add("guest", Layer.Main, Health(1), set.Value(new Becomes { EachTurn = Fate.Leaves }));
            Add("hive", Layer.Main, Health(1, keeps: true), set.Value(new Hides { When = FindWhen.Struck, Next = HideNext.Again }));
            Add("shrub", Layer.Main, Health(3), set.Value(new Hides { When = FindWhen.Cleared, Next = HideNext.Runs }));
            Add("target", Layer.Main, Health(2), Group(), set.Value(new ClearTogether { When = ClearWhen.AllEmptied }));
            Add("acorn", Layer.Main, Health(1), set.Value(new Swappable()), set.Value(new Fallable()), set.Value(new BlastStop { Shapes = BlastShapes.Line | BlastShapes.LineCross }));
            Add("anchor-launcher", Layer.Main, Health(1), set.Value(new Trigger { OnClick = YesNo.Yes }), set.Value(new PieceDirection()), set.Value(new Explosion { Area = new Area(AreaShape.Ahead), Damage = 1, Count = 1, UntilEmpty = YesNo.Yes }));
            Add("roller-blind", Layer.Cover, Health(1, keeps: true), Group(), set.Value(new RollUp()));
            Add("magic-chain", Layer.Cover);
            Add("magic-key", Layer.Main, Health(1), set.Value(new Trigger { OnClick = YesNo.Yes }), set.Value(new Seek { Count = 1, Kind = DamageKinds.Explosion, Area = new Area(AreaShape.Cell), Damage = 1, Pieces = Refs("magic-chain"), Destroys = YesNo.Yes }));
            // 下面这些只在什么都有的那一局里用。
            var near = new Area(AreaShape.Square, 3);
            Add("book", Layer.Main, Health(1, keeps: true), Group(), set.Value(new Chain { Kind = ChainKind.BothEnds }));
            Add("cutter", Layer.Main, Health(1, keeps: true), Group(), set.Value(new PieceDirection()), set.Value(new Chain { Kind = ChainKind.TailRetracts }));
            Add("rack", Layer.Main, Group(), set.Value(new ClearTogether { When = ClearWhen.KindGone, Kind = Ref("target") }));
            Add("curtain", Layer.Cover, Health(1), Group(), set.Value(new ClearTogether { When = ClearWhen.OneGone }));
            Add("off", Layer.Main, Health(1));
            Add("machine", Layer.Main, Health(2), set.Value(new Producer { When = ProduceWhen.Emptied, Pieces = Refs("bomb", "shut"), Count = 1, Where = ProduceWhere.Anywhere }), set.Value(new Becomes { Spent = Fate.Turns(Ref("off")) }));
            Add("flowerbed", Layer.Main, Health(2), set.Value(new Producer { When = ProduceWhen.Cleared, Waters = YesNo.Yes, Where = ProduceWhere.Around, Area = near }));
            Add("den", Layer.Main, Health(1), set.Value(new Producer { When = ProduceWhen.Cleared, Pieces = Refs("turtle", "cart"), Count = 2, Where = ProduceWhere.FromTop }));
            Add("painter", Layer.Main, Health(3), set.Value(new Producer { When = ProduceWhen.Struck, Pieces = Refs("snow", "ice"), Count = 2, Where = ProduceWhere.Around, Area = near }));
            Add("bird", Layer.Main, set.Value(new Swappable()), set.Value(new Passage()), set.Value(new Climb { When = ClimbTime.EachCleared, Cleared = Ref("fruit") }), set.Value(new ExitCollect { Refills = YesNo.Yes }));
            Add("frost-belt", Layer.Ground, set.Value(new PieceDirection()), set.Value(new Belt { Only = Ref("frost") }));
            Add("armor", Layer.Main, Health(3), set.Value(new Shield { Count = 1, Takes = DamageKinds.Explosion }), set.Value(new Regen()));
            Add("palette", Layer.Main, Health(4), set.Value(new ColorHit { Kind = ColorHitKind.Fixed }));
            Add("chameleon", Layer.Main, Health(3), set.Value(new PieceColor { Options = Colors.Red | Colors.Green | Colors.Blue }), set.Value(new ColorHit { Kind = ColorHitKind.Changing }));
            Add("collector", Layer.Main, Group(), set.Value(new PieceGoal { Allowed = Refs("fruit") }));
            // 占两格，朝左、朝右就横过来：一种往前打，一种会掉。
            made.Add(new PieceDef("tall", "tall", new Blueprint(Health(1), set.Value(new PieceDirection()), set.Value(new Explosion { Area = new Area(AreaShape.Ahead), Damage = 1, Count = 1 })), width: 1, height: 2));
            made.Add(new PieceDef("pole", "pole", new Blueprint(set.Value(new PieceDirection()), set.Value(new Fallable())), width: 1, height: 2));
            return made;
        }

        static Opening With(string name, object value, params Opening[] inner) => new Opening(GameComponents.All.FindOpening(name), value, inner);
        Opening Holding(string id, params Opening[] inner) => With("里面装着", PieceRef.To(KindOf(id)), inner);

        PieceView ViewOf(Entity entity) => player.TryGetView(entity, out var view) ? view : null;
        Entity HeldIn(int cell) => falling.World.Get<Container>(Main(falling, cell)).Held;
        List<(float Time, float Seconds)> ActsOf(PieceView piece, PieceAct act) => all.Where(one => one.Piece == piece && one.Act == act).Select(one => (one.Time, one.Seconds)).ToList();
        /// <summary>打掉这一格，算玩家走了一步，回合里的事都会有。</summary>
        void Step(Sandbox sandbox, int cell)
        {
            Meet();
            Assert.IsTrue(sandbox.Destroy(cell).Legal);
            Watch(sandbox.State.Events, Frame);
        }

        void Hit(Sandbox sandbox, int cell, DamageKinds kind = DamageKinds.Splash)
        {
            Meet();
            Assert.IsTrue(sandbox.Hit(cell, kind));
            Watch(sandbox.State.Events, Frame);
        }

        // ---- 选样子 ----

        /// <summary>摆着一张外观表的棋子，每一行写一个条件。用现成的几个外观，看它选了第几个，第 0 个是「默认」。</summary>
        sealed class LookBook
        {
            readonly PieceView view;
            readonly List<PieceLook> looks;

            public LookBook(BoardPlayerTests test, params (string Field, int Value)[] rows)
            {
                var any = test.views[test.KindOf("fruit")].GetComponent<LookView>().All.Distinct().ToList();
                looks = any.Take(rows.Length + 1).ToList();
                view = Object.Instantiate(test.views[test.KindOf("box")], test.root);
                var data = new SerializedObject(view.GetComponent<LookView>());
                data.FindProperty("common").objectReferenceValue = looks[0];
                var list = data.FindProperty("rows");
                list.arraySize = rows.Length;
                for (int i = 0; i < rows.Length; i++)
                {
                    var row = list.GetArrayElementAtIndex(i);
                    row.FindPropertyRelative(rows[i].Field).intValue = rows[i].Value;
                    row.FindPropertyRelative("look").objectReferenceValue = looks[i + 1];
                }
                data.ApplyModifiedProperties();
                view.Prepare();
            }

            public PieceView View => view;
            public int Shown => looks.IndexOf(view.Look.Shown);
        }

        /// <summary>自己没有颜色的，按它要收集的颜色选样子。</summary>
        [Test]
        public void What_it_collects_can_choose_the_look()
        {
            var book = new LookBook(this, ("color", (int)Colors.Blue));
            book.View.Show(pieces[KindOf("collector")], default);
            Assert.AreEqual(0, book.Shown);
            book.View.PlayGoal(new[] { new Collect(KindOf("fruit"), 3, Colors.Blue) }, new[] { 3 }, null);
            Assert.AreEqual(1, book.Shown);
            book.View.Show(pieces[KindOf("collector")], default);
            Assert.AreEqual(0, book.Shown);
        }

        /// <summary>搬动过的，从动身起就换样子，再上场又算没走过。</summary>
        [Test]
        public void Having_walked_can_choose_the_look()
        {
            var book = new LookBook(this, ("walked", (int)Walked.Yes));
            book.View.Show(pieces[KindOf("book")], default);
            Assert.AreEqual(0, book.Shown);
            book.View.PlayMove(Vector3.right, null);
            Assert.AreEqual(1, book.Shown);
            book.View.Show(pieces[KindOf("book")], default);
            Assert.AreEqual(0, book.Shown);
        }

        /// <summary>朝哪边、里面有没有东西，各能选一个样子。上场时没有说的，里面就是空的。</summary>
        [Test]
        public void Facing_and_being_filled_can_have_looks_of_their_own()
        {
            var book = new LookBook(this, ("direction", (int)Directions.Left), ("filled", (int)Filled.Full), ("direction", (int)Directions.Down));
            var shrub = pieces[KindOf("shrub")];
            void Show(Directions facing) => book.View.Show(shrub, facing, 3);
            Show(Directions.Up);
            Assert.AreEqual(0, book.Shown);
            Show(Directions.Left);
            Assert.AreEqual(1, book.Shown);
            Show(Directions.Down);
            Assert.AreEqual(3, book.Shown);
            Show(Directions.Up);
            book.View.PlayFilled(true);
            Assert.AreEqual(2, book.Shown);
            book.View.PlayHurt(1, player.Fx);
            Assert.AreEqual(2, book.Shown, "挨打不影响");
            book.View.PlayFilled(false);
            Assert.AreEqual(0, book.Shown);
            book.View.PlayFilled(true);
            Show(Directions.Up);
            Assert.AreEqual(0, book.Shown, "上一颗留下的不算");
        }

        /// <summary>剩 0 点的单独选；没有配就还用剩得最少的那一行。没有血量的，不算剩 0 点。</summary>
        [Test]
        public void An_emptied_piece_can_have_a_look_of_its_own()
        {
            var target = pieces[KindOf("target")];
            var book = new LookBook(this, ("health", 2), ("health", 1), ("health", -1));
            book.View.Show(target, default, 3);
            Assert.AreEqual(0, book.Shown);
            foreach (var (left, expected) in new[] { (2, 1), (1, 2), (0, 3) })
            {
                book.View.PlayHurt(left, player.Fx);
                Assert.AreEqual(expected, book.Shown, "剩 " + left);
            }
            book.View.Show(pieces[KindOf("wheat")], default);
            Assert.AreEqual(0, book.Shown);

            book = new LookBook(this, ("health", 1));
            book.View.Show(target, default, 3);
            book.View.PlayHurt(0, player.Fx);
            Assert.AreEqual(1, book.Shown);
        }

        // ---- 事件怎么演 ----

        /// <summary>里面的参与匹配，就看得见它，在壳下面；炸开以后它还是那一颗，没有重新上场。壳会走的，里面的跟着走。</summary>
        [Test]
        public void What_is_in_a_cage_is_seen_through_it()
        {
            Say('c', "cage", Holding("fruit", With("开局颜色", Colors.Red)));
            Say('t', "cart", Holding("fruit", With("开局颜色", Colors.Blue)));
            var sandbox = Set(Laid(new[] { "t", ".", "c" }));
            Assert.IsFalse(Main(falling, 1).IsNone, "已经掉到底");
            PieceView cage = ViewOf(Main(falling, 2)), red = ViewOf(HeldIn(2)), cart = ViewOf(Main(falling, 1)), blue = ViewOf(HeldIn(1));
            Assert.AreEqual((cage.transform.localPosition, cart.transform.localPosition), (red.transform.localPosition, blue.transform.localPosition));
            Assert.That(red.Look.Shown.name, Does.Contain("red"));
            var group = red.GetComponent<SortingGroup>();
            Assert.IsTrue(group.enabled);
            Assert.AreEqual(("Tile", 1), (group.sortingLayerName, group.sortingOrder), "在地面层上面，棋子层下面");

            Entity held = HeldIn(2), carried = HeldIn(1);
            Hit(sandbox, 2, DamageKinds.Explosion);
            Assert.AreSame(red, ViewOf(held));
            CollectionAssert.IsEmpty(ActsOf(red, PieceAct.Appear));
            Assert.AreEqual((0f, 0f), ActsOf(red, PieceAct.Release).Single());
            Assert.IsFalse(group.enabled);
            Assert.AreSame(blue, ViewOf(carried));

            // 水果打掉，小车掉下来，里面的一直跟着。
            Hit(sandbox, 2, DamageKinds.Match);
            Assert.AreEqual(1, DropsOf(Main(falling, 2)).Count);
            foreach (var (time, at) in frames) Assert.AreEqual(at[Main(falling, 2)], at[carried], "第 " + time + " 秒");
        }

        /// <summary>里面的不参与匹配，碎了才看得见，在原地从小变大。</summary>
        [Test]
        public void What_is_in_a_chest_grows_out_of_it()
        {
            Say('c', "chest", Holding("box"));
            var sandbox = Set(Laid(new[] { "c" }));
            var held = HeldIn(0);
            Assert.IsNull(ViewOf(held));
            var chest = ViewOf(Main(falling, 0));
            Hit(sandbox, 0);
            Assert.AreEqual(ActsOf(chest, PieceAct.Die).Single().Time, ActsOf(ViewOf(held), PieceAct.Release).Single().Time);
            Assert.AreEqual(new BoardTiming().Grow, ActsOf(ViewOf(held), PieceAct.Release).Single().Seconds);
        }

        /// <summary>壳里还有壳，「打到空」一口气全打穿：里面的一层一层露出来，再一层一层没有。</summary>
        [Test]
        public void Shells_in_shells_open_one_after_another()
        {
            Say('>', "anchor-launcher", With("开局朝向", Directions.Right));
            Say('n', "cage", Holding("chest", Holding("box")));
            var sandbox = Set(Laid(new[] { ">n" }));
            var result = sandbox.Destroy(0);
            Assert.IsTrue(result.Legal);
            var opened = result.Events.Where(e => e.Kind == EventKind.Released).ToList();   // 先是木箱，再是里面的箱子
            Assert.AreEqual(2, opened.Count);
            var acts = new List<(Entity Entity, PieceAct Act, float Time)>();
            player.Acted += (piece, act, _) => acts.Add((player.OwnerOf(piece), act, now));
            Watch(result.Events, Frame);
            float TimeOf(Entity entity, PieceAct act) => acts.Single(one => one.Entity == entity && one.Act == act).Time;
            Assert.AreEqual(TimeOf(opened[0].Entity, PieceAct.Die), TimeOf(opened[1].Entity, PieceAct.Release));
            Assert.GreaterOrEqual(TimeOf(opened[1].Entity, PieceAct.Die), TimeOf(opened[1].Entity, PieceAct.Release) + Timing.Grow);
            CollectionAssert.IsEmpty(player.Pieces);
        }

        /// <summary>连壳带里面的一起被顶替：都等新的落下来才没有，里面的不会闪一下；它是炸弹，照样炸。</summary>
        [Test]
        public void A_shell_is_replaced_together_with_what_is_in_it()
        {
            var doer = new Doer();
            bool due = false;
            doer.AttacksDone = state =>
            {
                if (!due) return;
                due = false;
                int batch = Doer.NewBatch(state);
                foreach (int to in new[] { 10, 11, 17 }) Doer.Release(state, Entity.None, 18, KindOf("rocket"), to, default, batch);
            };
            runner = doer.Runner();
            Say('c', "cage", Holding("fruit"));
            Say('h', "chest", Holding("bomb"));
            Say('n', "cage", Holding("chest", Holding("bomb")));
            falling = runner.NewGame(Laid(new[] { "......", "....ch", ".....n", "*....." }), 1);
            player.Show(falling);
            var seen = ViewOf(HeldIn(10));
            due = true;
            Entity first = HeldIn(11), second = falling.World.Get<Container>(HeldIn(17)).Held;
            Meet();
            Watch(runner.Step(falling, PlayerInput.Click(18)).Events, Frame);
            float landing = all.First(one => one.Act == PieceAct.Release).Time + new BoardTiming().Release;
            Assert.That(ActsOf(seen, PieceAct.Die).Single().Time, Is.EqualTo(landing).Within(Frame));
            Assert.IsFalse(frames.Any(frame => frame.At.ContainsKey(first) || frame.At.ContainsKey(second)));
            Assert.AreEqual(2, all.Count(one => one.Act == PieceAct.Die && one.Piece.name.StartsWith("bomb(") && Mathf.Abs(one.Time - landing) < Frame));
        }

        /// <summary>收割机挨一下就往前走一格：吃掉的那节同时开始缩小，不等它走到。</summary>
        [Test]
        public void What_is_eaten_shrinks_while_the_head_moves_in()
        {
            Say('m', "harvester", With("组号", 1));
            Say('w', "wheat", With("组号", 1));
            var sandbox = Set(Laid(new[] { "mww" }));
            PieceView head = ViewOf(Main(falling, 0)), eaten = ViewOf(Main(falling, 1));
            Hit(sandbox, 0);
            Assert.AreEqual((0f, new BoardTiming().Shrink), ActsOf(eaten, PieceAct.Leave).Single());
            Assert.AreEqual((0f, new BoardTiming().Move), ActsOf(head, PieceAct.Move).Single());
            Assert.AreSame(head, ViewOf(Main(falling, 1)));
        }

        /// <summary>被吃掉的不算死亡，也没有血量，一样能配「死亡」：配了就放特效，自己立刻不见。</summary>
        [Test]
        public void What_is_eaten_plays_its_death_effect()
        {
            views[KindOf("wheat")] = views[KindOf("haystack")];
            player = new BoardPlayer(root, Cell, Ground, Color.white, Color.white, new BoardTiming(), views, preparedFx: 0);
            player.Acted += (piece, act, seconds) => all.Add((piece, act, now, seconds));
            Say('m', "harvester", With("组号", 1));
            Say('w', "wheat", With("组号", 1));
            var sandbox = Set(Laid(new[] { "mww" }));
            PieceView eaten = ViewOf(Main(falling, 1));
            Hit(sandbox, 0);
            Assert.AreEqual((0f, 0f), ActsOf(eaten, PieceAct.Leave).Single());
        }

        /// <summary>打空了的先留着，也算挨了一下；同组都打空了，一起死亡。</summary>
        [Test]
        public void An_emptied_piece_stays_until_the_whole_group_is_empty()
        {
            Say('t', "target", With("组号", 1), With("开局血量", 1));
            var sandbox = Set(Laid(new[] { "t.t" }));
            PieceView first = ViewOf(Main(falling, 0)), second = ViewOf(Main(falling, 2));
            Hit(sandbox, 0);
            Assert.AreEqual(1, ActsOf(first, PieceAct.Hurt).Count);
            Assert.AreSame(first, ViewOf(Main(falling, 0)));
            Hit(sandbox, 2);
            CollectionAssert.IsEmpty(ActsOf(second, PieceAct.Hurt));
            Assert.AreEqual((1, 1), (ActsOf(first, PieceAct.Die).Count, ActsOf(second, PieceAct.Die).Count));
        }

        // ---- 草地 ----

        BoardGround Grass => root.GetComponentInChildren<BoardGround>();
        /// <summary>底面上现在看得见的图：哪张、在哪、第几层。</summary>
        List<string> GroundShown() => Grass.GetComponentsInChildren<SpriteRenderer>().Select(tile => tile.sprite.name + " " + tile.transform.localPosition + " " + tile.sortingOrder).OrderBy(text => text).ToList();

        /// <summary>开局有水的格长着草，挨着的连成一片。后来铺上的，和开局就有的看起来一样。</summary>
        [Test]
        public void Grass_joins_up_with_the_grass_next_to_it()
        {
            void Wet(params int[] cells) => tweak = level => level.WaterCells = cells;
            string[] board = { "???", "???", "???" };
            Wet(4);
            Set(Laid(board));
            Assert.AreEqual(4, GroundShown().Count);
            Assert.IsTrue(GroundShown().All(tile => tile.StartsWith("WaterCorner")), "单独一格，四个角都是圆的");

            var random = new System.Random(3);
            for (int round = 0; round < 40; round++)
            {
                var wet = Enumerable.Range(0, 9).Where(_ => random.Next(2) == 0).ToList();
                if (wet.Count == 0) continue;
                Wet(wet.Take(wet.Count / 2).ToArray());
                Set(Laid(board));
                foreach (int cell in wet.Skip(wet.Count / 2)) Grass.Grow(cell);
                var grown = GroundShown();
                Wet(wet.ToArray());
                Set(Laid(board));
                CollectionAssert.AreEqual(GroundShown(), grown, string.Join(" ", wet));
            }

            Wet(Enumerable.Range(0, 9).ToArray());
            Set(Laid(board));
            Assert.AreEqual(4, GroundShown().Count(tile => tile.StartsWith("WaterMid") && tile.Contains("(1.00, -1.00")));
        }

        /// <summary>一次攻击铺上的几格一起长出来，在它打中的都演完以后。</summary>
        [Test]
        public void Grass_grows_all_at_once_after_the_attack()
        {
            tweak = level => level.WaterCells = new[] { 7 };
            runner = new BoardRunner();
            falling = runner.NewGame(Laid(new[] { "?????", "#?*?#", "?????" }), 2);
            player.Show(falling);
            var shown = new List<(float Time, int Count)> { (0f, 0) };
            var step = runner.Step(falling, PlayerInput.Click(7));
            var laid = step.Events.TakeWhile(e => e.Kind != EventKind.Fell).Where(e => e.Kind == EventKind.Watered).Select(e => e.To).ToList();
            Assert.Greater(laid.Count, 5);
            player.Play(step.Events);
            for (float time = Frame; player.Busy; time += Frame)
            {
                player.Advance(Frame);
                shown.Add((time, laid.Count(Grass.IsGrown)));
            }
            CollectionAssert.AreEqual(new[] { 0, laid.Count }, shown.Select(one => one.Count).Distinct());
            var timing = new BoardTiming();
            float furthest = laid.Max(cell => Vector2.Distance(new Vector2(cell % 5, cell / 5), new Vector2(2, 1))) * timing.Spread;
            Assert.That(shown.First(one => one.Count > 0).Time, Is.EqualTo(furthest + Grass.LaidDelay).Within(2 * Frame));
        }

        /// <summary>箭头画在棋盘外面的那一边。换一关，多出来的收起来。</summary>
        [Test]
        public void Exits_and_births_are_marked_on_the_outer_side()
        {
            IEnumerable<(string, float)> Arrows() => Grass.GetComponentsInChildren<SpriteRenderer>().Select(arrow => (arrow.transform.parent.name.Substring(0, 5), Mathf.Round(arrow.bounds.center.y - root.position.y)));
            string[] board = { "???", "???", "???" };
            tweak = level => (level.ExitCells, level.BirthCells) = (new[] { 0, 7 }, new[] { 8 });
            Set(Laid(board));
            CollectionAssert.AreEquivalent(new[] { ("Exit(", 1f), ("Exit(", -3f), ("Birth", -2f) }, Arrows());
            tweak = null;
            Set(Laid(board));
            CollectionAssert.IsEmpty(Arrows());
        }

        // ---- 自己会动的 ----

        /// <summary>到了出口就缩小消失，不算死亡，上面的等它没了才掉。该补的那一只在出生格从小变大，换掉的等它长好才没有。</summary>
        [Test]
        public void One_that_reaches_the_exit_shrinks_and_the_next_one_grows()
        {
            Say('t', "turtle");
            goals = new[] { new Goal(KindOf("turtle"), CountKind.Exited, 2) };
            tweak = level => (level.ExitCells, level.BirthCells) = (new[] { 6 }, new[] { 2 });
            var sandbox = Set(Laid(new[] { "R.G", "t.B", "x.Y" }));
            Entity turtle = Main(falling, 3), red = Main(falling, 0), replaced = Main(falling, 2);
            PieceView view = ViewOf(turtle), old = ViewOf(replaced);
            Step(sandbox, 6);
            var timing = new BoardTiming();
            var leave = ActsOf(view, PieceAct.Leave).Single();
            Assert.AreEqual(timing.Shrink, leave.Seconds);
            CollectionAssert.IsEmpty(ActsOf(view, PieceAct.Die));
            Assert.That(leave.Time, Is.EqualTo(ActsOf(view, PieceAct.Land).Single().Time).Within(Frame));
            Assert.AreEqual(Main(falling, 6), red);
            Assert.GreaterOrEqual(DropsOf(red).Last().Start, leave.Time + leave.Seconds - Frame);

            var next = ViewOf(Main(falling, 2));
            Assert.AreEqual(KindOf("turtle"), falling.World.Get<Unit>(Main(falling, 2)).Piece);
            var (time, seconds) = ActsOf(next, PieceAct.Release).Single();
            Assert.AreEqual(timing.Grow, seconds);
            Assert.That(ActsOf(old, PieceAct.Die).Single().Time, Is.EqualTo(time + seconds).Within(Frame));
        }

        /// <summary>往上走的和上面的换位置，两颗同时动。</summary>
        [Test]
        public void One_that_climbs_trades_places_with_the_one_above()
        {
            Say('f', "frog");
            var sandbox = Set(Laid(new[] { "R..", "f..", "#.x" }));
            PieceView frog = ViewOf(Main(falling, 3)), red = ViewOf(Main(falling, 0));
            Step(sandbox, 8);
            Assert.AreEqual(ActsOf(frog, PieceAct.Move).Single(), ActsOf(red, PieceAct.Move).Single());
            Assert.AreEqual((frog, red), (ViewOf(Main(falling, 0)), ViewOf(Main(falling, 3))));
        }

        /// <summary>一条传送上的一起往前一格；最后一颗从尾巴上滑出去一格，同时从头的后面滑进来，不从中间横穿过去。壳里面看得见的跟着。</summary>
        [Test]
        public void The_last_one_on_a_belt_comes_back_in_at_the_head()
        {
            Say('b', "belt", With("开局朝向", Directions.Right));
            Say('t', "cart", Holding("fruit"));
            var sandbox = Set(Laid(new[] { "RG.t##", "#####x" }, ground: new[] { "bbbb..", "......" }));
            Entity last = Main(falling, 3), held = HeldIn(3), first = Main(falling, 0);
            Meet();
            int before = root.GetComponentsInChildren<PieceView>().Length;
            Assert.IsTrue(sandbox.Destroy(11).Legal);
            player.Play(falling.Events);
            float furthest = 0f;
            PieceView cart = ViewOf(last), inside = ViewOf(held);
            for (float time = Frame; player.Busy; time += Frame)
            {
                player.Advance(Frame);
                var at = cart.transform.localPosition;
                Assert.That(at.x, Is.InRange(-1f, 0f), "第 " + time + " 秒");
                Assert.AreEqual(0f, at.y);
                Assert.AreEqual(Vector3.one, cart.transform.localScale);
                var shown = root.GetComponentsInChildren<PieceView>();
                furthest = Mathf.Max(furthest, shown.Max(one => one.transform.localPosition.x));
                Assert.AreEqual((cart.transform.localPosition, cart.transform.localScale), (inside.transform.localPosition, inside.transform.localScale));
            }
            Assert.That(furthest, Is.InRange(3.5f, 5f), "从尾巴上滑出去");
            Assert.AreEqual(before - 1, root.GetComponentsInChildren<PieceView>().Length, "滑出去的收走了，只少了打掉的那一个箱子");
            Assert.AreEqual(Vector3.zero, cart.transform.localPosition);
            Assert.AreEqual(last, Main(falling, 0));
            Assert.AreEqual(new Vector3(1f, 0f), ViewOf(first).transform.localPosition);
        }

        /// <summary>蔓延的从同类那一格伸过来，不是扔过来的；它换掉的那颗等它到位才没有。</summary>
        [Test]
        public void One_that_spreads_stretches_out_of_its_neighbour()
        {
            Say('m', "bamboo");
            var sandbox = Set(Laid(new[] { "R..", "m..", "#.x" }));
            var red = ViewOf(Main(falling, 0));
            Step(sandbox, 8);
            var grown = Main(falling, 0);
            Assert.AreEqual(KindOf("bamboo"), falling.World.Get<Unit>(grown).Piece);
            var (time, seconds) = ActsOf(ViewOf(grown), PieceAct.Release).Single();
            Assert.AreEqual(new BoardTiming().Grow, seconds);
            CollectionAssert.IsEmpty(ActsOf(ViewOf(grown), PieceAct.Land));
            Assert.That(ActsOf(red, PieceAct.Die).Single().Time, Is.EqualTo(time + seconds).Within(Frame));
            var path = frames.Where(frame => frame.At.ContainsKey(grown)).Select(frame => frame.At[grown]).ToList();
            Assert.IsTrue(path.All(at => at.x == 0f && at.y >= 0f && at.y <= 1f), "没有离开这两格");
            Assert.AreEqual(new Vector2(0f, 1f), path.First());
        }

        // ---- 变成、藏着东西 ----

        /// <summary>变成别的，原地换掉，不缩小；自己离场的缩小消失，上面的等它没了才掉。</summary>
        [Test]
        public void Turning_into_another_happens_on_the_spot()
        {
            Say('s', "shut");
            Say('g', "guest");
            var sandbox = Set(Laid(new[] { "R..", "g.s", "x##" }));
            Entity shut = Main(falling, 5), red = Main(falling, 0);
            PieceView old = ViewOf(shut), guest = ViewOf(Main(falling, 3));
            Step(sandbox, 6);
            var made = ViewOf(Main(falling, 5));
            Assert.AreEqual(KindOf("open"), falling.World.Get<Unit>(Main(falling, 5)).Piece);
            CollectionAssert.IsEmpty(ActsOf(old, PieceAct.Leave));
            float turned = ActsOf(made, PieceAct.Appear).Single().Time;
            Assert.IsTrue(frames.All(frame => frame.At.ContainsKey(shut) == frame.Time < turned - Frame / 2f && frame.At.ContainsKey(Main(falling, 5)) != frame.At.ContainsKey(shut)));

            var leave = ActsOf(guest, PieceAct.Leave).Single();
            Assert.AreEqual(new BoardTiming().Shrink, leave.Seconds);
            Assert.GreaterOrEqual(DropsOf(red).Last().Start, leave.Time + leave.Seconds - Frame);
        }

        /// <summary>挨打拿出来，和挨打同时；回合结束时重新藏，一起变。</summary>
        [Test]
        public void What_is_hidden_is_found_with_the_hit_and_hidden_again_at_the_end()
        {
            Say('h', "hive", With("里面有东西", YesNo.Yes));
            Say('e', "hive");
            var sandbox = Set(Laid(new[] { "h.e", "#x#" }));
            var hive = ViewOf(Main(falling, 0));
            Hit(sandbox, 0);
            Assert.AreEqual(ActsOf(hive, PieceAct.Hurt).Single().Time, ActsOf(hive, PieceAct.Find).Single().Time);
            Step(sandbox, 4);
            var hidden = all.Where(one => one.Act == PieceAct.Hide).ToList();
            Assert.AreEqual(1, hidden.Count);
            Assert.IsTrue(falling.World.Get<Hides>(Main(falling, hidden[0].Piece == hive ? 0 : 2)).Has == YesNo.Yes);
        }

        /// <summary>里面的跑出去：跑一步搬动那么久，这一颗先空，到了那一颗里才有；跑完一轮再跑下一轮。</summary>
        [Test]
        public void What_hides_runs_one_round_after_another()
        {
            Say('s', "shrub", With("开局血量", 1), With("里面有东西", YesNo.Yes));
            Say('e', "shrub", With("开局血量", 1));
            var sandbox = Set(Laid(new[] { "seee#", "####x" }));
            Step(sandbox, 9);
            var runs = all.Where(one => one.Act == PieceAct.Run).ToList();
            var arrivals = all.Where(one => one.Act == PieceAct.Hide).ToList();
            Assert.Greater(runs.Count, 0);
            Assert.AreEqual(runs.Count, arrivals.Count);
            for (int i = 0; i < runs.Count; i++)
            {
                Assert.AreEqual(new BoardTiming().Move, runs[i].Seconds);
                Assert.That(arrivals[i].Time, Is.EqualTo(runs[i].Time + runs[i].Seconds).Within(Frame));
                if (i > 0) Assert.AreEqual((arrivals[i - 1].Piece, arrivals[i - 1].Time), (runs[i].Piece, runs[i].Time));
            }
            Assert.AreEqual(YesNo.Yes, falling.World.Get<Hides>(Main(falling, runs.Count)).Has);
        }
    }
}
