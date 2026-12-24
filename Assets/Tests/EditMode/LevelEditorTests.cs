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
        PieceDef fruit, box, big, ice, snow, arrow, vault;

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
            files = new LevelFiles(root);
            fruit = Piece("fruit");
            box = Piece("box");
            big = Piece("big");
            ice = Piece("ice");
            snow = Piece("snow");
            arrow = Piece("arrow");
            vault = Piece("vault");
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
        static Opening Set(string name, int value) => new Opening(GameComponents.All.FindOpening(name), value);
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
            layers.All[4].Locked = true;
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

        /// <summary>编辑器里还没有地方改的：标记、目标、组的要求、颜色次数、里面装着的，打开再存，和撤销以后，都和原来一样。</summary>
        [Test]
        public void What_cannot_be_edited_yet_is_kept_as_it_is()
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

        /// <summary>颜色次数、装着哪种棋子还没有地方选：不列出来，也不算随机，设好的不丢。设得不一样的，图标各画各的。</summary>
        [Test]
        public void Settings_without_a_control_are_left_alone()
        {
            var set = new ComponentSet().Add<Holder>();
            var component = set.Value(new Holder());
            OpeningField counts = set.FindOpening("各种颜色几次"), inside = set.FindOpening("里面是");
            Assert.IsFalse(BoardStage.HasChoice(component, counts) || BoardStage.HasChoice(component, inside));

            var arrows = arrow.Components.Values.ToDictionary(value => value.Type.Type);
            Assert.IsTrue(BoardStage.HasChoice(arrows[typeof(PieceGroup)], GameComponents.All.FindOpening("组号")), "没有上限的，都能设");
            Assert.IsTrue(BoardStage.HasChoice(arrows[typeof(PieceDirection)], GameComponents.All.FindOpening("开局朝向")));
            var all = GameComponents.All;
            Assert.IsTrue(BoardStage.HasChoice(all.Value(new Producer()), all.FindOpening("一共能放几个")));
            Assert.IsTrue(BoardStage.HasChoice(all.Value(new Hides()), all.FindOpening("里面有东西")));
            Assert.IsTrue(BoardStage.HasChoice(all.Value(new Hides()), all.FindOpening("每回合藏几颗")));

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

        /// <summary>朝向没有单独设就是朝上，不是随机的，不写问号。</summary>
        [Test]
        public void A_piece_shows_what_was_set_for_it()
        {
            var parent = new GameObject("Stage test");
            try
            {
                var board = new GameObject("Board").AddComponent<BoardView>();
                board.transform.SetParent(parent.transform);
                var stage = new BoardStage(files, board, files.Pieces.Select(_ => new GameObject("View") { transform = { parent = parent.transform } }.AddComponent<PieceView>()).ToArray());
                string Badge(PieceDef piece, params Opening[] settings) { draft.Put(piece, At(0, 0), settings); return stage.BadgeOf(draft.At(At(0, 0)).Single()); }
                Assert.AreEqual("", Badge(arrow));
                Assert.AreEqual("3 左", Badge(arrow, Set("组号", 3), Set("开局朝向", (int)Directions.Left)));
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
            CollectionAssert.AreEqual(new[] { "1 常用 big", "2 障碍 box big", "9 未分组 ? fruit" },
                groups.Select(group => group.Key + " " + group.Name + " " + string.Join(" ", group.Items.Select(item => item.Id))));
        }
    }
}
