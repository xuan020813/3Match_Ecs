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
            Directory.CreateDirectory(root + "/pieces");
            File.Copy(LevelFiles.UsualRoot + "/rules.json", root + "/rules.json");
            foreach (var path in Directory.GetFiles(LevelFiles.UsualRoot + "/pieces", "*.json")) File.Copy(path, root + "/pieces/" + Path.GetFileName(path));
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

        VisualElement Tile(string id) => Ui.Query(className: "tile").ToList().Single(tile => tile.tooltip == id);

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

            Press(KeyCode.Alpha2);
            yield return null;
            Click(Tile("rocket").worldBound.center);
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
            Click(Ui.Q("brush-box").Query<Button>(className: "choice").ToList().Single(button => button.text == "竖").worldBound.center);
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

        /// <summary>组号没有上限，填一个数；朝向没有单独设就是朝上，不写问号。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator A_group_and_a_direction_are_set_for_one_piece()
        {
            string bomb = root + "/pieces/bomb.json", text = File.ReadAllText(bomb);   // 现有的棋子还没有带它们的
            File.WriteAllText(bomb, text.Replace("\"组件\": {", "\"组件\": { \"编号\": {}, \"方向-四向\": {},"));
            Assert.AreNotEqual(text, File.ReadAllText(bomb));
            yield return Load();
            Press(KeyCode.Alpha2);
            yield return null;
            Click(Tile("bomb").worldBound.center);
            Drag(editor.Frame, At(4, 4), At(4, 4));
            Assert.AreEqual("", Badge());
            Press(KeyCode.Escape);
            Press(KeyCode.Escape);
            yield return null;
            Click(Middle(editor.Frame, At(4, 4)));
            yield return null;
            Ui.Q("brush-box").Q<IntegerField>().value = 12;
            yield return null;
            Click(Ui.Q("brush-box").Query<Button>(className: "choice").ToList().Single(button => button.text == "左").worldBound.center);
            Assert.AreEqual("12 左", Badge());
            StringAssert.Contains("\"组号\": 12", editor.Session.Text);
            StringAssert.Contains("\"开局朝向\": \"左\"", editor.Session.Text);
            Ui.Q("brush-box").Q<IntegerField>().value = -3;
            Assert.AreEqual("1 左", Badge());

            string Badge() => editor.Stage.BadgeOf(editor.Session.Draft.Pieces.Single());
        }

        /// <summary>颜色留着随机的画那张专门的图，不写问号；设了颜色就画那种颜色。试玩时每一颗都有颜色了，不能再画它。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator A_piece_of_any_color_has_its_own_picture()
        {
            Press(KeyCode.Alpha9);
            yield return null;
            Click(Tile("fruit").worldBound.center);
            Drag(editor.Frame, At(3, 2), At(4, 2));
            var picture = Fruits().First().Random;
            Assert.IsNotNull(picture, "水果没有配「随机颜色」的图");
            CollectionAssert.AreEqual(new[] { picture, picture }, Fruits().Select(fruit => fruit.Shown));
            CollectionAssert.AreEqual(new[] { "", "" }, editor.Session.Draft.Pieces.Select(editor.Stage.BadgeOf));

            Press(KeyCode.Escape);
            Press(KeyCode.Escape);
            yield return null;
            Click(Middle(editor.Frame, At(3, 2)));
            yield return null;
            Click(Ui.Q("brush-box").Query<Button>(className: "choice").ToList().Single(button => button.text == "红").worldBound.center);
            Assert.AreEqual(1, Fruits().Count(fruit => fruit.Shown == picture));
            CollectionAssert.AreEquivalent(new[] { "红", "" }, editor.Session.Draft.Pieces.Select(editor.Stage.BadgeOf));

            Press(KeyCode.F5);
            yield return null;
            Assert.Greater(Fruits().Count(), 2);
            Assert.IsFalse(Fruits().Any(fruit => fruit.Shown == picture));
            Press(KeyCode.F5);

            static IEnumerable<LookView> Fruits() => Object.FindAnyObjectByType<BoardView>().GetComponentsInChildren<LookView>();
        }

        /// <summary>写了目标的，赢了和输了写的不一样。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator The_end_says_whether_it_was_won([Values(1, 500)] int count)
        {
            var level = editor.Session.Draft.ToDef();
            level.Moves = 1;
            level.Goals = new[] { new Goal(new LevelFiles(root).Pieces.ToList().FindIndex(piece => piece.Id == "fruit"), CountKind.Cleared, count) };
            editor.Session.Edit("目标", draft => draft.Load(level));
            Ui.Q<TextField>("seed-field").value = Seed.ToString();
            Press(KeyCode.F5);
            yield return null;
            var play = editor.Trial.Play;
            var scout = new BoardRunner();
            var picker = new Rng(Seed);
            Assert.IsTrue(RandomPlayer.TryStep(scout, scout.NewGame(play.State.Config, Seed), ref picker, out var input, out _));
            play.Submit(input);
            Assert.AreEqual(count == 1 ? Outcome.Won : Outcome.OutOfMoves, play.State.Outcome);
            var end = Ui.Q("end-panel");
            for (float limit = Time.realtimeSinceStartup + 20f; end.style.display != DisplayStyle.Flex && Time.realtimeSinceStartup < limit;) yield return null;
            Assert.AreEqual(DisplayStyle.Flex, end.style.display.value);
            Assert.AreEqual(count == 1 ? "目标完成了" : "步数用完了", end.Q<Label>(className: "end-title").text);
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
