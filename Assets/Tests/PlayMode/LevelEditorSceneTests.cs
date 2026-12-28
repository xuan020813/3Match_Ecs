#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using Match3.LevelEditor;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Match3.Tests.PlayMode
{
    /// <summary>
    /// 在真正的关卡编辑器场景里，用鼠标和键盘做一关。事件交给界面自己去找点到了谁，所以被别的面板挡住也会测出来。
    /// 内容和记住的东西都用临时的一份，不碰正在做的关卡。
    /// </summary>
    public class LevelEditorSceneTests
    {
        const ulong Seed = 20261224;   // 录像存在真的录像文件夹里，用一个不会撞上的种子

        string root;
        LevelEditorController editor;

        [UnitySetUp]
        public IEnumerator Open()
        {
            root = Path.Combine(Path.GetTempPath(), "match3-level-editor-scene").Replace('\\', '/');
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            File.Copy(LevelFiles.UsualRoot + "/rules.json", root + "/rules.json");
            foreach (string folder in new[] { "/pieces/", "/boosters/" })
            {
                Directory.CreateDirectory(root + folder);
                foreach (var path in Directory.GetFiles(LevelFiles.UsualRoot + folder, "*.json")) File.Copy(path, root + folder + Path.GetFileName(path));
            }
            LevelEditorController.ContentRoot = root;
            EditorMemory.Folder = root + "/memory";
            yield return Load();
        }

        [UnityTearDown]
        public IEnumerator Close()
        {
            // 不换到 Play 场景：它一进去就开始载入，会和下一个测试撞上。
            var scene = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("Empty"));
            yield return SceneManager.UnloadSceneAsync(scene);
            LevelEditorController.ContentRoot = LevelFiles.UsualRoot;
            EditorMemory.Folder = "Library/Match3LevelEditor";
            Directory.Delete(root, true);
            Time.timeScale = 1f;
        }

        IEnumerator Load()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/LevelEditor.unity", new LoadSceneParameters(LoadSceneMode.Single));
            editor = Object.FindAnyObjectByType<LevelEditorController>();
            for (float limit = Time.realtimeSinceStartup + 30f; editor.Session == null && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.IsNotNull(editor.Session, "没有载入");
            yield return null;
            yield return null;   // 等界面排好
        }

        // ---- 鼠标和键盘 ----

        VisualElement Ui => editor.GetComponent<UIDocument>().rootVisualElement;

        void Send(EventBase e) { using (e) Ui.panel.visualTree.SendEvent(e); }

        static Event Mouse(EventType type, Vector2 at, int button) => new Event { type = type, mousePosition = at, button = button, clickCount = 1 };

        void Click(Vector2 at, int button = 0)
        {
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseMove, at, 0)));
            Send(PointerDownEvent.GetPooled(Mouse(EventType.MouseDown, at, button)));
            Send(PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, at, button)));
        }

        void Click(string name) => Click(Ui.Q(name).worldBound.center);

        void Drag(BoardFrame frame, Vector2Int from, Vector2Int to)
        {
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseMove, Middle(frame, from), 0)));
            Send(PointerDownEvent.GetPooled(Mouse(EventType.MouseDown, Middle(frame, from), 0)));
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, Middle(frame, to), 0)));
            Send(PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, Middle(frame, to), 0)));
        }

        static Vector2 Middle(BoardFrame frame, Vector2Int cell) => frame.LocalToWorld(frame.RectOf(new RectInt(cell, Vector2Int.one)).center);

        void Press(KeyCode key, EventModifiers with = EventModifiers.None) => Send(KeyDownEvent.GetPooled('\0', key, with));

        /// <summary>左下角卡片上写着这几个字的按钮；画了箭头的，字在里面。</summary>
        Button Option(string text) => Options(Ui.Q("brush-box"), text).Single();

        static IEnumerable<Button> Options(VisualElement panel, string text)
            => panel.Query<Button>(className: "choice").ToList().Where(button => button.text == text || button.Q<Label>(className: "choice-text")?.text == text);

        VisualElement Tile(string id) => Ui.Query(className: "tile").ToList().Single(tile => tile.tooltip == id);

        /// <summary>打开一组，搜出这种棋子，拿到手上。</summary>
        IEnumerator TakeBrush(string id)
        {
            if (Ui.Q("cat-panel").resolvedStyle.display == DisplayStyle.None) Press(KeyCode.Alpha1);
            yield return null;
            Ui.Q<TextField>("search-field").value = id;
            yield return null;
            Click(Tile(id).worldBound.center);
            yield return null;
        }

        IEnumerator TakeMark(string name)
        {
            if (Ui.Q("cat-panel").resolvedStyle.display == DisplayStyle.None) Press(KeyCode.Alpha8);
            yield return null;
            Click(Ui.Query(className: "tile").ToList().Single(tile => tile.Q<Label>(className: "tile-name").text == name).worldBound.center);
            yield return null;
        }

        /// <summary>放下笔刷，收起面板，取消点选。</summary>
        IEnumerator LetGo()
        {
            for (int i = 0; i < 4; i++) Press(KeyCode.Escape);
            yield return null;
        }

        int IndexOf(string id) => new LevelFiles(root).Pieces.ToList().FindIndex(piece => piece.Id == id);

        static Vector2Int At(int x, int y) => new Vector2Int(x, y);

        // ---- 测试 ----

        /// <summary>Unity 自己的 Ctrl+Z 会撤销别处的资产，所以编辑器开着时它得让开；关了要还原。</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator Unity_leaves_the_keys_alone_only_while_it_is_open()
        {
            var ignored = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.ShortcutManagement.ShortcutIntegration").GetField("s_IgnoreWhenPlayModeFocused", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsTrue((bool)ignored.GetValue(null));
            editor.gameObject.SetActive(false);
            Assert.AreEqual(UnityEditor.EditorPrefs.GetBool("GameView.IgnoreWhenPlayModeFocused"), (bool)ignored.GetValue(null));
            yield return null;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator A_level_is_drawn_saved_and_reopened()
        {
            Assert.AreEqual((9, 9), (editor.Session.Draft.Width, editor.Session.Draft.Height));

            yield return TakeBrush("rocket");
            Drag(editor.Frame, At(3, 2), At(5, 3));
            Assert.AreEqual(6, editor.Session.Draft.Pieces.Count);
            Press(KeyCode.Z, EventModifiers.Control);
            Assert.AreEqual(0, editor.Session.Draft.Pieces.Count);
            Press(KeyCode.Y, EventModifiers.Control);
            Assert.AreEqual(6, editor.Session.Draft.Pieces.Count);

            // 右键先放下笔刷，再收起分组；空手点一颗，在卡片上给它定方向。
            Click(Middle(editor.Frame, At(3, 5)), 1);
            Click(Middle(editor.Frame, At(3, 5)), 1);
            yield return null;
            Click(Middle(editor.Frame, At(4, 2)));
            yield return null;
            Click(Option("竖").worldBound.center);
            Assert.AreEqual(Axes.Vertical, editor.Session.Draft.At(At(4, 2)).Single().Settings.Single().Value);

            Press(KeyCode.X);
            Drag(editor.Frame, At(0, 0), At(1, 0));
            Press(KeyCode.C);
            Drag(editor.Frame, At(3, 3), At(5, 3));
            Press(KeyCode.Escape);
            Assert.AreEqual(3, editor.Session.Draft.Pieces.Count);
            CollectionAssert.AreEqual(new[] { At(0, 0), At(1, 0) }, editor.Session.Draft.Cells(Ground.Hole));

            // 没有编号，保存就要起一个。
            Press(KeyCode.S, EventModifiers.Control);
            yield return null;
            var dialog = Ui.Q(className: "modal-box");
            dialog.Q<TextField>().value = "one";
            Click(dialog.Query<Button>().ToList().Single(button => button.text == "保存").worldBound.center);
            Assert.AreEqual(editor.Session.Text, File.ReadAllText(root + "/levels/one.json"));

            // 改了没存就退出，再进来还在。
            Press(KeyCode.X);
            Drag(editor.Frame, At(8, 8), At(8, 8));
            string text = editor.Session.Text;
            yield return Load();
            Assert.AreEqual(("one", text, true), (editor.Session.Id, editor.Session.Text, editor.Session.Dirty));
            Click("revert-button");
            yield return null;
            Click(Ui.Q(className: "modal-box").Query<Button>().ToList().Single(button => button.text == "恢复").worldBound.center);
            Assert.IsFalse(editor.Session.Dirty);
        }

        /// <summary>拿着笔刷时按 R 换方向，组号点「新的」；摆下来就带着。空手点一颗，只改那一颗。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator A_group_and_a_direction_are_set_for_one_piece()
        {
            yield return TakeBrush("anchor-launcher");
            Press(KeyCode.R);
            yield return null;
            Assert.IsTrue(Option("右").ClassListContains("on"), "卡片马上跟着变");
            Click(Option("新的").worldBound.center);
            Drag(editor.Frame, At(2, 4), At(5, 4));
            CollectionAssert.AreEqual(new[] { "1 右", "1 右" }, Shown(), "朝右的横着占两格，框四格正好两颗");
            Press(KeyCode.R);
            CollectionAssert.AreEqual(new[] { "1 右", "1 右" }, Shown(), "已经摆下的不变");
            Drag(editor.Frame, At(6, 4), At(6, 4));
            CollectionAssert.AreEqual(new[] { "1 右", "1 右", "1 下" }, Shown());
            Press(KeyCode.Z, EventModifiers.Control);

            yield return LetGo();
            Click(Middle(editor.Frame, At(3, 4)));   // 第一颗后面那一格
            yield return null;
            Click(Option("左").worldBound.center);
            yield return null;
            Click(Option("新的").worldBound.center);
            CollectionAssert.AreEqual(new[] { "2 左", "1 右" }, Shown());
            StringAssert.Contains("\"组号\": 2", editor.Session.Text);
            StringAssert.Contains("\"开局朝向\": \"左\"", editor.Session.Text);
            yield return null;
            Click(Option("不和谁一组").worldBound.center);
            CollectionAssert.AreEqual(new[] { "0 左", "1 右" }, Shown());

            // 组号写在左上角，箭头在右下角，所以分开看。
            IEnumerable<string> Shown() => editor.Session.Draft.Pieces.OrderBy(one => one.At.x).Select(one => LevelDraft.GroupOf(one.Settings) + " " + string.Join(" ", editor.Stage.BadgesOf(one)));
        }

        /// <summary>标记当笔刷用：拖框画，一步撤销，橡皮也擦得掉。盘面上写着字，格子换了底色，撤销以后还原。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator Cells_are_marked_with_a_brush()
        {
            yield return TakeMark("有水");
            Drag(editor.Frame, At(3, 3), At(4, 4));
            Assert.AreEqual(4, editor.Session.Draft.Cells(CellMark.Water).Count());
            Assert.AreEqual(4, Tags("有水"));
            Assert.AreEqual(4, Tinted());
            Press(KeyCode.C);
            Drag(editor.Frame, At(3, 3), At(3, 4));
            Assert.AreEqual((2, 2), (Tags("有水"), Tinted()));
            Press(KeyCode.Z, EventModifiers.Control);
            Press(KeyCode.Z, EventModifiers.Control);
            Assert.AreEqual((0, 0), (Tags("有水"), Tinted()));

            int Tags(string text) => editor.Frame.Query<Label>(className: "mark--tag").ToList().Count(tag => tag.text == text);
            static int Tinted() => Object.FindAnyObjectByType<BoardView>().GetComponentsInChildren<SpriteRenderer>().Count(cell => cell.color == MarkLooks.CellOf(CellMark.Water));
        }

        /// <summary>补充口用笔刷画，表在「全局配置」里建、里面填数，再拿笔刷刷成用这张表。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator Entrances_and_their_tables_are_set_with_the_mouse()
        {
            LevelDraft Now() => editor.Session.Draft;
            string Bars() => string.Join(" ", editor.Frame.Query(className: "mark-entrance").ToList().Select(bar => bar.Q<Label>()?.text ?? "#").GroupBy(text => text).OrderBy(same => same.Key).Select(same => same.Key + "×" + same.Count()));
            int width = Now().Width;

            Assert.AreEqual("", Bars(), "没有自己指定，平常不画");
            yield return TakeMark("补充口");
            Assert.AreEqual("#×" + width, Bars(), "拿着笔刷时，看得到每列最上面的");
            Drag(editor.Frame, At(4, 4), At(4, 4));
            Assert.AreEqual(width + 1, Now().Entrances.Count);
            yield return null;   // 卡片刚重画，等它排好

            Click(Ui.Q("brush-box").Query<Button>().ToList().Single(button => button.text == "改补充表").worldBound.center);
            yield return null;
            yield return null;
            Click("new-table");
            yield return null;
            yield return null;
            Assert.AreEqual((1, 0), (Now().Tables.Count, Now().CountUsing(0)));
            var most = Ui.Q("table-rows").Query<TextField>(className: "table-number").ToList().Last();
            Assert.AreEqual("不限", most.value);
            most.value = "3";
            yield return null;
            Assert.AreEqual(3, Now().Tables[0].Items[0].Most);
            Click(Options(Ui.Q("table-rows"), "概率").Single().worldBound.center);
            yield return null;
            Assert.AreEqual((RefillPick.ByChance, 100, 3), (Now().Tables[0].Pick, Now().Tables[0].Items[0].Share, Now().Tables[0].Items[0].Most));

            Click(Option("表 1").worldBound.center);
            Drag(editor.Frame, At(5, 4), At(6, 4));
            Assert.AreEqual(2, Now().CountUsing(0));
            yield return LetGo();
            Assert.AreEqual("#×" + (width + 1) + " 1×2", Bars(), "放下笔刷也画着");

            Click("global-button");
            yield return null;
            yield return null;
            Click(Options(Ui.Q("entrance-row"), "每列最上面").Single().worldBound.center);
            yield return null;
            Assert.IsNotNull(Now().Entrances, "有表时先问一声");
            Click(Ui.Query<Button>(className: "modal-button").ToList().Single(button => button.text == "去掉").worldBound.center);
            Assert.AreEqual((true, 0, ""), (Now().Entrances == null, Now().Tables.Count, Bars()));
        }

        /// <summary>填完一个数直接点下一个框、按 Tab，改动生效时列表重画，也不用再点第二次。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator One_number_after_another_can_be_filled_in()
        {
            void Type(char letter) => Send(KeyDownEvent.GetPooled(letter, KeyCode.None, EventModifiers.None));
            editor.Session.Edit("颜色", draft => draft.Colors = Colors.Red | Colors.Green | Colors.Blue);
            Click("global-button");
            yield return null;
            yield return null;
            Click("share-红");
            yield return null;
            Type('2');
            Click("share-绿");
            yield return null;
            yield return null;
            Type('3');
            Send(KeyDownEvent.GetPooled('\t', KeyCode.Tab, EventModifiers.None));   // 按 Tab 也一样
            yield return null;
            yield return null;
            Type('4');
            Press(KeyCode.Return);
            Assert.AreEqual(new ColorCounts { Red = 2, Green = 3, Blue = 4 }, editor.Session.Draft.ColorShares);
        }

        /// <summary>步数下面加一条目标，就地展开改颜色和数量。会补充下来的不能选「全部」。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator A_goal_is_added_and_changed_in_place()
        {
            var add = Ui.Q<DropdownField>("add-goal");
            CollectionAssert.Contains(add.choices, "铺满草地");
            add.value = "水果";
            yield return null;
            var panel = Ui.Q("goals-panel");
            Assert.IsFalse(Options(panel, "全部").Single().enabledSelf);
            CollectionAssert.IsEmpty(Options(panel, "到出口"));
            Click(Options(panel, "红").Single().worldBound.center);
            yield return null;
            Click(Options(panel, "蓝").Single().worldBound.center);
            yield return null;
            panel.Query<IntegerField>().First().value = 40;
            yield return null;
            var goal = editor.Session.Draft.Goals.Single();
            Assert.AreEqual((CountKind.Cleared, 40, Colors.Red | Colors.Blue), (goal.Kind, goal.Count, goal.Colors));

            add.value = "铺满草地";
            yield return null;
            Assert.AreEqual(Goal.AllWatered, editor.Session.Draft.Goals[1]);
            CollectionAssert.DoesNotContain(add.choices, "铺满草地");
            Click(Options(panel, "上移").Single().worldBound.center);
            Assert.AreEqual(Goal.AllWatered, editor.Session.Draft.Goals[0]);
            Press(KeyCode.Z, EventModifiers.Control);
            Assert.AreEqual(goal, editor.Session.Draft.Goals[0]);
        }

        /// <summary>有「棋子目标」的一组，要收集什么写在「全局配置」最下面；卡片上看得到，没写就不能玩。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator A_group_says_what_it_collects()
        {
            Assert.AreEqual(DisplayStyle.None, Ui.Q("collect-section").resolvedStyle.display);
            yield return TakeBrush("curtain");
            Click(Option("新的").worldBound.center);
            Drag(editor.Frame, At(4, 4), At(5, 4));
            yield return null;
            Click(Option("去改").worldBound.center);
            yield return null;
            yield return null;
            var section = Ui.Q("collect-section");
            Assert.AreEqual(DisplayStyle.Flex, section.resolvedStyle.display);
            Assert.AreEqual(1, section.Query(className: "collect-missing").ToList().Count);
            Press(KeyCode.F5);
            Assert.IsFalse(editor.Trial.Open, "没写就不能玩");
            yield return LetGo();

            var wish = new Collect(IndexOf("fruit"), 10, Colors.Red);
            editor.Session.Edit("收集", draft => draft.SetCollects(1, new[] { wish }));
            Press(KeyCode.F5);
            Assert.IsTrue(editor.Trial.Open);
            Press(KeyCode.F5);

            // 一颗一颗擦掉，擦完最后一颗要求也没有了；撤销就都回来。
            Press(KeyCode.C);
            Drag(editor.Frame, At(4, 4), At(4, 4));
            Assert.AreEqual(wish, editor.Session.Draft.CollectsOf(1).Single());
            Drag(editor.Frame, At(5, 4), At(5, 4));
            Assert.AreEqual(0, editor.Session.Draft.Groups.Count);
            yield return null;
            Assert.AreEqual(DisplayStyle.None, Ui.Q("collect-section").resolvedStyle.display);
            Press(KeyCode.Z, EventModifiers.Control);
            Assert.AreEqual(wish, editor.Session.Draft.CollectsOf(1).Single());
        }

        /// <summary>空手点一颗木箱，只改它里面装着的，再改里面那一颗的颜色。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator What_is_inside_one_piece_is_set_on_its_card()
        {
            yield return TakeBrush("crate");
            Drag(editor.Frame, At(4, 4), At(5, 4));
            yield return LetGo();
            Click(Middle(editor.Frame, At(5, 4)));
            yield return null;
            Click(Ui.Q("brush-box").Query<Button>(className: "choice--picture").ToList().Single(button => button.tooltip == "水果").worldBound.center);
            yield return null;
            Click(Option("红").worldBound.center);
            yield return null;
            Assert.IsTrue(Option("红").ClassListContains("on"));

            var boxes = editor.Session.Draft.Pieces.OrderBy(one => one.At.x).ToList();
            Assert.AreEqual(0, boxes[0].Settings.Count, "旁边那一颗不变");
            var inside = boxes[1].Settings.Single();
            Assert.AreEqual((IndexOf("fruit"), Colors.Red), (((PieceRef)inside.Value).Index, (Colors)inside.Inner.Single().Value));
            StringAssert.Contains("\"里面装着\": { \"棋子\": \"fruit\", \"开局颜色\": \"红\" }", editor.Session.Text);

            Click(Option("空的").worldBound.center);
            Assert.AreEqual(0, editor.Session.Draft.Pieces.Sum(one => one.Settings.Count));
            Press(KeyCode.Z, EventModifiers.Control);
            Assert.AreEqual(1, editor.Session.Draft.Pieces.Sum(one => one.Settings.Count));
        }

        /// <summary>颜色留着随机的画那张专门的图，不写问号；设了颜色就画那种颜色。试玩时每一颗都有颜色了，不能再画它。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator A_piece_of_any_color_has_its_own_picture()
        {
            yield return TakeBrush("fruit");
            Drag(editor.Frame, At(3, 2), At(4, 2));
            var picture = Fruits().First().Random;
            Assert.IsNotNull(picture, "水果没有配「随机颜色」的图");
            CollectionAssert.AreEqual(new[] { picture, picture }, Fruits().Select(fruit => fruit.Shown));
            CollectionAssert.AreEqual(new[] { "", "" }, Badges());

            yield return LetGo();
            Click(Middle(editor.Frame, At(3, 2)));
            yield return null;
            Click(Option("红").worldBound.center);
            Assert.AreEqual(1, Fruits().Count(fruit => fruit.Shown == picture));
            CollectionAssert.AreEquivalent(new[] { "红", "" }, Badges());

            Press(KeyCode.F5);
            yield return null;
            Assert.Greater(Fruits().Count(), 2);
            Assert.IsFalse(Fruits().Any(fruit => fruit.Shown == picture));
            Press(KeyCode.F5);

            IEnumerable<string> Badges() => editor.Session.Draft.Pieces.Select(one => string.Join(" ", editor.Stage.BadgesOf(one)));
            static IEnumerable<LookView> Fruits() => Object.FindAnyObjectByType<BoardView>().GetComponentsInChildren<LookView>();
        }

        /// <summary>步数下面写着还差几个，要等这一步演完才变。赢了和输了写的不一样。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator The_end_says_whether_it_was_won([Values(1, 500)] int count)
        {
            var level = editor.Session.Draft.ToDef();
            level.Moves = 1;
            level.Goals = new[] { new Goal(IndexOf("fruit"), CountKind.Cleared, count) };
            editor.Session.Edit("目标", draft => draft.Load(level));
            Ui.Q<TextField>("seed-field").value = Seed.ToString();
            Press(KeyCode.F5);
            yield return null;
            var play = editor.Trial.Play;
            Assert.AreEqual(count.ToString(), Left());
            var scout = new BoardRunner();
            var picker = new Rng(Seed);
            Assert.IsTrue(RandomPlayer.TryStep(scout, scout.NewGame(play.State.Config, Seed), ref picker, out var input, out _));
            Assert.AreEqual(InputKind.Swap, input.Kind);
            var board = play.State.Board;
            Drag(editor.Trial.Frame, At(board.X(input.From), board.Y(input.From)), At(board.X(input.To), board.Y(input.To)));
            Assert.AreEqual(count == 1 ? Outcome.Won : Outcome.OutOfMoves, play.State.Outcome);
            editor.Trial.Tick();
            Assert.AreEqual(count.ToString(), Left(), "还在演，不提前");
            var end = Ui.Q("end-panel");
            for (float limit = Time.realtimeSinceStartup + 20f; end.style.display != DisplayStyle.Flex && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.AreEqual(DisplayStyle.Flex, end.style.display.value);
            Assert.AreEqual(count == 1 ? "过关" : "步数用完了", end.Q<Label>(className: "end-title").text);
            string left = count == 1 ? null : play.State.Goals.Single().Left.ToString();
            Assert.AreEqual(left, Left(), "完成了就换成勾");
            Assert.AreEqual(count == 1 ? DisplayStyle.None : DisplayStyle.Flex, end.Q("end-buy").style.display.value, "步数用完了才能买");
            CollectionAssert.AreEqual(count == 1 ? new[] { "还剩 " + play.State.MovesLeft + " 步" } : new[] { "还差", left }, Ui.Q("end-note").Query<Label>().ToList().Where(label => !label.ClassListContains("icon-glyph")).Select(label => label.text));

            string Left() => Ui.Q("play-goals").Q<Label>(className: "play-goal-left")?.text;
        }

        /// <summary>赢的时候还有步数：剩余步数一颗一颗倒数到 0，演完了写回真正剩下的，结束时说的也是它。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator The_moves_left_count_down_in_the_show()
        {
            var level = editor.Session.Draft.ToDef();
            level.Moves = 6;
            level.Goals = new[] { new Goal(IndexOf("fruit"), CountKind.Cleared, 1) };
            editor.Session.Edit("目标", draft => draft.Load(level));
            Ui.Q<TextField>("seed-field").value = Seed.ToString();
            Press(KeyCode.F5);
            yield return null;
            var play = editor.Trial.Play;
            var picker = new Rng(Seed);
            var scout = new BoardRunner();
            Assert.IsTrue(RandomPlayer.TryStep(scout, scout.NewGame(play.State.Config, Seed), ref picker, out var input, out _));
            Walk(input);
            Assert.AreEqual((Outcome.Won, 5), (play.State.Outcome, play.State.MovesLeft));
            yield return null;   // 数字下一帧才写
            var seen = new List<string>();
            var end = Ui.Q("end-panel");
            for (float limit = Time.realtimeSinceStartup + 40f; end.style.display != DisplayStyle.Flex && Time.realtimeSinceStartup < limit;)
            {
                string text = Ui.Q<Label>("play-moves").text;
                if (seen.LastOrDefault() != text) seen.Add(text);
                yield return null;
            }
            CollectionAssert.AreEqual(new[] { 5, 4, 3, 2, 1, 0 }.Select(left => "剩余步数 " + left), seen);
            Assert.AreEqual("剩余步数 5", Ui.Q<Label>("play-moves").text);
            Assert.AreEqual("还剩 5 步", Ui.Q("end-note").Q<Label>().text);
        }

        /// <summary>步数用完了买五步接着玩，第二次开始有赠送。想久了会提示，走一步就收起来。录像放一遍还是一样。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator Moves_are_bought_and_hints_are_shown()
        {
            const ulong mine = Seed + 2;
            var level = editor.Session.Draft.ToDef();
            level.Moves = 1;
            level.Goals = new[] { new Goal(IndexOf("fruit"), CountKind.Cleared, 5000) };
            editor.Session.Edit("目标", draft => draft.Load(level));
            Ui.Q<TextField>("seed-field").value = mine.ToString();
            Press(KeyCode.F5);
            Ui.Q<DropdownField>("play-speed").index = 2;
            yield return null;
            var trial = editor.Trial;
            var play = trial.Play;
            var scout = new BoardRunner();
            var copy = scout.NewGame(play.State.Config, mine);
            var picker = new Rng(mine);
            var end = Ui.Q("end-panel");

            yield return PlayOut();
            Assert.AreEqual("买 5 步", Ui.Q<Button>("end-buy").text);
            Click("end-look");
            Assert.AreEqual(DisplayStyle.None, end.style.display.value);
            Click(Middle(trial.Frame, At(0, 0)));
            Assert.AreEqual(DisplayStyle.Flex, end.style.display.value, "看完盘面，点一下就回来");
            Click("end-buy");
            Assert.IsTrue(scout.Step(copy, PlayerInput.Buy(5)).Legal);
            yield return null;
            Assert.AreEqual((DisplayStyle.None, "剩余步数 5"), (end.style.display.value, Ui.Q<Label>("play-moves").text));

            CollectionAssert.IsEmpty(trial.Frame.Marked("hint"));
            play.Tick(PlaySession.HintAfter - 1f);
            yield return null;
            CollectionAssert.IsEmpty(trial.Frame.Marked("hint"), "还不够久");
            play.Tick(1f);
            yield return null;
            var hint = scout.FindHint(copy);
            Assert.AreEqual(At(hint.From % 9, hint.From / 9), trial.Frame.Marked("hint").Single().position);
            CollectionAssert.AreEquivalent(hint.Cells.Where(cell => cell != hint.From), trial.Frame.Marked("hint-cells").Select(one => one.y * 9 + one.x));

            yield return PlayOut();
            CollectionAssert.IsEmpty(trial.Frame.Marked("hint"));
            Assert.AreEqual("买 5 步，送火箭", Ui.Q<Button>("end-buy").text);
            Click("end-buy");
            CollectionAssert.AreEqual(new[] { "rocket" }, play.Replay.Steps.Last().Input.Gifts);
            Assert.AreEqual(scout.Step(copy, PlayerInput.Buy(5, "rocket")).Checksum, play.Replay.Steps.Last().Checksum);

            Click("replay-save");
            string saved = PlaySession.ReplayFolder + "/draft-" + mine + ".json";
            Assert.IsTrue(File.Exists(saved));
            yield return null;
            Click("replay-play");
            for (float limit = Time.realtimeSinceStartup + 40f; !trial.Watched && Time.realtimeSinceStartup < limit;) yield return null;
            File.Delete(saved);
            Assert.IsTrue(trial.Watched, "录像没有放完");
            Assert.AreEqual("", Ui.Q<Label>("replay-message").text);

            IEnumerator PlayOut()
            {
                while (copy.Outcome == Outcome.Playing && RandomPlayer.TryStep(scout, copy, ref picker, out var input, out var expected))
                {
                    Walk(input);
                    Assert.AreEqual(expected.Checksum, play.Replay.Steps.Last().Checksum, input.ToString());
                    yield return null;
                }
                Assert.AreEqual(Outcome.OutOfMoves, play.State.Outcome);
                yield return null;
                Assert.AreEqual(DisplayStyle.Flex, end.style.display.value);
            }
        }

        /// <summary>用鼠标走这一步。</summary>
        void Walk(PlayerInput input)
        {
            var frame = editor.Trial.Frame;
            Vector2Int from = At(input.From % frame.Columns, input.From / frame.Columns), to = At(input.To % frame.Columns, input.To / frame.Columns);
            if (input.Kind == InputKind.Swap) Drag(frame, from, to);
            else Click(Middle(frame, from));
        }

        /// <summary>只有两格，怎么排都走不了：一开始就说清楚是走不了，不是步数用完。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator A_level_nobody_can_move_in_says_so()
        {
            var level = editor.Session.Draft.ToDef();
            for (int cell = 0; cell < level.Exists.Length; cell++) level.Exists[cell] = cell < 2;
            level.Placements = new Placement[0];
            level.RandomCells = new[] { 0, 1 };
            level.Goals = new Goal[0];
            editor.Session.Edit("只剩两格", draft => draft.Load(level));
            Press(KeyCode.F5);
            yield return null;
            Assert.AreEqual(Outcome.Stuck, editor.Trial.Play.State.Outcome);
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, Ui.Q("end-panel").style.display.value);
            Assert.AreEqual("没有能走的了", Ui.Q("end-panel").Q<Label>(className: "end-title").text);
        }

        /// <summary>拿起来、放下、用掉都用鼠标和键盘做一遍。框出来的就是会打到的，用一次不花步数，录像放一遍还是一样。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator Boosters_are_taken_aimed_and_used_with_the_mouse()
        {
            const ulong mine = Seed + 1;
            Ui.Q<TextField>("seed-field").value = mine.ToString();
            Ui.Q<DropdownField>("play-speed").index = 1;
            var board = Object.FindAnyObjectByType<BoardView>();
            Press(KeyCode.F5);
            yield return null;
            yield return null;
            var trial = editor.Trial;
            var play = trial.Play;
            var hint = Ui.Q<Label>("play-booster-hint");
            int moves = play.State.MovesLeft;
            CollectionAssert.AreEqual(new[] { "booster-hammer", "booster-star-hammer", "booster-rainbow", "booster-shuffle", "booster-free-swap" }, Ui.Q("play-boosters").Children().Select(one => one.name));

            Press(KeyCode.Alpha1);
            Assert.AreEqual("hammer", play.Held.Id);
            Press(KeyCode.Alpha1);
            Assert.IsNull(play.Held, "再按一次就放下");
            Press(KeyCode.Alpha1);
            Click(Middle(trial.Frame, At(4, 4)), 1);
            Assert.IsNull(play.Held, "右键放下");
            Press(KeyCode.Alpha1);
            Press(KeyCode.Escape);
            Assert.IsNull(play.Held, "Esc 放下");
            Assert.IsTrue(trial.Open, "Esc 只放下道具，不退出试玩");

            Click("booster-hammer");
            yield return Aim(At(4, 4));
            StringAssert.StartsWith("锤子：", hint.text);
            CollectionAssert.AreEqual(new[] { new RectInt(4, 4, 1, 1) }, trial.Frame.Marked("hit"));
            CollectionAssert.AreEquivalent(new[] { At(4, 3), At(3, 4), At(5, 4), At(4, 5) }, trial.Frame.Marked("beside").Select(one => one.position));
            Click(Middle(trial.Frame, At(4, 4)));
            yield return Used(PlayerInput.Use("hammer", 40));

            Press(KeyCode.Alpha2);
            yield return Aim(At(2, 6));
            CollectionAssert.AreEqual(new[] { new RectInt(2, 6, 1, 1) }, trial.Frame.Marked("hit"));
            Assert.AreEqual(16, trial.Frame.Marked("range").Count);
            Click(Middle(trial.Frame, At(2, 6)));
            yield return Used(PlayerInput.Use("star-hammer", 56));

            Press(KeyCode.Alpha5);
            Assert.AreEqual("free-swap", play.Held.Id);
            var from = Enumerable.Range(0, 80).First(cell => cell % 9 < 8 && play.CanPick(cell) && play.CanPick(cell + 1));
            Drag(trial.Frame, At(from % 9, from / 9), At(from % 9 + 1, from / 9));
            yield return Used(PlayerInput.Use("free-swap", from, from + 1));

            var banner = Ui.Q("play-banner");
            Assert.AreEqual(DisplayStyle.None, banner.resolvedStyle.display);
            Click("booster-shuffle");
            yield return null;
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, banner.resolvedStyle.display, "洗牌时横着「重排」");
            yield return Used(PlayerInput.Use("shuffle"));
            Assert.AreEqual(DisplayStyle.None, banner.resolvedStyle.display);

            Assert.AreEqual(moves, play.State.MovesLeft);
            Assert.AreEqual("", hint.text);

            Click("replay-save");
            string saved = PlaySession.ReplayFolder + "/draft-" + mine + ".json";
            Assert.IsTrue(File.Exists(saved));
            yield return null;
            Click("replay-play");
            yield return null;
            Assert.IsTrue(Ui.Q("play-boosters").Children().All(slot => !slot.enabledSelf), "放录像时拿不了");
            for (float limit = Time.realtimeSinceStartup + 40f; !trial.Watched && Time.realtimeSinceStartup < limit;) yield return null;
            File.Delete(saved);
            Assert.IsTrue(trial.Watched, "录像没有放完");
            Assert.AreEqual("", Ui.Q<Label>("replay-message").text);

            IEnumerator Aim(Vector2Int cell)
            {
                // 真的鼠标这时候动一下，指针就被它带走了，所以没指上就再指一次，最多等 3 秒。
                for (float limit = Time.realtimeSinceStartup + 3f; Time.realtimeSinceStartup < limit && trial.Frame.Marked("hit").All(one => one.position != cell);)
                {
                    Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseMove, Middle(trial.Frame, cell), 0)));
                    yield return null;
                    yield return null;
                }
            }

            IEnumerator Used(PlayerInput input)
            {
                Assert.AreEqual(input, play.Replay.Steps.Last().Input);
                Assert.IsNull(play.Held, "用完就放下");
                for (float limit = Time.realtimeSinceStartup + 20f; board.Busy && Time.realtimeSinceStartup < limit;) yield return null;
                Assert.IsFalse(board.Busy);
                yield return null;
                CollectionAssert.IsEmpty(trial.Frame.Marked("hit"));
            }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator The_draft_can_be_played_without_saving()
        {
            Ui.Q<TextField>("seed-field").value = Seed.ToString();
            string text = editor.Session.Text;
            Press(KeyCode.F5);
            yield return null;
            yield return null;
            var trial = editor.Trial;
            Assert.AreEqual(Seed, trial.Play.Replay.Seed);

            var scout = new BoardRunner();
            var picker = new Rng(Seed);
            Assert.IsTrue(RandomPlayer.TryStep(scout, scout.NewGame(trial.Play.State.Config, Seed), ref picker, out var input, out var expected));
            Assert.AreEqual(InputKind.Swap, input.Kind);
            var board = trial.Play.State.Board;
            Drag(trial.Frame, At(board.X(input.From), board.Y(input.From)), At(board.X(input.To), board.Y(input.To)));
            Assert.AreEqual(expected.Checksum, trial.Play.Replay.Steps.Single().Checksum);

            Click("play-skip");
            Click("replay-save");
            string saved = PlaySession.ReplayFolder + "/draft-" + Seed + ".json";
            Assert.IsTrue(File.Exists(saved));
            yield return null;
            Click("replay-play");
            for (float limit = Time.realtimeSinceStartup + 20f; !trial.Watched && Time.realtimeSinceStartup < limit;) yield return null;
            File.Delete(saved);
            Assert.IsTrue(trial.Watched, "录像没有放完");
            Assert.AreEqual("", Ui.Q<Label>("replay-message").text);

            Press(KeyCode.F5);
            Assert.IsFalse(trial.Open);
            Assert.AreEqual(text, editor.Session.Text);
        }
    }
}
#endif
