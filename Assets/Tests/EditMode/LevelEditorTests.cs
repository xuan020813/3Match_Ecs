using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Client;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Match3.LevelEditor;
using NUnit.Framework;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    /// <summary>关卡编辑器里和界面无关的部分：摆棋子的规矩、分层、撤销、检查，和存成文件再读回来。用一份临时的内容。</summary>
    public class LevelEditorTests
    {
        string root;
        LevelFiles files;
        LevelDraft draft;
        EditorLayers layers;
        PieceDef fruit, box, big, ice, snow, arrow, vault, machine, hole, stick, tall;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "match3-level-editor-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root + "/pieces");
            File.Copy(LevelFiles.UsualRoot + "/pieces/fruit.json", root + "/pieces/fruit.json");
            File.WriteAllText(root + "/rules.json", "{ \"匹配\": [{ \"形状\": [\"###\"], \"可旋转\": true, \"可镜像\": false }], \"替换\": [], \"组合\": [] }");
            Write("box", "棋子层", "1x1");
            Write("big", "棋子层", "2x2");
            Write("ice", "覆盖层", "1x1");
            Write("snow", "地面层", "1x1");
            var arrows = new Blueprint(GameComponents.All.Value(new PieceDirection()), GameComponents.All.Value(new PieceGroup()));
            var refs = new[] { new PieceDef("fruit", "水果", new Blueprint()), new PieceDef("arrow", "箭头", arrows) };
            File.WriteAllText(root + "/pieces/arrow.json", PieceFile.Write(refs[1], refs));
            var any = PieceSet.Of(new[] { PieceRef.To(0), PieceRef.To(1) });
            var all = GameComponents.All;
            File.WriteAllText(root + "/pieces/vault.json", PieceFile.Write(new PieceDef("vault", "宝库", new Blueprint(all.Value(new Health { Max = 9, Takes = DamageKinds.Match }),
                all.Value(new PieceGroup()), all.Value(new PieceGoal { Allowed = any }), all.Value(new Container { Allowed = any }), all.Value(new ColorHit()))), refs));
            Blueprint With(params ComponentValue[] values) => new Blueprint(values);
            var tough = all.Value(new Health { Max = 3, Takes = DamageKinds.Splash });
            foreach (var piece in new[]
            {
                new PieceDef("machine", "雪球机", With(tough, all.Value(new PieceGroup()), all.Value(new Producer { When = ProduceWhen.Emptied, Pieces = PieceSet.Of(new[] { PieceRef.To(0) }), Count = 1, Where = ProduceWhere.Anywhere }))),
                new PieceDef("hole", "兔子洞", With(tough, all.Value(new Hides { When = FindWhen.Struck, Next = HideNext.Again }))),
                new PieceDef("stick", "棍子", With(tough, all.Value(new PieceAxis { Options = Axes.Horizontal | Axes.Vertical }))),
                new PieceDef("tall", "长箭头", arrows, width: 1, height: 2),
            }) File.WriteAllText(root + "/pieces/" + piece.Id + ".json", PieceFile.Write(piece, refs));
            files = new LevelFiles(root);
            fruit = Piece("fruit");
            box = Piece("box");
            big = Piece("big");
            ice = Piece("ice");
            snow = Piece("snow");
            arrow = Piece("arrow");
            vault = Piece("vault");
            machine = Piece("machine");
            hole = Piece("hole");
            stick = Piece("stick");
            tall = Piece("tall");
            layers = new EditorLayers();
            draft = new LevelDraft(files.Pieces);
            draft.Resize(4, 4);
            draft.Spawns.Add(new Spawn { Piece = fruit, Weight = 1 });
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        /// <summary>血量最多 3，只吃溅射。</summary>
        void Write(string id, string layer, string size)
        {
            var health = GameComponents.All.Value(new Health { Max = 3, Takes = DamageKinds.Splash });
            int side = size == "2x2" ? 2 : 1;
            File.WriteAllText(root + "/pieces/" + id + ".json", PieceFile.Write(new PieceDef(id, id, new Blueprint(health), (Layer)Labels.Of(typeof(Layer)).Single(one => one.Name == layer).Value, side, side), new PieceDef[0]));
        }

        PieceDef Piece(string id) => files.Pieces.Single(piece => piece.Id == id);
        static OpeningField Field(string name) => GameComponents.All.FindOpening(name);
        static Opening Set(string name, object value, params Opening[] inner) => new Opening(Field(name), value, inner);
        PieceRef Ref(PieceDef piece) => PieceRef.To(files.IndexOf(piece));
        static Vector2Int At(int x, int y) => new Vector2Int(x, y);
        string Text => LevelFile.Write(draft.ToDef(), files.Pieces);

        string[] Rows() => Enumerable.Range(0, draft.Height).Select(y => string.Concat(Enumerable.Range(0, draft.Width).Select(x =>
            draft.At(At(x, y)).FirstOrDefault()?.Piece.Id[0] ?? "x.?"[(int)draft.GroundAt(At(x, y))]))).ToArray();

        // ---- 摆放 ----

        [Test]
        public void A_piece_replaces_what_it_covers_but_never_half_of_something()
        {
            Assert.IsTrue(draft.Put(box, At(1, 1)));
            Assert.IsTrue(draft.Put(big, At(1, 1)));
            CollectionAssert.AreEqual(new[] { "????", "?bb?", "?bb?", "????" }, Rows());
            Assert.AreEqual(1, draft.Pieces.Count);
            Assert.AreEqual("只盖住了big的一部分", draft.WhyNot(box, At(2, 2)));
            Assert.IsFalse(draft.Put(null, At(2, 2)), "随机的也一样");
            Assert.IsFalse(draft.Put(big, At(2, 0)));
            Assert.AreEqual("出了棋盘", draft.WhyNot(big, At(3, 0)));
            Assert.IsTrue(draft.Put(ice, At(2, 2)), "不同层互不影响");
            CollectionAssert.AreEqual(new[] { ice, big }, draft.At(At(2, 2)).Select(one => one.Piece));
        }

        /// <summary>朝左、朝右的横过来占。放、框着铺、转放好的那一颗，都照转过来以后的算。</summary>
        [Test]
        public void Cells_turn_with_the_facing()
        {
            Opening[] right = { Set("开局朝向", Directions.Right) }, down = { Set("开局朝向", Directions.Down) };
            Assert.AreEqual("出了棋盘", draft.WhyNot(tall, At(3, 0), right));
            Assert.IsNull(draft.WhyNot(tall, At(3, 0), down));
            Assert.IsNull(draft.WhyNot(tall, At(0, 3), right));
            Assert.AreEqual("出了棋盘", draft.WhyNot(tall, At(0, 3)));
            CollectionAssert.AreEqual(new[] { At(0, 0), At(2, 0) }, BoxTools.Tiles(new RectInt(0, 0, 4, 1), tall, right));
            CollectionAssert.IsEmpty(BoxTools.Paint(draft, layers, tall, right, new RectInt(0, 3, 4, 1)));
            CollectionAssert.AreEqual(new[] { "????", "????", "????", "tttt" }, Rows());
            Assert.AreEqual(2, draft.Pieces.Count);

            draft.Put(tall, At(1, 0), down);
            var one = draft.Pieces.Single(piece => piece.At == At(1, 0));
            string Turn(Directions side) => draft.Set(one, Field("开局朝向"), settings => PieceSettings.Set(settings, Field("开局朝向"), side));
            Assert.IsNull(Turn(Directions.Left));
            Assert.AreEqual(new RectInt(1, 0, 2, 1), one.Area);
            CollectionAssert.AreEqual(new[] { "?tt?", "?.??", "????", "tttt" }, Rows(), "转过去占的不再随机放，空出来的留着");

            draft.Put(box, At(1, 1));
            Assert.AreEqual("会压到box", Turn(Directions.Up));
            Assert.AreEqual((Directions.Left, new RectInt(1, 0, 2, 1)), (PieceSettings.FacingOf(tall, one.Settings), one.Area), "转不过去就什么也不变");
            draft.Put(tall, At(3, 0));
            one = draft.Pieces.Single(piece => piece.At == At(3, 0));
            Assert.AreEqual("出了棋盘", Turn(Directions.Right));
            var errors = new List<string>();
            LevelFile.Read(Text, "test", files.Pieces, errors);
            CollectionAssert.IsEmpty(errors.Where(error => error.Contains("放不下")), "编辑器里放得下的，读回来也放得下");
        }

        [Test]
        public void Digging_takes_the_whole_piece()
        {
            draft.Put(big, At(0, 0));
            draft.Put(ice, At(1, 1));
            draft.SetHole(At(1, 1), true);
            CollectionAssert.AreEqual(new[] { "..??", ".x??", "????", "????" }, Rows());
            Assert.AreEqual("下面有洞", draft.WhyNot(box, At(1, 1)));
            draft.SetHole(At(1, 1), false);
            Assert.IsTrue(draft.Put(box, At(1, 1)));
        }

        [Test]
        public void Resizing_keeps_the_top_left_and_drops_what_no_longer_fits()
        {
            draft.Put(box, At(0, 0));
            draft.Put(big, At(2, 2));
            draft.Resize(3, 5);
            CollectionAssert.AreEqual(new[] { "b??", "???", "???", "???", "???" }, Rows());
            draft.Resize(100, 0);
            Assert.AreEqual((LevelDraft.MostWidth, 1), (draft.Width, draft.Height));
        }

        // ---- 框选 ----

        [Test]
        public void A_box_is_cut_at_the_edge_and_shift_makes_it_a_line()
        {
            Assert.AreEqual(new RectInt(1, 0, 3, 3), BoxTools.Box(At(1, 2), At(9, -5), false, draft));
            Assert.AreEqual(new RectInt(1, 2, 3, 1), BoxTools.Box(At(1, 2), At(9, -5), true, draft));
            Assert.AreEqual(new RectInt(1, 0, 1, 3), BoxTools.Box(At(1, 2), At(2, -5), true, draft));
        }

        [Test]
        public void Tiles_fill_the_box_without_overlapping()
        {
            CollectionAssert.AreEqual(new[] { At(1, 0), At(3, 0) }, BoxTools.Tiles(new RectInt(1, 0, 5, 3), big));
            CollectionAssert.AreEqual(new[] { At(3, 3) }, BoxTools.Tiles(new RectInt(3, 3, 1, 1), big));
        }

        [Test]
        public void Layers_that_are_locked_or_hidden_stay_as_they_are()
        {
            draft.Put(box, At(0, 0));
            draft.Put(ice, At(0, 0));
            var (cells, main, cover) = (layers.All[0], layers.All[1], layers.All[2]);

            cover.Locked = true;
            CollectionAssert.AreEqual(new[] { "「覆盖层」锁着" }, BoxTools.Erase(draft, layers, new RectInt(0, 0, 2, 1)));
            CollectionAssert.AreEqual(new[] { "i.??", "????", "????", "????" }, Rows(), "同一格里锁着的留下，别的照擦");
            CollectionAssert.AreEqual(new[] { "「覆盖层」锁着" }, BoxTools.Paint(draft, layers, ice, new Opening[0], new RectInt(1, 0, 1, 1)));
            cover.Locked = false;

            main.Hidden = true;
            draft.Put(box, At(0, 0));
            CollectionAssert.IsEmpty(BoxTools.Erase(draft, layers, new RectInt(0, 0, 4, 1)));
            CollectionAssert.AreEqual(new[] { "b.??", "????", "????", "????" }, Rows(), "藏着的擦不到，也不提醒");
            main.Hidden = false;

            cells.Locked = true;
            CollectionAssert.AreEqual(new[] { "「格子」锁着" }, BoxTools.Destroy(draft, layers, new RectInt(0, 0, 1, 1)));
            cells.Locked = false;
            BoxTools.Destroy(draft, layers, new RectInt(0, 0, 1, 1));
            CollectionAssert.AreEqual(new[] { "x.??", "????", "????", "????" }, Rows());
        }

        [Test]
        public void The_eraser_only_touches_the_layer_on_top()
        {
            draft.Put(box, At(0, 0));
            draft.Put(ice, At(0, 0));
            Assert.IsTrue(layers.Press("F4"));
            BoxTools.Erase(draft, layers, new RectInt(0, 0, 4, 4));
            CollectionAssert.AreEqual(new[] { "b???", "????", "????", "????" }, Rows());
            Assert.IsTrue(layers.Press("F4"), "再按一次回到全部");
            Assert.IsNull(layers.Focus);
            Assert.IsFalse(layers.Press("F6"), "没有自定义层");
        }

        [Test]
        public void A_custom_layer_is_added_to_the_usual_one()
        {
            EditorLayer Mine() => new EditorLayer("mine", "箱子", "◇", true, piece => piece == box);
            layers.SetCustom(new[] { Mine() });
            layers.All[5].Locked = true;
            Assert.AreEqual("「箱子」锁着", layers.WhyNot(box));
            Assert.IsNull(layers.WhyNot(big));
            Assert.IsTrue(layers.Press("F6"));
            Assert.IsTrue(layers.InFocus(box) && !layers.InFocus(big));
            layers.SetCustom(new[] { Mine() });
            Assert.IsTrue(layers.Locked(box) && !layers.InFocus(big), "重新读配置以后，状态还在");
            layers.SetCustom(new EditorLayer[0]);
            Assert.IsNull(layers.Focus);
        }

        /// <summary>地面和上面的互不影响：不占随机的格子，点选、橡皮都排在最下面。</summary>
        [Test]
        public void The_ground_lies_under_everything_else()
        {
            Assert.IsTrue(draft.Put(snow, At(0, 0)));
            Assert.AreEqual(Ground.Random, draft.GroundAt(At(0, 0)), "上面还是随机的");
            draft.Put(box, At(1, 0));
            draft.Put(snow, At(1, 0));
            draft.Put(ice, At(1, 0));
            CollectionAssert.AreEqual(new[] { ice, box, snow }, draft.At(At(1, 0)).Select(one => one.Piece));

            var picker = new Picker();
            string Click(int x) { picker.Click(draft, layers, At(x, 0)); return !picker.TryGet(draft, layers, out var one) ? "" : one == null ? "?" : one.Piece.Id; }
            CollectionAssert.AreEqual(new[] { "?", "snow", "?" }, new[] { Click(0), Click(0), Click(0) });

            Assert.IsTrue(layers.Press("F11"));
            Assert.AreEqual("地面层", layers.Focus.Name);
            BoxTools.Erase(draft, layers, new RectInt(1, 0, 1, 1));
            CollectionAssert.AreEqual(new[] { ice, box }, draft.At(At(1, 0)).Select(one => one.Piece));

            var read = new LevelDraft(files.Pieces);
            read.Load(files.ConfigOf("a", Text).Level);
            CollectionAssert.AreEqual(new[] { snow }, read.At(At(0, 0)).Select(one => one.Piece));
            Assert.AreEqual(Ground.Random, read.GroundAt(At(0, 0)));
            Assert.IsEmpty(files.Check(draft, Text).Where(issue => issue.Stops));
        }

        // ---- 撤销、文件 ----

        [Test]
        public void Every_edit_can_be_undone()
        {
            var session = LevelSession.New(files, "a", draft);
            Assert.IsFalse(session.Dirty);
            Assert.IsTrue(session.Edit("画", level => level.Put(box, At(0, 0))));
            Assert.IsFalse(session.Edit("没有变化", level => level.Put(box, At(0, 0))));
            Assert.IsTrue(session.Edit("步数", level => level.Moves = 5));
            Assert.AreEqual("步数", session.UndoName);
            Assert.IsTrue(session.Undo() && session.Undo());
            Assert.IsFalse(session.Undo() || session.Dirty);
            Assert.IsTrue(session.Redo());
            Assert.AreEqual(1, session.Draft.Pieces.Count);
            Assert.AreEqual(30, session.Draft.Moves);
            session.Edit("另一条路", level => level.Moves = 7);
            Assert.IsNull(session.RedoName);
        }

        /// <summary>存下来的和读回来的一样，每一颗单独设的也在，开一局就是那个血量。</summary>
        [Test]
        public void What_is_saved_is_what_is_played()
        {
            draft.Put(box, At(0, 3), new[] { Set("开局血量", 2) });
            draft.Put(box, At(1, 3));
            draft.Put(ice, At(1, 3), new[] { Set("开局血量", 1) });
            draft.Put(fruit, At(2, 3), new[] { Set("开局颜色", (int)Colors.Green) });
            CollectionAssert.IsEmpty(files.Check(draft, Text));

            var session = LevelSession.New(files, "a", draft);
            session.Save();
            var problems = new List<string>();
            var again = LevelSession.Open(files, "a", problems);
            CollectionAssert.IsEmpty(problems);
            Assert.AreEqual(session.Text, again.Text);
            Assert.IsFalse(again.Dirty);
            CollectionAssert.AreEqual(new[] { "a" }, files.Ids());

            var state = new BoardRunner().NewGame(files.ConfigOf("a", again.Text), 1);
            int Health(Layer layer, int cell) => state.World.Get<Health>(state.Board.At(layer, cell)).Current;
            Assert.AreEqual((2, 3, 1), (Health(Layer.Main, 12), Health(Layer.Main, 13), Health(Layer.Cover, 13)));
            Assert.AreEqual(Colors.Green, state.World.Get<PieceColor>(state.Board.At(Layer.Main, 14)).Value);
        }

        /// <summary>什么都写了的一关，打开再存、改了别处、撤销以后，都和原来一样。</summary>
        [Test]
        public void Changing_one_thing_leaves_the_rest_as_it_is()
        {
            draft.Put(arrow, At(0, 0), new[] { Set("组号", 12), Set("开局朝向", (int)Directions.Left) });
            draft.Put(arrow, At(1, 0));
            var inside = new Opening(GameComponents.All.FindOpening("里面装着"), PieceRef.To(files.Pieces.ToList().IndexOf(fruit)), new[] { Set("开局颜色", (int)Colors.Red) });
            draft.Put(vault, At(2, 0), new[] { Set("组号", 12), new Opening(GameComponents.All.FindOpening("颜色次数"), new ColorCounts { Red = 2, Blue = 1 }), inside });
            var level = draft.ToDef();
            level.ExitCells = new[] { 12, 14 };
            level.BirthCells = new[] { 0, 3 };
            level.WaterCells = new[] { 5, 6, 7 };
            int kind = files.Pieces.ToList().IndexOf(fruit), target = files.Pieces.ToList().IndexOf(arrow);
            level.Goals = new[] { new Goal(kind, CountKind.Cleared, 20, Colors.Red | Colors.Blue), new Goal(target, CountKind.Cleared, Goal.All), Goal.AllWatered };
            level.Groups = new[] { new GroupGoal(12, new[] { new Collect(kind, 5, Colors.Green), new Collect(target, 1) }) };
            string text = LevelFile.Write(level, files.Pieces);
            files.Write("a", text);

            var problems = new List<string>();
            var session = LevelSession.Open(files, "a", problems);
            CollectionAssert.IsEmpty(problems);
            Assert.AreEqual(text, session.Text);
            session.Edit("步数", one => one.Moves = 7);
            Assert.AreEqual(text.Replace("\"步数\": 30", "\"步数\": 7"), session.Text);
            session.Undo();
            session.Save();
            Assert.AreEqual(text, files.TextOf("a"));

            // 格子没了，标记跟着没。变窄以后，留下的还在原来那一格。
            session.Edit("挖", one => one.SetHole(At(2, 1), true));
            session.Edit("变窄", one => one.Resize(3, 4));
            var now = session.Draft.ToDef();
            CollectionAssert.AreEqual(new[] { 9, 11 }, now.ExitCells);
            CollectionAssert.AreEqual(new[] { 0 }, now.BirthCells);
            CollectionAssert.AreEqual(new[] { 4 }, now.WaterCells);
            CollectionAssert.IsEmpty(files.Check(session.Draft, session.Text).Where(issue => issue.Stops));
        }

        [Component("装东西的")]
        struct Holder
        {
            [Opening("各种颜色几次", "没有")] public ColorCounts Counts;
            [Opening("里面是", "空的")] public PieceRef Inside;
        }

        /// <summary>列出来的都设得了、读得进；设得不一样的，图标各画各的。</summary>
        [Test]
        public void Only_what_can_be_set_is_listed()
        {
            var set = new ComponentSet().Add<Holder>();
            var component = set.Value(new Holder());
            OpeningField counts = set.FindOpening("各种颜色几次"), inside = set.FindOpening("里面是");
            Assert.IsTrue(PieceSettings.HasChoice(component, counts) && PieceSettings.HasChoice(component, inside), "没有限制的，都能设");

            string[] Listed(PieceDef piece) => PieceSettings.ChoicesOf(piece).Select(one => one.Field.Name).ToArray();
            CollectionAssert.AreEquivalent(new[] { "组号", "开局朝向" }, Listed(arrow));
            CollectionAssert.AreEquivalent(new[] { "开局血量", "组号", "里面装着", "颜色次数" }, Listed(vault));
            CollectionAssert.AreEquivalent(new[] { "开局血量", "组号", "一共能放几个" }, Listed(machine));
            CollectionAssert.AreEquivalent(new[] { "开局血量", "里面有东西", "每回合藏几颗" }, Listed(hole));
            CollectionAssert.AreEquivalent(new[] { "开局颜色" }, Listed(fruit), "血量最多 1，没有什么可选");
            Assert.IsFalse(PieceSettings.HasChoice(GameComponents.All.Value(new Producer { When = ProduceWhen.Cleared }), Field("一共能放几个")), "只有「打空时」的才有总数");
            Assert.IsFalse(PieceSettings.HasChoice(GameComponents.All.Value(new Hides()), Field("每回合藏几颗")));
            Assert.IsTrue(PieceSettings.HasChoice(GameComponents.All.Value(new Hides()), Field("里面有东西")));
            Assert.IsFalse(PieceSettings.HasChoice(GameComponents.All.Value(new Container()), Field("里面装着")), "什么都不能装");

            Opening In(PieceDef piece, params Opening[] inner) => new Opening(inside, PieceRef.To(files.Pieces.ToList().IndexOf(piece)), inner);
            Opening red = Set("开局颜色", (int)Colors.Red), green = Set("开局颜色", (int)Colors.Green);
            var settings = new[] { new Opening(counts, new ColorCounts { Red = 2, Blue = 1 }), In(fruit, red) };
            draft.Put(box, At(0, 0), settings);
            var kept = new LevelDraft(files.Pieces);
            kept.Load(draft.Clone().ToDef());
            CollectionAssert.AreEqual(settings, kept.Pieces.Single().Settings);

            var keys = new[]
            {
                new Opening[0], settings, new[] { settings[0] }, new[] { new Opening(counts, new ColorCounts { Red = 1, Blue = 2 }) },
                new[] { In(fruit) }, new[] { In(fruit, green) }, new[] { In(box) }, new[] { Set("组号", 1) }, new[] { Set("组号", 2) },
            }.Select(BoardStage.KeyOf).ToList();
            CollectionAssert.AllItemsAreUnique(keys);
            Assert.AreEqual(keys[1], BoardStage.KeyOf(settings.Reverse()), "先后不算");
        }

        /// <summary>朝哪边总是画出来，没有单独设就是朝上。组号、颜色次数、每回合藏几颗不写在右下角。</summary>
        [Test]
        public void A_piece_shows_what_was_set_for_it()
        {
            var parent = new GameObject("Stage test");
            try
            {
                var board = new GameObject("Board").AddComponent<BoardView>();
                board.transform.SetParent(parent.transform);
                var stage = new BoardStage(files, board, files.Pieces.Select(_ => new GameObject("View") { transform = { parent = parent.transform } }.AddComponent<PieceView>()).ToArray());
                string Badge(PieceDef piece, params Opening[] settings) { draft.Put(piece, At(0, 0), settings); return string.Join(" ", stage.BadgesOf(draft.At(At(0, 0)).Single())); }
                Assert.AreEqual("上", Badge(arrow));
                Assert.AreEqual("左", Badge(arrow, Set("组号", 3), Set("开局朝向", (int)Directions.Left)));
                Assert.AreEqual("?", Badge(vault), "颜色次数开局才随机分");
                Assert.AreEqual("水果", Badge(vault, Set("颜色次数", new ColorCounts { Red = 2 }), Set("里面装着", Ref(fruit))));
                Assert.AreEqual("有", Badge(hole, Set("里面有东西", YesNo.Yes), Set("每回合藏几颗", 2)));
                Assert.AreEqual("12", Badge(machine, Set("一共能放几个", 12)));
                Assert.AreEqual("?", Badge(fruit));
                Assert.AreEqual("2", Badge(box, Set("开局血量", 2)));
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [Test]
        public void Saving_under_a_new_id_leaves_the_old_file_alone()
        {
            var session = LevelSession.New(files, "a", draft);
            session.Save();
            string before = files.TextOf("a");
            session.Edit("画", level => level.Put(box, At(0, 0)));
            session.SaveAs("b", "第二关");
            session.Undo();
            session.Save();
            Assert.AreEqual(("b", before), (session.Id, files.TextOf("a")));
            StringAssert.StartsWith("已经有编号是 b", files.ProblemWithId("b"));
            Assert.IsNotNull(files.ProblemWithId("第三关"));
            Assert.IsNull(files.ProblemWithId("c"));
        }

        [Test]
        public void Changes_made_elsewhere_are_noticed_before_saving()
        {
            var session = LevelSession.New(files, "a", draft);
            session.Save();
            session.Edit("画", level => level.Put(box, At(0, 0)));
            Assert.IsFalse(session.ChangedOutside);
            files.Write("a", files.TextOf("a").Replace("30", "31"));
            Assert.IsTrue(session.ChangedOutside);
            session.Save();
            Assert.IsFalse(session.ChangedOutside);
        }

        /// <summary>没存就退出，下次还在；存过了就不留。</summary>
        [Test]
        public void An_unsaved_draft_comes_back()
        {
            string kept = root + "/kept/draft.json";
            var session = LevelSession.New(files, "a", draft);
            session.Save();
            session.Keep(kept);
            Assert.IsFalse(File.Exists(kept));
            session.Edit("画", level => { level.Put(box, At(0, 0)); level.Spawns.Clear(); });   // 有 ? 又没有补充，存不了，但不能丢
            session.Keep(kept);

            var problems = new List<string>();
            var back = LevelSession.Restore(files, kept, problems);
            Assert.AreEqual(("a", session.Text, true, true, false), (back.Id, back.Text, back.Dirty, back.HasFile, back.ChangedOutside));
            back.Edit("补上", level => level.Spawns.Add(new Spawn { Piece = fruit, Weight = 1 }));
            back.Save();
            back.Keep(kept);
            Assert.IsNull(LevelSession.Restore(files, kept, problems));
        }

        // ---- 目标 ----

        /// <summary>存一遍再打开，什么都没少，而且读得进。</summary>
        void SavesAsItIs(LevelSession session)
        {
            session.Save();
            var problems = new List<string>();
            Assert.AreEqual(session.Text, LevelSession.Open(files, session.Id, problems).Text);
            CollectionAssert.IsEmpty(problems);
        }

        [Test]
        public void Goals_can_be_added_changed_moved_and_undone()
        {
            var session = LevelSession.New(files, "a", draft);
            string[] Goals() => session.Draft.Goals.Select(goal => (goal.OfCells ? "草" : files.Pieces[goal.Piece].Id) + goal.Count + (goal.Colors == Colors.None ? "" : " " + goal.Colors)).ToArray();
            session.Edit("画", level => level.Put(box, At(0, 0)));
            session.Edit("加", level => level.Goals.Add(new Goal(files.IndexOf(fruit), CountKind.Cleared, 40)));
            session.Edit("加", level => level.Goals.Add(new Goal(files.IndexOf(box), CountKind.HealthLost, Goal.All)));
            session.Edit("加", level => level.Goals.Add(Goal.AllWatered));
            session.Edit("改", level => level.Goals[0] = new Goal(files.IndexOf(fruit), CountKind.Cleared, 40, Colors.Red | Colors.Blue));
            session.Edit("下移", level => LevelDraft.Move(level.Goals, 0, 1));
            CollectionAssert.AreEqual(new[] { "box0", "fruit40 Red, Blue", "草0" }, Goals());
            SavesAsItIs(session);

            session.Undo();
            session.Undo();
            CollectionAssert.AreEqual(new[] { "fruit40", "box0", "草0" }, Goals());
            for (int i = 0; i < 3; i++) session.Undo();
            CollectionAssert.IsEmpty(Goals());
            for (int i = 0; i < 5; i++) session.Redo();
            CollectionAssert.AreEqual(new[] { "box0", "fruit40 Red, Blue", "草0" }, Goals());
        }

        /// <summary>能怎么计、能不能写「全部」，都是读关卡的说了算。</summary>
        [Test]
        public void How_a_goal_can_be_counted_comes_from_the_rules()
        {
            string[] Kinds(PieceDef piece) => files.CountKindsOf(files.IndexOf(piece), draft).Select(kind => kind.Name).ToArray();
            CollectionAssert.AreEqual(new[] { "消除", "扣血", "挨打" }, Kinds(fruit));
            CollectionAssert.AreEqual(new[] { "消除" }, Kinds(arrow), "没有血量");
            CollectionAssert.AreEqual(new[] { "消除", "扣血", "挨打", "拿出" }, Kinds(hole));

            StringAssert.Contains("「补充」里还会掉下来", files.WhyNot(new Goal(files.IndexOf(fruit), CountKind.Cleared, Goal.All), draft));
            Assert.IsNull(files.WhyNot(new Goal(files.IndexOf(box), CountKind.Cleared, Goal.All), draft));
            Assert.IsNotNull(files.WhyNot(new Goal(files.IndexOf(box), CountKind.Struck, Goal.All), draft), "挨打数不出一共几下");
            draft.Spawns.Clear();
            Assert.IsNull(files.WhyNot(new Goal(files.IndexOf(fruit), CountKind.Cleared, Goal.All), draft));

            // 换成别的棋子、别的计法，不合适的跟着换。
            Assert.AreEqual(new Goal(files.IndexOf(box), CountKind.Cleared, 7), files.Fit(new Goal(files.IndexOf(box), CountKind.Found, 7, Colors.Red), draft, 20));
            Assert.AreEqual(new Goal(files.IndexOf(box), CountKind.Struck, 20), files.Fit(new Goal(files.IndexOf(box), CountKind.Struck, Goal.All), draft, 20));
        }

        /// <summary>场上有吃别的棋子的链条，有「编号」的才能计「被吃掉」。</summary>
        [Test]
        public void Only_what_a_chain_can_eat_is_counted_as_eaten()
        {
            Assert.IsFalse(files.CountKindsOf(files.IndexOf(arrow), draft).Any(kind => kind.Kind == CountKind.Eaten));
            var all = GameComponents.All;
            var eater = new PieceDef("eater", "收割机", new Blueprint(all.Value(new Health { Max = 1, Takes = DamageKinds.Match, KeepsHealth = YesNo.Yes }), all.Value(new PieceGroup()), all.Value(new Chain { Kind = ChainKind.HeadWalks })));
            File.WriteAllText(root + "/pieces/eater.json", PieceFile.Write(eater, new PieceDef[0]));
            files = new LevelFiles(root);
            draft = new LevelDraft(files.Pieces);
            Assert.IsTrue(files.CountKindsOf(files.IndexOf(Piece("arrow")), draft).Any(kind => kind.Kind == CountKind.Eaten));
            Assert.IsFalse(files.CountKindsOf(files.IndexOf(Piece("fruit")), draft).Any(kind => kind.Kind == CountKind.Eaten));
        }

        // ---- 标记 ----

        [Test]
        public void Cells_are_marked_and_the_mark_is_undone_in_one_step()
        {
            var session = LevelSession.New(files, "a", draft);
            session.Edit("画", level => { level.Put(box, At(0, 0)); level.Put(snow, At(3, 0)); level.SetHole(At(2, 0), true); });
            List<string> failed = null;
            session.Edit("标", level => failed = BoxTools.Paint(level, layers, CellMark.Water, new RectInt(0, 0, 4, 2)));
            CollectionAssert.AreEqual(new[] { "这里是洞", "地面上铺着snow" }, failed);
            Assert.AreEqual(6, session.Draft.Cells(CellMark.Water).Count());
            Assert.AreEqual(box, session.Draft.At(At(0, 0)).Single().Piece, "上面的棋子不动");
            session.Edit("标", level => BoxTools.Paint(level, layers, CellMark.Exit, new RectInt(0, 0, 1, 1)));
            Assert.IsTrue(session.Draft.Has(CellMark.Exit, At(0, 0)) && session.Draft.Has(CellMark.Water, At(0, 0)), "一格可以有两种");
            Assert.AreEqual("有水的格子铺不了地面", session.Draft.WhyNot(snow, At(0, 0)));
            Assert.IsFalse(session.Draft.Put(snow, At(0, 0)));
            SavesAsItIs(session);

            session.Undo();
            Assert.IsFalse(session.Draft.Has(CellMark.Exit, At(0, 0)));
            session.Undo();
            Assert.AreEqual(0, session.Draft.Cells(CellMark.Water).Count());
        }

        [Test]
        public void The_eraser_takes_marks_too_unless_another_layer_is_on_top()
        {
            var all = new RectInt(0, 0, 4, 4);
            void Fill() { draft.Put(box, At(0, 0)); BoxTools.Paint(draft, layers, CellMark.Birth, new RectInt(0, 0, 2, 1)); }
            (int, int) Left() => (draft.Pieces.Count, draft.Cells(CellMark.Birth).Count());

            Fill();
            Assert.IsTrue(layers.Press("F12"));
            Assert.AreEqual("标记", layers.Focus.Name);
            BoxTools.Erase(draft, layers, all);
            Assert.AreEqual((1, 0), Left(), "置顶时只擦标记");
            Fill();
            layers.Press("F3");
            BoxTools.Erase(draft, layers, all);
            Assert.AreEqual((0, 2), Left(), "别的层置顶时不碰标记");
            layers.ShowAll();
            Fill();
            BoxTools.Erase(draft, layers, all);
            Assert.AreEqual((0, 0), Left());

            Fill();
            layers.Marks.Locked = true;
            CollectionAssert.AreEqual(new[] { "「标记」锁着", "「标记」锁着" }, BoxTools.Erase(draft, layers, all));
            CollectionAssert.AreEqual(new[] { "「标记」锁着" }, BoxTools.Paint(draft, layers, CellMark.Exit, new RectInt(3, 3, 1, 1)));
            Assert.AreEqual((0, 2), Left());
            layers.Marks.Locked = false;
            layers.Marks.Hidden = true;
            CollectionAssert.IsEmpty(BoxTools.Erase(draft, layers, all));
            Assert.AreEqual((0, 2), Left(), "藏着的擦不到，也不提醒");
        }

        // ---- 一组一组的 ----

        /// <summary>一组写了要收集什么，删到最后一颗时要求一起去掉，撤销能回来：不然这一关存不了盘。</summary>
        [Test]
        public void The_last_piece_of_a_group_takes_its_wish_along()
        {
            var session = LevelSession.New(files, "a", draft);
            session.Edit("画", level => { level.Put(vault, At(0, 0), new[] { Set("组号", 1) }); level.Put(vault, At(1, 0), new[] { Set("组号", 1) }); });
            CollectionAssert.AreEqual(new[] { 1 }, session.Draft.Groups.Select(group => group.Group), "自动多出这一组");
            var found = files.Check(session.Draft, session.Text).Single();
            Assert.IsTrue(found.Stops);
            StringAssert.StartsWith("1 组还没有写要收集什么", found.Text);
            CollectionAssert.AreEqual(new[] { At(0, 0), At(1, 0) }, found.Cells);

            session.Edit("收集", level => level.SetCollects(1, new[] { new Collect(files.IndexOf(fruit), 10, Colors.Red) }));
            CollectionAssert.IsEmpty(files.Check(session.Draft, session.Text).Where(issue => issue.Stops));
            SavesAsItIs(session);
            session.Edit("擦", level => level.Remove(level.Pieces[0]));
            Assert.AreEqual(1, session.Draft.CollectsOf(1).Count);
            session.Edit("擦", level => level.Remove(level.Pieces[0]));
            Assert.IsNull(session.Draft.CollectsOf(1));
            SavesAsItIs(session);
            session.Undo();
            Assert.AreEqual(new Collect(files.IndexOf(fruit), 10, Colors.Red), session.Draft.CollectsOf(1).Single());
            session.Redo();
            session.Edit("再画", level => level.Put(vault, At(0, 0), new[] { Set("组号", 1) }));
            CollectionAssert.IsEmpty(session.Draft.CollectsOf(1), "新画的不接着用以前的要求");
        }

        [Test]
        public void Groups_keep_the_order_they_were_put_in()
        {
            var session = LevelSession.New(files, "a", draft);
            session.Edit("画", level =>
            {
                foreach (int group in new[] { 1, 2, 4 }) level.Put(vault, At(group - 1, 0), new[] { Set("组号", group) });
                level.Put(arrow, At(0, 1), new[] { Set("组号", 6) });
                level.Put(vault, At(1, 1), new[] { Set("组号", 2), Set("里面装着", Ref(arrow), Set("组号", 3)) });
            });
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 6 }, session.Draft.UsedGroups, "里面装着的也算");
            Assert.AreEqual(5, session.Draft.NextGroup);
            CollectionAssert.AreEqual(new[] { (vault, 2) }, session.Draft.CollectorsIn(2));
            CollectionAssert.AreEquivalent(new[] { fruit, arrow }, session.Draft.CollectableBy(2));
            foreach (int group in new[] { 1, 2, 4 }) session.Edit("收集", level => level.SetCollects(group, new[] { new Collect(files.IndexOf(fruit), group) }));
            session.Edit("上移", level => level.MoveGroup(4, -1));
            CollectionAssert.AreEqual(new[] { 1, 4, 2 }, session.Draft.Groups.Select(group => group.Group));
            SavesAsItIs(session);
            CollectionAssert.AreEqual(new[] { 1, 4, 2 }, files.ConfigOf("a", session.Text).Level.Groups.Select(group => group.Group));

            // 换了组号，旧的那一组没有了，要求跟着去掉。
            session.Edit("换", level => level.Set(level.At(At(0, 0)).Single(), Field("组号"), settings => PieceSettings.Set(settings, Field("组号"), 5)));
            CollectionAssert.AreEqual(new[] { 4, 2, 5 }, session.Draft.Groups.Select(group => group.Group));
            session.Undo();
            CollectionAssert.AreEqual(new[] { 1, 4, 2 }, session.Draft.Groups.Select(group => group.Group));
        }

        /// <summary>写得不一样关卡就读不进，所以改一颗，合用的都跟着改。</summary>
        [Test]
        public void Pieces_that_share_a_number_change_together()
        {
            var session = LevelSession.New(files, "a", draft);
            int?[] Values(string name, PieceDef piece) => session.Draft.Pieces.Where(one => one.Piece == piece).OrderBy(one => one.At.x).Select(one => PieceSettings.Of(one.Settings, Field(name)) is object value ? (int)value : (int?)null).ToArray();
            void Change(int x, string name, object value) => session.Edit("设", level => level.Set(level.At(At(x, 0)).Single(), Field(name), settings => PieceSettings.Set(settings, Field(name), value)));
            const string Total = "一共能放几个", Hidden = "每回合藏几颗";

            session.Edit("画", level => { foreach (int x in new[] { 0, 1, 2 }) level.Put(machine, At(x, 0), new[] { Set("组号", x < 2 ? 1 : 2) }); });
            Change(1, Total, 12);
            CollectionAssert.AreEqual(new int?[] { 12, 12, null }, Values(Total, machine), "只有同一组的");
            session.Undo();
            CollectionAssert.AreEqual(new int?[] { null, null, null }, Values(Total, machine));
            session.Redo();
            Change(2, "组号", 1);
            CollectionAssert.AreEqual(new int?[] { 12, 12, 12 }, Values(Total, machine), "后来的跟着这一组");
            session.Edit("画", level => level.Put(machine, At(3, 0), new[] { Set("组号", 1) }));
            CollectionAssert.AreEqual(new int?[] { 12, 12, 12, 12 }, Values(Total, machine));
            Change(0, Total, null);
            CollectionAssert.AreEqual(new int?[] { null, null, null, null }, Values(Total, machine));
            SavesAsItIs(session);

            session.Edit("画", level => { foreach (int x in new[] { 0, 1 }) level.Put(hole, At(x, 0), new[] { Set("里面有东西", YesNo.Yes) }); });
            Change(0, Hidden, 2);
            CollectionAssert.AreEqual(new int?[] { 2, 2 }, Values(Hidden, hole));
            session.Edit("画", level => level.Put(hole, At(2, 0), new[] { Set(Hidden, 3) }));
            CollectionAssert.AreEqual(new int?[] { 3, 3, 3 }, Values(Hidden, hole), "拿着的笔刷自己写了，别的跟它");
            CollectionAssert.AreEqual(new int?[] { 1, 1, null }, Values("里面有东西", hole), "里面有没有东西各管各的");
            SavesAsItIs(session);
        }

        // ---- 单独设 ----

        [Test]
        public void What_is_inside_has_its_own_settings()
        {
            var session = LevelSession.New(files, "a", draft);
            session.Edit("画", level =>
            {
                level.Put(vault, At(0, 0), new[] { Set("组号", 1), Set("颜色次数", new ColorCounts { Red = 2, Yellow = 1, Green = 2, Blue = 1 }), Set("里面装着", Ref(fruit), Set("开局颜色", Colors.Red)) });
                level.Put(vault, At(1, 0), new[] { Set("组号", 1), Set("里面装着", Ref(arrow), Set("组号", 7), Set("开局朝向", Directions.Down)) });
                level.Put(stick, At(2, 0), new[] { Set("开局方向", Axes.Vertical) });
                level.Put(arrow, At(3, 0), new[] { Set("开局朝向", Directions.Right) });
            });
            session.Edit("收集", level => level.SetCollects(1, new[] { new Collect(files.IndexOf(arrow), 2) }));
            CollectionAssert.IsEmpty(files.Check(session.Draft, session.Text).Where(issue => issue.Stops));
            SavesAsItIs(session);
            StringAssert.Contains("\"里面装着\": { \"棋子\": \"fruit\", \"开局颜色\": \"红\" }", session.Text);
        }

        /// <summary>四向顺时针转，没有设就是朝上；横竖照按钮的先后，随机也算一个。</summary>
        [Test]
        public void R_turns_to_the_next_direction()
        {
            string Turned(PieceDef piece, string name, int times)
            {
                var settings = new List<Opening> { Set("开局血量", 2) };
                var seen = new List<string>();
                for (int i = 0; i < times; i++)
                {
                    Assert.IsTrue(PieceSettings.Turn(piece, settings));
                    seen.Add(PieceSettings.Of(settings, Field(name))?.ToString() ?? "-");
                    Assert.AreEqual(2, PieceSettings.Of(settings, Field("开局血量")), "别的不动");
                }
                return string.Join(" ", seen);
            }
            Assert.AreEqual("Right Down Left - Right", Turned(arrow, "开局朝向", 5));
            Assert.AreEqual("Horizontal Vertical - Horizontal", Turned(stick, "开局方向", 4));

            var up = new List<Opening> { Set("开局朝向", Directions.Up) };
            PieceSettings.Turn(arrow, up);
            Assert.AreEqual(Directions.Right, PieceSettings.FacingOf(arrow, up), "写明了朝上的也一样");
            Assert.IsFalse(PieceSettings.Turn(fruit, new List<Opening>()));
            Assert.AreEqual(Directions.None, PieceSettings.FacingOf(fruit, new Opening[0]));
        }

        /// <summary>刚选「自己写」时，开放的颜色轮着来，加起来正好是血量，所以马上就能存。</summary>
        [Test]
        public void Color_counts_start_out_adding_up_to_the_health()
        {
            Assert.AreEqual(new ColorCounts { Red = 3, Green = 2 }, PieceSettings.SpreadCounts(Colors.Red | Colors.Green, 5));
            Assert.AreEqual(9, PieceSettings.HealthOf(vault, new Opening[0]));
            Assert.AreEqual(4, PieceSettings.HealthOf(vault, new[] { Set("开局血量", 4) }));
        }

        // ---- 检查 ----

        [Test]
        public void Problems_say_where_they_are()
        {
            draft.Put(box, At(2, 1), new[] { Set("开局血量", 4) });
            var found = files.Check(draft, Text).Single(issue => issue.Text.Contains("开局血量"));
            Assert.IsTrue(found.Stops);
            Assert.AreEqual("关卡 的「图例」：box的「开局血量」要在 1 到 3 之间", found.Text);

            string text = Text.Replace("\"开局血量\": 4", "\"开局血量\": 2").Replace("\"box\"", "\"ice\"");
            found = files.Check(draft, text).Single();
            Assert.AreEqual("关卡：第 2 行第 3 格的ice不在这一层", found.Text);
            CollectionAssert.AreEqual(new[] { At(2, 1) }, found.Cells);
        }

        /// <summary>水果下面空着，一开局就掉下去，要提醒，但是可以存。</summary>
        [Test]
        public void A_piece_that_falls_at_the_start_is_noticed()
        {
            draft.Put(fruit, At(1, 0), new[] { Set("开局颜色", (int)Colors.Red) });
            draft.Unrandom(At(1, 1));
            var found = files.Check(draft, Text).Single();
            Assert.IsFalse(found.Stops);
            CollectionAssert.AreEqual(new[] { At(1, 0) }, found.Cells);
        }

        // ---- 点选、笔刷 ----

        [Test]
        public void Clicking_the_same_cell_goes_one_deeper()
        {
            draft.Put(big, At(0, 0));
            draft.Put(ice, At(1, 1));
            var picker = new Picker();
            string Picked() => !picker.TryGet(draft, layers, out var one) ? "" : one == null ? "?" : one.Piece.Id;
            string Click(int x, int y) { picker.Click(draft, layers, At(x, y)); return Picked(); }

            CollectionAssert.AreEqual(new[] { "ice", "big", "ice" }, new[] { Click(1, 1), Click(1, 1), Click(1, 1) });
            CollectionAssert.AreEqual(new[] { "?", "?", "big" }, new[] { Click(3, 3), Click(3, 3), Click(0, 0) });
            layers.Press("F3");
            Assert.AreEqual("big", Click(1, 1), "置顶的那一层优先");
            layers.All[1].Hidden = true;
            Assert.AreEqual("ice", Picked(), "藏起来就点不到了");
            draft.SetHole(At(1, 1), true);
            Assert.AreEqual("", Picked());
        }

        [Test]
        public void Favourites_are_pins_first_and_then_what_was_used_last()
        {
            var favorites = new Favorites();
            foreach (var id in new[] { "a", "b", "c", "a" }) favorites.Used(id);
            favorites.Pin("b", true);
            CollectionAssert.AreEqual(new[] { "b", "a", "c" }, favorites.All);
            favorites.Pin("b", false);
            CollectionAssert.AreEqual(new[] { "a", "c", "b" }, favorites.All);
        }

        [Test]
        public void Every_folder_is_a_group()
        {
            var items = new[] { new PaletteItem(), new PaletteItem { Piece = fruit }, new PaletteItem { Piece = box, Folder = "障碍/木头" }, new PaletteItem { Piece = big, Folder = "障碍" } };
            var groups = Palette.Groups(items, new[] { "big", "gone" });
            CollectionAssert.AreEqual(new[] { "1 常用 big", "2 障碍 box big", "8 标记 ", "9 未分组 ? fruit" },
                groups.Select(group => group.Key + " " + group.Name + " " + string.Join(" ", group.Items.Select(item => item.Id))));

            var many = Enumerable.Range(1, 7).Select(i => new PaletteItem { Piece = box, Folder = "目录" + i }).Append(new PaletteItem { Mark = CellMark.Water });
            CollectionAssert.AreEqual(new[] { "1", "2", "3", "4", "5", "6", "7", "", "8", "9" }, Palette.Groups(many.ToList(), new string[0]).Select(group => group.Key), "8 留给标记，目录多了就没有键");
            CollectionAssert.AreEqual(new[] { "出口", "出生格", "有水" }, Palette.Items(new PieceDef[0], new Dictionary<string, (Match3.Authoring.PieceAsset, string)>()).Where(item => item.Mark != null).Select(item => item.Name));
        }
    }
}
