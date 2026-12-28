using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Authoring;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>棋盘下面那一排道具。拿着的时候，棋盘上不能选的格子压暗，指针指着的会打到哪几格框出来。</summary>
    sealed partial class TrialView
    {
        const int MostKeys = 9;
        static readonly Color Gold = new Color(1f, 215 / 255f, 106 / 255f), PaleGold = new Color(1f, 215 / 255f, 106 / 255f, 0.55f);

        readonly IReadOnlyList<BoosterAsset> boosters;
        readonly VisualElement boosterRow;
        readonly Label boosterHint;
        readonly List<(BoosterDef Def, VisualElement Slot)> slots = new List<(BoosterDef, VisualElement)>();
        readonly List<BoosterHit> hits = new List<BoosterHit>();
        Vector2? pointer;   // 指针在棋盘那一块的哪里，不在上面是 null
        (BoosterDef Held, int Step, int Over, int First) aimed;   // 棋盘上的框是照什么画的

        // ---- 一排道具 ----

        /// <summary>内容里有哪些就摆哪些，先后照资产里排的。一个都没有，这一排就不占地方。</summary>
        void ListBoosters()
        {
            slots.Clear();
            boosterRow.Clear();
            foreach (var def in config.Boosters.OrderBy(def => boosters.TakeWhile(asset => asset.name != def.Id).Count()))
            {
                var slot = SlotOf(def, boosters.FirstOrDefault(asset => asset.name == def.Id)?.Icon, slots.Count + 1);
                slots.Add((def, slot));
                boosterRow.Add(slot);
            }
            boosterRow.style.display = boosterHint.style.display = slots.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        VisualElement SlotOf(BoosterDef def, Sprite icon, int number)
        {
            var slot = new VisualElement { name = "booster-" + def.Id };
            slot.AddToClassList("booster");
            var box = new VisualElement();
            box.AddToClassList("booster-box");
            if (icon != null)
            {
                var picture = new Image { sprite = icon, scaleMode = ScaleMode.ScaleToFit };
                picture.AddToClassList("booster-icon");
                box.Add(picture);
            }
            if (number <= MostKeys) box.Add(Write(number.ToString(), "booster-key"));
            slot.Add(box);
            slot.Add(Write(def.Name, "booster-name"));
            slot.RegisterCallback<ClickEvent>(_ => Take(def));
            return slot;
        }

        /// <summary>现在拿不了的变淡。洗不洗得成要试过才知道，所以一步演完才看一次。</summary>
        void ShowTakeable()
        {
            foreach (var (def, slot) in slots) slot.SetEnabled(watched == null && play.CanTake(def));
        }

        void Take(BoosterDef def) { if (play != null && watched == null) Do(() => play.Take(def)); }

        /// <returns>手里有没有东西可以放。</returns>
        bool PutDown()
        {
            if (play?.Held == null) return false;
            play.PutDown();
            return true;
        }

        /// <summary>数字和点那个道具一样，Esc 放下手里的。</summary>
        /// <returns>这个键用上了没有。</returns>
        public bool OnKey(KeyCode key)
        {
            if (key == KeyCode.Escape) return PutDown();
            int at = key - KeyCode.Alpha1;
            if (at < 0 || at >= Math.Min(slots.Count, MostKeys)) return false;
            if (slots[at].Slot.enabledSelf) Take(slots[at].Def);
            return true;
        }

        static string HowToUse(BoosterDef def)
        {
            if (def.Pick == BoosterPick.Pair) return "拖一下，挨着的两格直接换";
            if (def.Effects.TryGet(out Explosion explosion) && explosion.Area.Shape == AreaShape.LineCross) return "点一格，打这一整排和一整列";
            return def.Targets == BoosterTargets.Plain ? "点一颗普通棋子，同色的全部消掉" : "点一格，敲一下";
        }

        // ---- 拿着的时候，棋盘上画什么 ----

        /// <summary>每帧叫一次，拿的、指的、局面都没有变就不重画：能不能选要一格一格地问。</summary>
        void Aim()
        {
            var held = board.Busy ? null : play.Held;
            int over = held != null && pointer is Vector2 at ? CellAt(at) : -1, first = held != null ? play.Selected : -1;
            var now = (held, play.State.StepCount, over, first);
            if (now == aimed) return;
            if (held != aimed.Held || play.State.StepCount != aimed.Step) ShowHeld(held);
            aimed = now;
            ShowHits(held, over, first);
        }

        /// <summary>拿着的是哪个，怎么用，哪些格子不能选。</summary>
        void ShowHeld(BoosterDef held)
        {
            boosterHint.text = held == null ? "" : held.Name + "：" + HowToUse(held) + "。右键、Esc 或者再点一次图标就放下";
            foreach (var (def, slot) in slots) slot.EnableInClassList("booster--held", def == held);
            var cells = play.State.Board;
            if (held == null) Frame.Unmark("dim");
            else Frame.Mark("dim", Enumerable.Range(0, cells.CellCount).Where(cell => cells.Exists(cell) && !play.CanPick(cell)).Select(AreaOf), BoardFrame.CellColor, 0.78f, Edge.None);
        }

        /// <summary>框出会打到哪几格：实线是打中的，虚线是顺带的。爆炸打一大片时，中间那一格亮一点。</summary>
        /// <param name="over">指针指着哪一格。</param>
        /// <param name="first">「换两格」先点好了哪一格。</param>
        void ShowHits(BoosterDef held, int over, int first)
        {
            hits.Clear();
            bool wide = false;
            if (held != null)
            {
                int from = first >= 0 ? first : over;
                play.Look(from, over, hits);
                if (hits.Count == 0 && held.Pick == BoosterPick.Pair && play.CanPick(from)) hits.Add(new BoosterHit(from, false));   // 另一格还没有指好
                wide = held.Effects.TryGet(out Explosion _) && hits.Count(hit => !hit.Passing) > 1;
            }
            Frame.Mark("hit", Cells(hit => !hit.Passing && (!wide || hit.Cell == over)), Gold, 0.2f);
            Frame.Mark("range", Cells(hit => !hit.Passing && wide && hit.Cell != over), PaleGold, 0.12f, Edge.Thin);
            Frame.Mark("beside", Cells(hit => hit.Passing), Gold, 0.08f, Edge.Dashed);

            IEnumerable<RectInt> Cells(Func<BoosterHit, bool> which) => hits.Where(which).Select(hit => AreaOf(hit.Cell));
        }

        RectInt AreaOf(int cell) => new RectInt(play.State.Board.X(cell), play.State.Board.Y(cell), 1, 1);
    }
}
