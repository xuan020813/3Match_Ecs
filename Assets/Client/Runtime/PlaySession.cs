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
    /// 拖动或先后点两格是交换，点一下能触发的棋子是触发。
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
                board.Play(result.Events);
            }
            else if (result.Reject == Reject.NoEffect) board.PlaySwapBack(input.From, input.To);
            else if (result.Reject == Reject.NotSwappable) board.PlayBlocked(input.From, input.To);
            return result;
        }

        /// <summary>不等动画，直接看这一步的结果。</summary>
        public void Skip() => board.Show(State, views);

        // ---- 手势，格子不在棋盘上就是 −1 ----

        public void Press(int cell) => pressed = cell;

        /// <summary>按着移到了这一格，到了相邻的格子就交换。</summary>
        public void Drag(int cell)
        {
            if (pressed < 0 || cell < 0 || board.Busy || Over || !State.Board.Adjacent(pressed, cell)) return;
            Submit(PlayerInput.Swap(pressed, cell));
            pressed = selected = -1;
        }

        public void Release(int cell)
        {
            if (pressed >= 0 && cell == pressed && !board.Busy && !Over) Tap(cell);
            pressed = -1;
        }

        void Tap(int cell)
        {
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
