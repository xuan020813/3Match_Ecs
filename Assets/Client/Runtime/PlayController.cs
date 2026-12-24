using System;
using System.IO;
using Match3.Content;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 玩一局：开局、收集操作、交给核心算、让画面播放，同时记下录像。拖动或先后点两格是交换，点一下能触发的棋子是触发。
    /// </summary>
    public sealed class PlayController : MonoBehaviour
    {
        [SerializeField] BoardView board;
        [SerializeField] new Camera camera;
        [SerializeField] string level = "demo";
        [Tooltip("资源从哪里来")]
        [SerializeField] AssetSource source;
        [Tooltip("资源服务器地址，只有从服务器更新时用")]
        [SerializeField] string server = "";
        [Tooltip("固定的种子，方便重现；0 是每局随机。接上后端以后由后端给")]
        [SerializeField] long fixedSeed;
        [Tooltip("开局带着哪些 key，棋盘规则的「替换」照它换棋子，例如 super_ball。要在关卡外面判断好再给，现在先手动填")]
        [SerializeField] string[] keys = new string[0];

        readonly BoardRunner runner = new BoardRunner();
        GameAssets assets;
        LevelAssets loaded;
        GameState state;
        Replay replay;
        bool saved;
        int pressed = -1, selected = -1;
        string status = "", message = "";
        GUIStyle label, button;

        /// <summary>资源载入完、开局以后才有。</summary>
        public GameState State => state;
        public Replay Replay => replay;
        public bool Busy => board.Busy;

        void Awake()
        {
            useGUILayout = false;
        }

        async void Start()
        {
            status = "正在载入…";
            try
            {
                assets = await GameAssets.OpenAsync(source, server, (done, total) => message = "下载 " + done * 100 / total + "%");
                loaded = await LevelAssets.LoadAsync(assets, level);
                if (this == null) assets.Dispose();   // 载入途中场景关了
                else NewGame();
            }
            catch (Exception e)
            {
                status = "载入失败";
                message = e.Message;
                Debug.LogException(e);
            }
        }

        void OnDestroy() => assets?.Dispose();

        public void NewGame()
        {
            ulong seed = fixedSeed != 0 ? unchecked((ulong)fixedSeed) : BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0);
            var config = loaded.Config;
            foreach (var key in keys)
                if (!config.Rules.Uses(key)) Debug.LogWarning("棋盘规则的「替换」里没有用到「" + key + "」这个 key，带上它不会有变化，看看是不是写错了。", this);
            state = runner.NewGame(config, seed, keys);
            replay = Replay.Start(config, seed, keys);
            saved = false;
            pressed = selected = -1;
            message = "";
            board.Show(state, loaded.Views);
            FitCamera();
            UpdateStatus();
        }

        /// <summary>走一步。画面还在播时不接受。</summary>
        public StepResult Submit(PlayerInput input)
        {
            if (board.Busy) throw new InvalidOperationException("上一步还没有播完。");
            var result = runner.Step(state, input);
            if (result.Legal)
            {
                replay.Add(input, result.Checksum);
                board.Play(result.Events);
                UpdateStatus();
                if (result.Outcome != Outcome.Playing) SaveReplay();
            }
            else if (result.Reject == Reject.NoEffect) board.PlaySwapBack(input.From, input.To);
            else if (result.Reject == Reject.NotSwappable) board.PlayBlocked(input.From, input.To);
            return result;
        }

        /// <summary>把这一局存成录像，返回文件位置。</summary>
        public string SaveReplay()
        {
            string folder = Application.isEditor ? Path.Combine(Path.GetDirectoryName(Application.dataPath), "Replays") : Path.Combine(Application.persistentDataPath, "Replays");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, replay.Level + "-" + replay.Seed + ".json");
            File.WriteAllText(path, replay.ToJson());
            saved = true;
            message = "录像已保存：" + Path.GetFileName(path);
            return path;
        }

        void Update()
        {
            if (state == null || board.Busy || state.Outcome != Outcome.Playing) return;
            if (Input.GetMouseButtonDown(0)) pressed = CellUnderPointer();
            if (pressed < 0) return;
            int under = CellUnderPointer();
            if (Input.GetMouseButton(0))
            {
                if (under < 0 || !state.Board.Adjacent(pressed, under)) return;
                Submit(PlayerInput.Swap(pressed, under));   // 拖到了相邻的格子
                pressed = selected = -1;
            }
            else
            {
                if (under == pressed) Tap(pressed);
                pressed = -1;
            }
        }

        void Tap(int cell)
        {
            if (selected >= 0 && state.Board.Adjacent(selected, cell)) { Submit(PlayerInput.Swap(selected, cell)); selected = -1; }
            else selected = Submit(PlayerInput.Click(cell)).Legal ? -1 : cell;
        }

        int CellUnderPointer() => board.CellAt(camera.ScreenToWorldPoint(Input.mousePosition));

        /// <summary>整个棋盘都在画面里，四周留一点边，上面留出放文字的地方。</summary>
        void FitCamera()
        {
            float height = state.Board.Height + 2.5f, width = state.Board.Width + 1f;
            camera.orthographicSize = Mathf.Max(height, width / camera.aspect) / 2f;
            camera.transform.position = new Vector3(0f, 0.5f, -10f);
        }

        void UpdateStatus() => status = state.Outcome == Outcome.Playing ? "剩余步数 " + state.MovesLeft : "步数用完了";

        void OnGUI()
        {
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 36 };
                button = new GUIStyle(GUI.skin.button) { fontSize = 28 };
            }
            GUI.Label(new Rect(30, 20, 600, 60), status, label);
            GUI.Label(new Rect(30, 230, 900, 60), message, label);
            if (state == null) return;
            if (GUI.Button(new Rect(30, 90, 200, 56), "重新开始", button) && !board.Busy) NewGame();
            if (GUI.Button(new Rect(30, 160, 200, 56), saved ? "再存一次" : "保存录像", button)) SaveReplay();
        }
    }
}
