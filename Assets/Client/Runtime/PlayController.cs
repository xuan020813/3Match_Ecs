using System;
using System.IO;
using Match3.Content;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 游戏场景：载入一关，开局，把鼠标的动作交给 <see cref="PlaySession"/>。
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
        [Tooltip("连胜奖励送哪些棋子，写编号，例如 rocket。全部放得下才一起放。要在关卡外面算好再给，现在先手动填")]
        [SerializeField] string[] streakGifts = new string[0];
        [Tooltip("带进来哪些备战道具，写棋子的编号。放得下几颗先放几颗")]
        [SerializeField] string[] preBoosts = new string[0];

        GameAssets assets;
        LevelAssets loaded;
        PlaySession session;
        bool saved;
        string status = "", message = "";
        GUIStyle label, button;

        /// <summary>资源载入完、开局以后才有。</summary>
        public GameState State => session?.State;
        public Replay Replay => session.Replay;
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
                loaded = await LevelAssets.LoadAsync(assets, level, streakGifts, preBoosts);
                board.Ground = loaded.Ground;
                if (this == null) assets.Dispose();   // 载入途中场景关了
                else NewGame();
            }
            catch (Exception e)
            {
                if (this == null) return;   // 场景关了，资源跟着收走，没读完的自然读不到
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
            session = new PlaySession(config, seed, keys, board, loaded.Views);
            saved = false;
            message = "";
            FitCamera();
            UpdateStatus();
        }

        /// <summary>走一步。画面还在播时不接受。</summary>
        public StepResult Submit(PlayerInput input)
        {
            var result = session.Submit(input);
            if (result.Legal) AfterStep();
            return result;
        }

        void AfterStep()
        {
            UpdateStatus();
            if (session.Over) SaveReplay();
        }

        /// <summary>把这一局存成录像，返回文件位置。</summary>
        public string SaveReplay()
        {
            string path = session.SaveReplay();
            saved = true;
            message = "录像已保存：" + Path.GetFileName(path);
            return path;
        }

        void Update()
        {
            if (session == null || board.Busy || session.Over) return;
            int steps = Replay.Steps.Count;
            if (Input.GetMouseButtonDown(0)) session.Press(CellUnderPointer());
            else if (Input.GetMouseButton(0)) session.Drag(CellUnderPointer());
            else if (Input.GetMouseButtonUp(0)) session.Release(CellUnderPointer());
            if (Replay.Steps.Count > steps) AfterStep();
        }

        int CellUnderPointer() => board.CellAt(camera.ScreenToWorldPoint(Input.mousePosition));

        /// <summary>整个棋盘都在画面里，四周留一点边，上面留出放文字的地方。</summary>
        void FitCamera()
        {
            float height = State.Board.Height + 2.5f, width = State.Board.Width + 1f;
            camera.orthographicSize = Mathf.Max(height, width / camera.aspect) / 2f;
            camera.transform.position = new Vector3(0f, 0.5f, -10f);
        }

        void UpdateStatus() => status = State.Outcome switch
        {
            Outcome.Won => "目标完成了",
            Outcome.OutOfMoves => "步数用完了",
            Outcome.Stuck => "没有能走的了",
            _ => "剩余步数 " + State.MovesLeft,
        };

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
            if (session == null) return;
            if (GUI.Button(new Rect(30, 90, 200, 56), "重新开始", button) && !board.Busy) NewGame();
            if (GUI.Button(new Rect(30, 160, 200, 56), saved ? "再存一次" : "保存录像", button)) SaveReplay();
            if (session.CanBuy && GUI.Button(new Rect(250, 90, 200, 56), "买 5 步", button)) Submit(PlayerInput.Buy(5));
        }
    }
}
