using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Authoring;
using Match3.Client;
using Match3.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 关卡编辑器场景：进播放模式，在 Game 视图里做关卡，看到的就是游戏里的样子。从菜单「Match3 → 关卡」打开，只在 Unity 编辑器里有。
    /// 布局从 Match3NextCore 的关卡编辑器搬来：棋盘固定在正中间，四个角浮着面板，右边中间是「全局配置」。
    /// 界面在 UI/LevelEditor.uxml，外观在 UI/LevelEditor.uss，怎么编辑在 Model 里，这里只把它们接起来：
    /// 棋盘、左下角的笔刷和单独设的几项、右边的层和检查、补充、收集、文件、目标，各在一个同名的 partial 文件里；试玩是 <see cref="TrialView"/>。
    /// </summary>
    public sealed partial class LevelEditorController : MonoBehaviour
    {
        enum Tool { None, Brush, Eraser, Destroy }
        /// <summary>同时只开一个的面板。</summary>
        enum Popup { None, Layers, Issues, Global }

        [SerializeField] UIDocument document;
        [SerializeField] BoardView board;
        [SerializeField] new Camera camera;
        [SerializeField] LevelEditorSettings settings;

        /// <summary>测试的时候换成一份临时的内容。</summary>
        internal static string ContentRoot = LevelFiles.UsualRoot;

        GameAssets assets;
        LevelFiles files;
        EditorMemory memory;
        BoardStage stage;
        PieceIcons icons;
        LevelSession session;
        List<Issue> issues;
        readonly EditorLayers layers = new EditorLayers();
        ModalLayer modal;
        TrialView trial;
        VisualElement root, editorView;
        VisualElement keys;   // 在哪里收按键
        Popup popup;
        int settingsVersion;
        IVisualElementScheduledItem checking;
        bool started;   // 换过脚本以后还在，别的都没了

        /// <summary>载入完以后才有。</summary>
        internal LevelSession Session => session;
        internal TrialView Trial => trial;
        internal BoardFrame Frame => frame;
        internal BoardStage Stage => stage;

        LevelDraft Draft => session.Draft;
        bool Playing => trial.Open;

        // ---- 开始、结束 ----

        async void Start()
        {
            started = true;
            root = document.rootVisualElement.Q("root");
            var status = root.Q<Label>("load-status");
            try
            {
                files = new LevelFiles(ContentRoot);
                memory = EditorMemory.Load();
                assets = await GameAssets.OpenAsync(AssetSource.Editor);
                var views = await LevelAssets.LoadViewsAsync(assets, files.Pieces);
                var ground = await LevelAssets.LoadGroundAsync(assets);
                var boosters = await LevelAssets.LoadBoostersAsync(assets);
                if (this == null) { assets.Dispose(); return; }   // 载入途中退出了
                board.Ground = ground;
                board.Boosters = boosters;
                stage = new BoardStage(files, board, views);
                icons = new PieceIcons(files, views, transform);
                StartCoroutine(icons.Run());
                Bind(views, boosters);
            }
            catch (Exception e)
            {
                if (this == null) return;   // 退出了，资源跟着收走，没读完的自然读不到
                status.text = "载入失败：" + e.Message;
                Debug.LogException(e);
                return;
            }
            status.style.display = DisplayStyle.None;
            root.AddToClassList("level-editor--ready");
            UnityShortcuts.StepAside();
            OpenSomething();
            frame.Focus();
        }

        void Bind(IReadOnlyList<PieceView> views, IReadOnlyList<BoosterAsset> boosters)
        {
            editorView = root.Q("editor-view");
            root.Add(modal = new ModalLayer());
            new Tips(root);
            BindBoard();
            BindBrushes();
            BindGoals();
            BindRight();
            BindRefill();
            BindCollects();
            BindFiles();
            trial = new TrialView(root.Q("play-view"), files, board, views, boosters, looks, EndTrial);
            LoadSettings();
            root.Q("editor-cursor").BringToFront();
            keys = root.panel.visualTree;   // 焦点不在任何东西上时，按键只到这里
            keys.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            keys.RegisterCallback<KeyUpEvent>(OnKeyUp, TrickleDown.TrickleDown);
            // 右键一级一级退出，输入框里不算。拖着框再按右键，UI Toolkit 当成移动发过来，见 OnPointerMove。
            editorView.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 1 || modal.IsOpen || InField(e.target)) return;
                BackOut();
                e.StopPropagation();
            });
        }

        void OnEnable()
        {
            if (!started || session != null) return;
            // 播放中改了脚本，重新载入以后界面和草稿都没了。没存的改动 OnDisable 里已经写下来。
            Debug.Log("脚本重新编译过，关卡编辑器先退出。再打开就能接着改。");
            EditorApplication.isPlaying = false;
        }

        void OnDisable()
        {
            UnityEngine.Cursor.visible = true;
            Time.timeScale = 1f;
            UnityShortcuts.ComeBack();
            session?.Keep(EditorMemory.DraftPath);
        }

        void OnDestroy()
        {
            // 它不属于这个场景，场景关了它还在。
            keys?.UnregisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            keys?.UnregisterCallback<KeyUpEvent>(OnKeyUp, TrickleDown.TrickleDown);
            icons?.Dispose();
            assets?.Dispose();
        }

        void LateUpdate()
        {
            if (session == null) return;
            if (settings.Version != settingsVersion) { LoadSettings(); Render(); }
            if (Playing) trial.Tick();
            (Playing ? trial.Frame : frame).Align(camera);
            UpdateCursor();
        }

        void LoadSettings()
        {
            settingsVersion = settings.Version;
            layers.SetCustom(settings.Layers);
        }

        static string TitleOf(LevelSession one) => one.Id.Length > 0 ? one.Id : one.Suggested.Length > 0 ? one.Suggested : "新关卡";

        /// <summary>做不成的事说一声。</summary>
        static void Say(string message) => Debug.LogWarning("关卡编辑器：" + message);

        // ---- 改、画 ----

        void Attach(LevelSession next)
        {
            session = next;
            box = null;
            picker.Clear();
            openGoal = -1;
            openCollect = default;
            openTable = heldTable = default;
            if (next.HasFile) { memory.Last = next.Id; memory.Save(); }
            Render();
        }

        /// <summary>改一次，就是撤销里的一步。</summary>
        void Edit(string name, Action<LevelDraft> change)
        {
            session.Edit(name, change);
            Render();   // 没有变化也要画：输入框里填的可能不算数，要换回来
        }

        void Undo() { if (box == null && session.Undo()) Render(); }
        void Redo() { if (box == null && session.Redo()) Render(); }

        /// <summary>草稿或者层的状态变了，全部重画，过一会儿再检查。</summary>
        void Render()
        {
            stage.Show(Draft, layers);
            FitBoard();
            RenderBrushes();
            RenderLayers();
            RenderDrawer();
            RenderFile();
            frame.Unmark("issue");
            checking?.Pause();
            checking = editorView.schedule.Execute(Check);
            checking.ExecuteLater(250);
        }

        void Check()
        {
            issues = files.Check(Draft, session.Text);
            RenderIssues();
        }

        // ---- 键盘 ----

        static bool IsShift(KeyCode key) => key == KeyCode.LeftShift || key == KeyCode.RightShift;

        static bool InField(IEventHandler target)
        {
            for (var at = target as VisualElement; at != null; at = at.parent)
                if (at is TextField || at is IntegerField) return true;
            return false;
        }

        /// <summary>让输入框里填到一半的算数。</summary>
        void Commit() => (root.focusController.focusedElement as VisualElement)?.Blur();

        void OnKeyUp(KeyUpEvent e) { if (IsShift(e.keyCode)) SetShift(false); }

        void OnKeyDown(KeyDownEvent e)
        {
            if (session == null) return;
            if (IsShift(e.keyCode)) { SetShift(true); return; }
            bool typing = InField(e.target);
            if (modal.IsOpen) { if (e.keyCode == KeyCode.Escape) { modal.Cancel(); e.StopPropagation(); } return; }
            if (e.keyCode == KeyCode.F5) { if (Playing) trial.Close(); else Play(); e.StopPropagation(); return; }
            if (Playing ? typing || e.actionKey || !trial.OnKey(e.keyCode) : !OnCommand(e, typing)) return;
            e.StopPropagation();
            root.focusController.IgnoreEvent(e);
        }

        bool OnCommand(KeyDownEvent e, bool typing)
        {
            if (e.actionKey)
                switch (e.keyCode)
                {
                    case KeyCode.S: Save(null); return true;
                    case KeyCode.Z when !typing: if (e.shiftKey) Redo(); else Undo(); return true;
                    case KeyCode.Y when !typing: Redo(); return true;
                    default: return false;
                }
            if (e.keyCode >= KeyCode.F1 && e.keyCode <= KeyCode.F12)
            {
                if (layers.Press(e.keyCode.ToString())) Render();
                return true;
            }
            if (typing)
            {
                if (e.keyCode != KeyCode.Escape) return false;
                Commit();
                frame.Focus();
                return true;
            }
            if (e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha9) return OpenGroupByKey((e.keyCode - KeyCode.Alpha0).ToString());
            switch (e.keyCode)
            {
                case KeyCode.C: Toggle(Tool.Eraser); return true;
                case KeyCode.X: Toggle(Tool.Destroy); return true;
                case KeyCode.B: TakePicked(); return true;
                case KeyCode.R: TurnHeld(); return true;
                case KeyCode.Escape: BackOut(); return true;
                default: return false;
            }
        }

        /// <summary>右键或 Esc，一次只退一级：正在拖的框、手里的工具、开着的面板、点选。</summary>
        void BackOut()
        {
            if (box != null) { box = null; ShowPreview(); }
            else if (tool != Tool.None) Hold(Tool.None);
            else if (popup != Popup.None || openGroup != null) { SetPopup(Popup.None); openGroup = null; RenderBrushes(); }
            else { picker.Clear(); RenderBrushes(); }
        }

        // ---- 试玩 ----

        void Play()
        {
            Commit();
            box = null;
            if (Stopped("试玩")) return;
            ulong seed = seedField.value.Length > 0 ? ulong.Parse(seedField.value) : 0;
            stage.Restore();
            editorView.style.display = DisplayStyle.None;
            string where = !session.HasFile ? "还没有存过" : session.Dirty ? "有改动没有存" : files.PathOf(session.Id);
            trial.Start(session.Id.Length > 0 ? session.Id : "draft", Draft.Name.Length > 0 ? Draft.Name : TitleOf(session), session.Text, where, seed);
        }

        void EndTrial()
        {
            editorView.style.display = DisplayStyle.Flex;
            Render();
            frame.Focus();
        }

        /// <summary>有不解决就不能继续的问题：说一声，把列表打开，返回 true。</summary>
        bool Stopped(string what)
        {
            Check();
            var stops = issues.Where(issue => issue.Stops).ToList();
            if (stops.Count == 0) return false;
            SetPopup(Popup.Issues);
            modal.Alert("还不能" + what, "游戏读不了这样的关卡，先解决这些：\n" + string.Join("\n", stops.Take(5).Select(issue => "· " + issue.Text)) + (stops.Count > 5 ? "\n……右上角「检查」里有全部 " + stops.Count + " 条" : ""));
            return true;
        }
    }
}
