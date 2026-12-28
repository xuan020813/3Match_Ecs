using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Authoring;
using Match3.Client;
using Match3.Content;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 试玩：在同一个场景里玩正在编辑的样子，不用先保存。左边是棋盘和道具，右边是种子、key、快慢、单步和录像。
    /// 规则、画面、录像都和游戏里的一样，用的是同一个 <see cref="PlaySession"/>。
    /// </summary>
    sealed partial class TrialView
    {
        const float Fast = 3f, BannerFade = 0.15f;
        const int LargestCell = 100;
        static readonly Color DoneGreen = new Color(89 / 255f, 230 / 255f, 115 / 255f);

        readonly VisualElement view, end;
        readonly LevelFiles files;
        readonly BoardView board;
        readonly IReadOnlyList<PieceView> views;
        readonly GoalLooks looks;
        readonly Action closed;
        readonly VisualElement goals, endNote;
        readonly TextField seedField;
        readonly Toggle single;
        readonly DropdownField speed, replays;
        readonly Button pause;
        readonly Label moves, status, about, message, banner;
        readonly Dictionary<string, Toggle> keys = new Dictionary<string, Toggle>();
        string id, title;
        GameConfig config;
        PlaySession play;
        Replay watched;    // 正在放的录像，自己玩的时候是 null
        int nextStep;
        bool paused;       // 录像停着
        bool stopped;      // 单步停着，等着点「下一步」
        bool endSeen;
        float pace = 1f;   // 写进 Time.timeScale 的快慢
        int shownStep;     // 目标的数字、能拿哪些道具，是第几步演完时的，−1 是还没有写
        float shuffling;   // 「重排」还要横多久
        int counted = -1;  // 胜利秀演到还剩几步没有用，不在演就是 −1

        public TrialView(VisualElement view, LevelFiles files, BoardView board, IReadOnlyList<PieceView> views, IReadOnlyList<BoosterAsset> boosters, GoalLooks looks, Action closed)
        {
            this.view = view;
            this.files = files;
            this.board = board;
            this.views = views;
            this.boosters = boosters;
            this.looks = looks;
            this.closed = closed;
            goals = view.Q("play-goals");
            end = view.Q("end-panel");
            endNote = view.Q("end-note");
            seedField = view.Q<TextField>("play-seed");
            single = view.Q<Toggle>("play-single");
            speed = view.Q<DropdownField>("play-speed");
            replays = view.Q<DropdownField>("replay-list");
            pause = view.Q<Button>("replay-pause");
            moves = view.Q<Label>("play-moves");
            status = view.Q<Label>("play-status");
            about = view.Q<Label>("play-draft");
            message = view.Q<Label>("replay-message");
            banner = view.Q<Label>("play-banner");
            boosterRow = view.Q("play-boosters");
            boosterHint = view.Q<Label>("play-booster-hint");

            foreach (var key in files.Rules.Replaces.Select(rule => rule.Key).Distinct())
            {
                keys[key] = new Toggle(key);
                view.Q("play-keys").Add(keys[key]);
            }
            On("play-back", Close);
            On("play-seed-clear", () => seedField.value = "");
            On("play-seed-keep", () => { if (play != null) seedField.value = play.Replay.Seed.ToString(); });
            On("play-restart", Restart);
            On("play-next", () => stopped = false);
            On("play-skip", () => { stopped = false; play?.Skip(); });
            On("replay-save", SaveReplay);
            On("replay-refresh", ListReplays);
            On("replay-play", Watch);
            On("replay-pause", () => paused = !paused);
            On("end-buy", BuyMoves);
            On("end-restart", Restart);
            On("end-look", () => end.style.display = DisplayStyle.None);
            On("end-back", Close);
            single.RegisterValueChangedCallback(_ => stopped = false);
            board.Acted += act => stopped |= Open && single.value && act != PieceAct.Land;   // 落地跟着下落，不单独算一步
            board.Shuffling += seconds => shuffling = seconds;
            board.ShowCounted += left => counted = left;

            Frame.style.flexGrow = 1f;
            view.Q("play-board").Insert(0, Frame);   // 「重排」盖在它上面
            Frame.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 1) PutDown();
                if (Takes(e.button) && endSeen && !board.Busy) end.style.display = DisplayStyle.Flex;   // 看完盘面，点一下棋盘，结束的面板再出来
                if (Takes(e.button)) { Frame.CapturePointer(e.pointerId); play.Press(CellAt(e.position)); }
            });
            Frame.RegisterCallback<PointerMoveEvent>(e =>
            {
                pointer = e.position;
                if (e.button == 1) PutDown();   // 按着左键再按右键，UI Toolkit 当成移动发过来
                if (Takes(0) && Frame.HasPointerCapture(e.pointerId)) Do(() => play.Drag(CellAt(e.position)));
            });
            Frame.RegisterCallback<PointerLeaveEvent>(_ => pointer = null);
            Frame.RegisterCallback<PointerUpEvent>(e =>
            {
                Frame.ReleasePointer(e.pointerId);
                if (Takes(e.button)) Do(() => play.Release(CellAt(e.position)));
            });
        }

        void On(string button, Action click) => view.Q<Button>(button).clicked += click;

        public bool Open { get; private set; }
        public BoardFrame Frame { get; } = new BoardFrame();
        /// <summary>正在玩的这一局，开不了局就是 null。</summary>
        public PlaySession Play => play;
        /// <summary>录像从头到尾放完了。</summary>
        public bool Watched => watched != null && nextStep == watched.Steps.Count && !board.Busy;

        /// <param name="id">录像照它分关卡。</param>
        /// <param name="text">关卡现在的内容，和存下来的文件一样写法。</param>
        /// <param name="where">一句话说它存了没有。</param>
        /// <param name="seed">0 是随机。</param>
        public void Start(string id, string name, string text, string where, ulong seed)
        {
            this.id = id;
            title = name + "，" + where;
            config = files.ConfigOf(id, text);
            ListBoosters();
            Open = true;
            view.style.display = DisplayStyle.Flex;
            view.Q<Label>("play-level").text = name;
            seedField.value = seed > 0 ? seed.ToString() : "";
            message.text = "";
            ListReplays();
            Restart();
            view.Focus();
        }

        public void Close()
        {
            Open = false;
            play = null;
            watched = null;
            Time.timeScale = pace = 1f;
            Frame.Unmark("selected");
            view.style.display = DisplayStyle.None;
            closed();
        }

        /// <summary>每帧叫一次。</summary>
        public void Tick()
        {
            if (play == null) return;
            Frame.Fit(config.Level.Width, config.Level.Height, Mathf.Clamp(Mathf.Floor(Mathf.Min(Frame.layout.width / config.Level.Width, Frame.layout.height / config.Level.Height)), 1f, LargestCell));
            if (!board.Busy) (shuffling, counted) = (0f, -1);   // 演完了，跳过了，或者重开了
            float wanted = stopped ? 0f : speed.index == 1 ? Fast : 1f;
            if (wanted != pace) Time.timeScale = pace = wanted;   // 没有变就不写，动画监视还要用它放慢、暂停

            moves.text = "剩余步数 " + (counted >= 0 ? counted : play.State.MovesLeft);
            status.text = watched != null ? "录像 " + nextStep + " / " + watched.Steps.Count + (paused ? "（停着）" : "") : stopped ? "单步：点「下一步」接着演" : "";
            pause.text = paused ? "继续" : "暂停";
            int at = play.Held == null ? play.Selected : -1;   // 拿着道具时，框由 Aim 画
            if (at >= 0) Frame.Mark("selected", new[] { AreaOf(at) }, Color.white, 0.12f);
            else Frame.Unmark("selected");
            Aim();
            if (watched == null) play.Tick(Time.unscaledDeltaTime);   // 玩家想了多久，和动画的快慢没有关系
            ShowHint();
            ShowBanner();
            if (!board.Busy && shownStep != play.State.StepCount)
            {
                shownStep = play.State.StepCount;
                ShowGoals();
                ShowTakeable();
            }
            if (watched != null && !paused && !board.Busy) StepReplay();   // 先把开局的样子写好，再走第一步
            if (!play.Over || board.Busy || endSeen || watched != null) return;
            endSeen = true;
            ShowEnd(play.State.Outcome);
        }

        /// <summary>每条目标还差几个。规则一下子就算完了，画面还要演一会儿，所以等演完再写。</summary>
        void ShowGoals()
        {
            goals.style.display = play.State.Goals.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            goals.Clear();
            foreach (var one in play.State.Goals)
            {
                var row = new VisualElement();
                row.AddToClassList("play-goal");
                row.Add(looks.Icon(one.Goal, 28));
                // 最常见的「消除」不写。
                row.Add(Write(looks.NameOf(one.Goal) + (one.Goal.OfCells || one.Goal.Kind == CountKind.Cleared ? "" : " " + GoalLooks.KindOf(one.Goal.Kind)), "play-goal-name"));
                if (one.Done) row.Add(Glyphs.Tick(18, DoneGreen));
                else
                {
                    row.Add(Write("还差", "play-goal-word"));
                    row.Add(Write(one.Left.ToString(), "play-goal-left"));
                }
                goals.Add(row);
            }
        }

        /// <summary>洗牌的时候，棋盘中间横一条「重排」。用的是棋子的时间，所以快慢、单步都和棋子一样；一出来就是满的，单步停在这里也看得清。</summary>
        void ShowBanner()
        {
            banner.style.display = shuffling > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (shuffling <= 0f) return;
            var place = Frame.RectOf(new RectInt(0, 0, Frame.Columns, Frame.Rows));
            float height = Frame.Cell * 1.7f;
            (banner.style.left, banner.style.top, banner.style.width, banner.style.height) = (place.x, place.center.y - height / 2f, place.width, height);
            banner.style.fontSize = Frame.Cell * 0.85f;
            banner.style.opacity = Mathf.Min(1f, shuffling / BannerFade);
            shuffling -= Time.deltaTime;
        }

        void ShowEnd(Outcome outcome)
        {
            bool won = outcome == Outcome.Won;
            end.Q<Label>(className: "end-title").text = won ? "过关" : outcome == Outcome.Stuck ? "没有能走的了" : "步数用完了";
            endNote.Clear();
            var missing = play.State.Goals.Where(one => !one.Done).ToList();
            if (won) endNote.Add(Write("还剩 " + play.State.MovesLeft + " 步", "end-word"));
            else if (missing.Count > 0) endNote.Add(Write("还差", "end-word"));
            if (!won)
                foreach (var one in missing)
                {
                    endNote.Add(looks.Icon(one.Goal, 22));
                    endNote.Add(Write(one.Left.ToString(), "end-left"));
                }
            var buy = end.Q<Button>("end-buy");
            buy.style.display = play.CanBuy ? DisplayStyle.Flex : DisplayStyle.None;
            buy.text = "买 " + BoughtMoves + " 步" + (NextGifts.Length == 0 ? "" : "，送" + string.Join("和", NextGifts.Select(id => config.Pieces.First(piece => piece.Id == id).Name)));
            end.style.display = DisplayStyle.Flex;
        }

        static Label Write(string text, string look)
        {
            var label = new Label(text);
            label.AddToClassList(look);
            return label;
        }

        // ---- 开局、操作 ----

        void Restart()
        {
            if (seedField.value.Length == 0) Begin(config, BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0), ChosenKeys());
            else if (ulong.TryParse(seedField.value, out ulong seed)) Begin(config, seed, ChosenKeys());
            else { seedField.value = ""; Restart(); }
            watched = null;
        }

        string[] ChosenKeys() => keys.Where(one => one.Value.value).Select(one => one.Key).ToArray();

        /// <param name="opening">这一关，加上这一局送的。</param>
        void Begin(GameConfig opening, ulong seed, IReadOnlyCollection<string> with)
        {
            stopped = endSeen = false;
            shownStep = aimed.Step = -1;
            end.style.display = DisplayStyle.None;
            play = new PlaySession(opening, seed, with, board, views);
            play.Hinted += found => (hint, hinting, hintStep) = (found, HintSeconds, play.State.StepCount);
            hinting = 0f;
            about.text = title + "\n这一局的种子：" + seed;
        }

        bool Takes(int button) => button == 0 && play != null && watched == null;

        /// <summary>走一步；选了「瞬间」就不演。</summary>
        void Do(Action step)
        {
            int before = play.Replay.Steps.Count;
            step();
            if (play.Replay.Steps.Count > before) AfterStep();
        }

        void AfterStep() { if (speed.index == 2 && !single.value) play.Skip(); }

        int CellAt(Vector2 position)
        {
            var at = Frame.At(position);
            var cells = play.State.Board;
            return cells.Inside(at.x, at.y) && cells.Exists(cells.Cell(at.x, at.y)) ? cells.Cell(at.x, at.y) : -1;
        }

        // ---- 录像 ----

        void SaveReplay()
        {
            if (play == null) return;
            string path = play.SaveReplay();
            ListReplays();
            replays.value = Path.GetFileNameWithoutExtension(path);
            message.text = "存在 " + path.Replace('\\', '/');
        }

        /// <summary>这一关的，新的在前。</summary>
        void ListReplays()
        {
            var found = !Directory.Exists(PlaySession.ReplayFolder) ? new List<string>()
                : new DirectoryInfo(PlaySession.ReplayFolder).GetFiles(id + "-*.json").OrderByDescending(file => file.LastWriteTimeUtc).Select(file => Path.GetFileNameWithoutExtension(file.Name)).Where(name => ulong.TryParse(name.Substring(id.Length + 1), out _)).ToList();
            replays.choices = found;
            replays.SetValueWithoutNotify(found.Contains(replays.value) ? replays.value : found.FirstOrDefault() ?? "");
        }

        void Watch()
        {
            if (string.IsNullOrEmpty(replays.value)) { message.text = "这一关还没有录像"; return; }
            GameConfig opening;
            try
            {
                watched = Replay.Parse(File.ReadAllText(Path.Combine(PlaySession.ReplayFolder, replays.value + ".json")));
                opening = config.WithGifts(watched.Streak, watched.PreBoosts);
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is ArgumentException) { message.text = "这个录像放不了：" + e.Message; return; }
            nextStep = 0;
            paused = false;
            Begin(opening, watched.Seed, watched.Keys);
            message.text = watched.ContentVersion == config.Version && watched.RulesVersion == BoardRunner.RulesVersion ? "" : "录的时候，关卡、棋子或者规则和现在不一样，放到后面可能对不上";
        }

        void StepReplay()
        {
            if (nextStep >= watched.Steps.Count) { paused = true; return; }
            var step = watched.Steps[nextStep++];
            var result = play.Submit(step.Input);
            AfterStep();
            if (result.Legal && result.Checksum == step.Checksum) return;
            paused = true;
            message.text = "第 " + nextStep + " 步开始和录的时候不一样，停在这里";
        }
    }
}
