using System;
using System.Collections.Generic;
using System.IO;
using Match3.Content;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 正在玩的一局：把操作交给核心算，让画面播放，同时记下录像。游戏和关卡编辑器的试玩用的是同一份。
    /// 拖动或先后点两格是交换，点一下能触发的棋子是触发。手里拿着道具时，点和拖都是用它，见 <see cref="Take"/>。
    /// 步数用完了可以买，见 <see cref="Buy"/>；玩家很久没有动，会说一声该提示哪一步，见 <see cref="Hinted"/>。
    /// </summary>
    public sealed class PlaySession
    {
        readonly BoardRunner runner = new BoardRunner();
        readonly BoardView board;
        readonly IReadOnlyList<PieceView> views;
        int pressed = -1, selected = -1;

        /// <param name="keys">开局带着哪些 key。</param>
        /// <param name="views">每种棋子的预制体，和内容里的棋子一一对应。</param>
        public PlaySession(GameConfig config, ulong seed, IReadOnlyCollection<string> keys, BoardView board, IReadOnlyList<PieceView> views)
        {
            this.board = board;
            this.views = views;
            State = runner.NewGame(config, seed, keys);
            Replay = Replay.Start(config, seed, keys);
            board.Show(State, views);
        }

        public GameState State { get; }
        public Replay Replay { get; }
        public bool Over => State.Outcome != Outcome.Playing;

        /// <summary>先点了一格，等着点旁边的来交换；没有就是 −1。</summary>
        public int Selected => selected;

        /// <summary>走一步。画面还在播时不接受。</summary>
        public StepResult Submit(PlayerInput input)
        {
            if (board.Busy) throw new InvalidOperationException("上一步还没有播完。");
            var result = runner.Step(State, input);
            if (result.Legal)
            {
                Replay.Add(input, result.Checksum);
                (idle, nextHint, hint) = (0f, HintAfter, null);
                board.Play(result.Events);
            }
            else if (input.Kind == InputKind.Booster) return result;
            else if (result.Reject == Reject.NoEffect) board.PlaySwapBack(input.From, input.To);
            else if (result.Reject == Reject.NotSwappable) board.PlayBlocked(input.From, input.To);
            return result;
        }

        /// <summary>不等动画，直接看这一步的结果。</summary>
        public void Skip() => board.Show(State, views);

        // ---- 买步 ----

        /// <summary>步数用完了，画面也演完了，可以买步接着玩。别的输法不行，见 <see cref="BoardRunner.CanBuy"/>。</summary>
        public bool CanBuy => !board.Busy && runner.CanBuy(State);

        /// <summary>加几步接着玩，可以送几颗棋子。钱由外面先收好；录像里会记下买了什么，后端照收到的钱去对。</summary>
        public StepResult Buy(int moves, params string[] gifts) => Submit(PlayerInput.Buy(moves, gifts));

        // ---- 提示 ----

        /// <summary>多久没有动就提示，单位是秒；一直不动，每隔多久再提示一次。</summary>
        public const float HintAfter = 7f, HintEvery = 2f;

        float idle, nextHint = HintAfter;
        Hint hint;   // 走了一步才会变，所以只找一次

        /// <summary>该提示了：晃一晃 <see cref="Hint.From"/>，亮一亮 <see cref="Hint.Cells"/>。怎么画由听的人定。</summary>
        public event Action<Hint> Hinted;

        /// <summary>每帧叫一次。正在演的、手里拿着道具的时候不算；走成了一步就重新数，换了没有用的不算走。</summary>
        public void Tick(float seconds)
        {
            if (Over || board.Busy || Held != null) return;
            idle += seconds;
            if (idle < nextHint) return;
            nextHint = idle + HintEvery;
            hint ??= runner.FindHint(State);
            if (hint != null) Hinted?.Invoke(hint);
        }

        // ---- 道具 ----

        /// <summary>手里拿着的道具，没有就是 null。</summary>
        public BoosterDef Held { get; private set; }

        /// <summary>这个道具现在能不能拿：「不用选」的，要用得成才能。画面还在播也不能。</summary>
        public bool CanTake(BoosterDef booster)
            => !board.Busy && !Over && (booster.Pick != BoosterPick.None || runner.Look(State, PlayerInput.Use(booster.Id)) == Reject.None);

        /// <summary>拿起来，等着选格子；已经拿着它，就是放下。「不用选」的直接用掉。</summary>
        public void Take(BoosterDef booster)
        {
            bool held = Held == booster;
            PutDown();
            if (held || !CanTake(booster)) return;
            if (booster.Pick == BoosterPick.None) Submit(PlayerInput.Use(booster.Id));
            else Held = booster;
        }

        public void PutDown()
        {
            Held = null;
            pressed = selected = -1;
        }

        /// <summary>手里的道具能不能选这一格。</summary>
        public bool CanPick(int cell) => Held != null && runner.CanPick(State, Held.Id, cell);

        /// <summary>手里的道具用在这里，会打到哪几格；用不了就是空的。</summary>
        /// <param name="to">「换两格」的，另外一格。</param>
        public void Look(int cell, int to, List<BoosterHit> hits) => runner.Look(State, PlayerInput.Use(Held.Id, cell, to), hits);

        /// <summary>用掉手里的，用成了就放下；用不了什么也不发生，还拿着。</summary>
        bool Use(int cell, int to = -1)
        {
            if (!Submit(PlayerInput.Use(Held.Id, cell, to)).Legal) return false;
            PutDown();
            return true;
        }

        // ---- 手势，格子不在棋盘上就是 −1 ----

        public void Press(int cell) => pressed = cell;

        /// <summary>按着移到了这一格，到了相邻的格子就交换。</summary>
        public void Drag(int cell)
        {
            if (pressed < 0 || cell < 0 || board.Busy || Over || !State.Board.Adjacent(pressed, cell)) return;
            if (Held == null) Submit(PlayerInput.Swap(pressed, cell));
            else if (Held.Pick == BoosterPick.Pair) Use(pressed, cell);
            pressed = selected = -1;
        }

        public void Release(int cell)
        {
            if (pressed >= 0 && cell == pressed && !board.Busy && !Over) Tap(cell);
            pressed = -1;
        }

        void Tap(int cell)
        {
            if (Held != null)
            {
                if (Held.Pick == BoosterPick.Cell) Use(cell);
                else if (selected < 0 || !State.Board.Adjacent(selected, cell) || !Use(selected, cell)) selected = CanPick(cell) ? cell : -1;
                return;
            }
            if (selected >= 0 && State.Board.Adjacent(selected, cell)) { Submit(PlayerInput.Swap(selected, cell)); selected = -1; }
            else selected = Submit(PlayerInput.Click(cell)).Legal ? -1 : cell;
        }

        // ---- 录像 ----

        /// <summary>录像放在哪里。</summary>
        public static string ReplayFolder => Application.isEditor ? Path.Combine(Path.GetDirectoryName(Application.dataPath), "Replays") : Path.Combine(Application.persistentDataPath, "Replays");

        /// <summary>把这一局存成录像，返回文件位置。</summary>
        public string SaveReplay()
        {
            Directory.CreateDirectory(ReplayFolder);
            string path = Path.Combine(ReplayFolder, Replay.Level + "-" + Replay.Seed + ".json");
            File.WriteAllText(path, Replay.ToJson());
            return path;
        }
    }
}
