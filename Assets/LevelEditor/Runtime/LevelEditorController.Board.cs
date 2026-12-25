using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>棋盘上的鼠标：拿着工具时拖框，空手时点选；和跟着鼠标的软件光标。</summary>
    public sealed partial class LevelEditorController
    {
        static readonly Color Green = new Color(0.35f, 0.9f, 0.45f), Red = new Color(1f, 0.35f, 0.3f), Orange = new Color(1f, 0.65f, 0.1f);
        static readonly Color BoxYellow = new Color(227 / 255f, 179 / 255f, 65 / 255f), BoxRed = new Color(248 / 255f, 81 / 255f, 73 / 255f);
        static readonly Color PickBlue = new Color(88 / 255f, 166 / 255f, 1f), Idle = new Color(1f, 1f, 1f, 0.35f);
        static readonly Color Plain = new Color(0.9f, 0.92f, 0.95f);   // 图形平常的颜色，和 .level-editor 的字一样
        const float BoxFill = 0.32f;
        const int SmallestCell = 20;

        // 四个角的面板给棋盘留多少，在 USS 里写。
        static readonly CustomStyleProperty<float> SideMargin = new CustomStyleProperty<float>("--board-margin-side");
        static readonly CustomStyleProperty<float> TopMargin = new CustomStyleProperty<float>("--board-margin-top");
        static readonly CustomStyleProperty<float> BottomMargin = new CustomStyleProperty<float>("--board-margin-bottom");

        BoardFrame frame;
        readonly Picker picker = new Picker();
        Vector2 margin;
        Tool tool;
        (Vector2Int From, Vector2Int To)? box;   // 正在拖的框
        bool straight;                           // 按着 Shift
        Vector2Int? hover, pressed;              // pressed：空手按下的那一格，拖开了就不算点
        Vector2 pointer;
        bool overBoard;
        VisualElement cursor, cursorBody;
        Label cursorLabel;
        string cursorShows;

        void BindBoard()
        {
            frame = new BoardFrame { focusable = true };
            frame.AddToClassList("editor-board");
            editorView.Insert(0, frame);   // 在所有面板下面
            frame.RegisterCallback<GeometryChangedEvent>(_ => { if (session != null) FitBoard(); });
            frame.RegisterCallback<PointerDownEvent>(OnPointerDown);
            frame.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            frame.RegisterCallback<PointerUpEvent>(OnPointerUp);
            frame.RegisterCallback<PointerLeaveEvent>(_ => { overBoard = false; hover = null; ShowPreview(); });
            root.RegisterCallback<CustomStyleResolvedEvent>(e => ReadMargins(e.customStyle));
            ReadMargins(root.customStyle);
            cursor = root.Q("editor-cursor");
            cursorBody = root.Q("cursor-body");
            cursorLabel = root.Q<Label>("cursor-label");
        }

        void ReadMargins(ICustomStyle style)
        {
            style.TryGetValue(SideMargin, out float side);
            style.TryGetValue(TopMargin, out float top);
            style.TryGetValue(BottomMargin, out float bottom);
            margin = new Vector2(side, Mathf.Max(top, bottom));
            if (session != null) FitBoard();
        }

        /// <summary>一格多大按最大的棋盘定，所以换大小不会忽大忽小，也不会钻到面板下面。</summary>
        void FitBoard()
        {
            const float Around = 24f;
            var room = frame.layout.size - margin * 2f - Vector2.one * Around;
            if (float.IsNaN(room.x)) return;
            float cell = Mathf.Max(SmallestCell, Mathf.Floor(Mathf.Min(room.x / LevelDraft.MostWidth, room.y / LevelDraft.MostHeight)));
            frame.Fit(Draft.Width, Draft.Height, cell);
            var notes = new BoardNotes();
            if (!layers.Cells.Hidden) notes.Holes = Draft.Cells(Ground.Hole);
            notes.Locked = Draft.Pieces.Where(one => layers.Visible(one.Piece) && layers.Locked(one.Piece)).Select(one => one.Area);
            if (layers.Visible(null) && layers.InFocus(null)) notes.Random = Draft.Cells(Ground.Random);
            if (layers.MarksShown) notes.Marks = CellMarks.Tinted.SelectMany(Draft.Cells, (mark, at) => (at, mark));
            if (layers.MarksShown) NoteEntrances(notes);
            var clear = Draft.Pieces.Where(one => layers.Visible(one.Piece) && layers.InFocus(one.Piece)).ToList();
            notes.Groups = clear.Select(one => (one.Area, Group: LevelDraft.GroupOf(one.Settings))).Where(one => one.Group != 0);
            notes.Counts = clear.SelectMany(one => one.Settings.Select(setting => setting.Value).OfType<ColorCounts>(), (one, counts) => (one.Area, counts));
            notes.Badges = clear.Select(one => (one.Area, stage.BadgesOf(one).Select(Drawn))).ToList();
            frame.Write(notes);
            ShowPreview();
        }

        // ---- 鼠标 ----

        void OnPointerDown(PointerDownEvent e)
        {
            frame.Focus();
            if (e.button != 0) return;
            var at = frame.At(e.position);
            if (tool == Tool.None) { pressed = at; return; }
            if (!Draft.Inside(at)) return;
            frame.CapturePointer(e.pointerId);
            straight = e.shiftKey;
            box = (at, at);
            ShowPreview();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (box != null && e.button == 1) { BackOut(); return; }
            overBoard = true;
            pointer = e.position;
            straight = e.shiftKey;
            var at = frame.At(e.position);
            if (pressed != at) pressed = null;
            hover = Draft.Inside(at) ? at : (Vector2Int?)null;
            if (box != null) box = (box.Value.From, at);
            ShowPreview();
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (frame.HasPointerCapture(e.pointerId)) frame.ReleasePointer(e.pointerId);
            if (e.button != 0) return;
            if (tool == Tool.None && pressed is Vector2Int at)
            {
                if (Draft.Inside(at)) picker.Click(Draft, layers, at);
                else picker.Clear();
                RenderBrushes();
            }
            pressed = null;
            if (box == null) return;
            var area = BoxTools.Box(box.Value.From, box.Value.To, straight, Draft);
            box = null;
            Apply(area);
        }

        /// <summary>整个框一起生效，是撤销里的一步。</summary>
        void Apply(RectInt area)
        {
            List<string> failed = null;
            var used = held;
            switch (tool)
            {
                case Tool.Brush when used.Mark is CellMark mark: Edit("标" + used.Name, draft => failed = BoxTools.Paint(draft, layers, mark, area, HeldTable)); break;
                case Tool.Brush: Edit("画" + used.Name, draft => failed = BoxTools.Paint(draft, layers, used.Piece, heldSettings, area)); break;
                case Tool.Eraser: Edit("擦", draft => failed = BoxTools.Erase(draft, layers, area)); break;
                case Tool.Destroy: Edit("销毁", draft => failed = BoxTools.Destroy(draft, layers, area)); break;
            }
            if (failed.Count > 0) Say("有 " + failed.Count + " 处没有改成：" + string.Join("、", failed.Distinct()));
            if (tool != Tool.Brush) return;
            memory.Favorites.Used(used.Id);
            memory.Save();
            RenderBrushes();
        }

        void SetShift(bool on)
        {
            straight = on;
            ShowPreview();
        }

        // ---- 手里的工具 ----

        void Hold(Tool next)
        {
            box = null;
            tool = next;
            RenderBrushes();
            FitBoard();   // 拿着「补充口」时，没有自己指定的也画出来
        }

        void Toggle(Tool which) => Hold(tool == which ? Tool.None : which);

        // ---- 预览 ----

        /// <summary>松开以后会改到哪里：拖着框就是整个框，没拖就是指着的那一格。</summary>
        void ShowPreview()
        {
            if (session == null) return;
            if (box != null)
            {
                frame.Mark("tool", new[] { BoxTools.Box(box.Value.From, box.Value.To, straight, Draft) }, tool == Tool.Destroy ? BoxRed : BoxYellow, BoxFill);
                return;
            }
            if (!(hover is Vector2Int at)) { frame.Unmark("tool"); return; }
            var one = new RectInt(at, Vector2Int.one);
            switch (tool)
            {
                case Tool.Brush:
                    var area = LevelDraft.AreaOf(held.Piece, at, heldSettings);
                    area.SetMinMax(area.min, Vector2Int.Min(area.max, new Vector2Int(Draft.Width, Draft.Height)));
                    frame.Mark("tool", new[] { area }, WhyNotHere(at) == null ? Green : Red, 0.3f);
                    break;
                case Tool.Eraser:
                    var gone = BoxTools.ErasedAt(Draft, layers, at).Select(piece => piece.Area).ToList();
                    if (BoxTools.ErasesRandom(Draft, layers, at) || BoxTools.ErasesMarks(Draft, layers, at)) gone.Add(one);
                    if (gone.Count > 0) frame.Mark("tool", gone, BoxYellow, BoxFill);
                    else frame.Mark("tool", new[] { one }, Idle, 0.08f);
                    break;
                case Tool.Destroy: frame.Mark("tool", new[] { one }, BoxRed, 0.35f); break;
                default: frame.Mark("tool", new[] { one }, Idle, 0.05f); break;
            }
        }

        string WhyNotHere(Vector2Int at) => held.Mark is CellMark mark ? BoxTools.WhyNotPaint(Draft, layers, mark, at) : BoxTools.WhyNotPaint(Draft, layers, held.Piece, at, heldSettings);

        // ---- 软件光标 ----

        /// <summary>拿着工具、鼠标在棋盘上时，藏起系统的光标，换成一个小圆点，旁边是拿着的东西。</summary>
        void UpdateCursor()
        {
            bool show = overBoard && !Playing && !modal.IsOpen && tool != Tool.None;
            if (UnityEngine.Cursor.visible == show) UnityEngine.Cursor.visible = !show;
            cursor.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            var at = cursor.parent.WorldToLocal(pointer);
            cursor.style.left = at.x;
            cursor.style.top = at.y;
            cursorLabel.text = CursorText();

            string shows = tool + (tool == Tool.Brush ? held.Id + BoardStage.KeyOf(heldSettings) : "");
            if (shows == cursorShows) return;
            cursorShows = shows;
            cursorBody.Clear();
            cursorBody.EnableInClassList("cursor-body--eraser", tool == Tool.Eraser);
            cursorBody.EnableInClassList("cursor-body--destroy", tool == Tool.Destroy);
            cursorBody.Add(tool == Tool.Brush ? IconOf(held, heldSettings, 28) : tool == Tool.Eraser ? Glyphs.Eraser(20, BoxYellow) : Glyphs.Destroy(20, BoxRed));
        }

        string CursorText()
        {
            string line = straight ? " · 直线" : "";
            if (tool == Tool.Eraser) return "橡皮：" + (layers.Focus == null ? "全部" : layers.Focus.Name) + line;
            if (tool == Tool.Destroy) return "销毁" + line;
            string why = box == null && hover is Vector2Int at ? WhyNotHere(at) : null;
            return held.Name + (HoldsEntrance && HeldTable != Entrance.NoTable ? " · 表 " + heldTable : "") + (why == null ? line : "：" + why);
        }
    }
}
