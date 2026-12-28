using System;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>步数用完了买几步接着玩；很久没有动，框出该走哪一步。</summary>
    sealed partial class TrialView
    {
        const int BoughtMoves = 5;
        const float HintSeconds = 1f;
        static readonly Color HintColor = new Color(140 / 255f, 220 / 255f, 1f);

        /// <summary>第几次买送什么，买得再多也照最后一行。抄的是 Legacy 的价目表，在游戏里由外面给，这里不收钱。</summary>
        static readonly string[][] Gifts =
        {
            new string[0], new[] { "rocket" }, new[] { "rocket", "bomb" }, new[] { "bomb", "rainbow" }, new[] { "rainbow", "rainbow" },
        };

        Hint hint;
        float hinting;   // 提示还要框多久
        int hintStep;    // 是在第几步以后提示的，又走了一步就收起来

        /// <summary>这一次买送什么。这一局里不会有的不送。</summary>
        string[] NextGifts
        {
            get
            {
                int bought = play.Replay.Steps.Count(step => step.Input.Kind == InputKind.Buy);
                var here = PiecesInPlay.Of(config);
                return Gifts[Math.Min(bought, Gifts.Length - 1)].Where(id => here.Any(piece => config.Pieces[piece].Id == id)).ToArray();
            }
        }

        void BuyMoves()
        {
            if (play == null || !play.CanBuy) return;
            end.style.display = UnityEngine.UIElements.DisplayStyle.None;
            endSeen = false;
            Do(() => play.Buy(BoughtMoves, NextGifts));
        }

        /// <summary>要动的那一颗框得最亮，换到哪里是虚线，凑在一起的只涂一层。</summary>
        void ShowHint()
        {
            hinting = board.Busy || play.Held != null || play.State.StepCount != hintStep ? 0f : hinting - Time.unscaledDeltaTime;
            if (hinting <= 0f)
            {
                foreach (var mark in new[] { "hint", "hint-to", "hint-cells" }) Frame.Unmark(mark);
                return;
            }
            Frame.Mark("hint-cells", hint.Cells.Where(cell => cell != hint.From).Select(AreaOf), HintColor, 0.25f, Edge.None);
            Frame.Mark("hint-to", hint.To == hint.From ? new RectInt[0] : new[] { AreaOf(hint.To) }, HintColor, 0.08f, Edge.Dashed);
            Frame.Mark("hint", new[] { AreaOf(hint.From) }, HintColor, 0.35f);
        }
    }
}
