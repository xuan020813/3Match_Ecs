using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>笔刷卡片上能单独设的每一项，一项一行。改的是手上拿着的还是点选的那一颗，由卡片定。</summary>
    public sealed partial class LevelEditorController
    {
        /// <summary>改一项：第一个是哪一项，里面装着的那一颗的也一样；第二个是怎么改。</summary>
        delegate void Change(OpeningField field, Action<List<Opening>> how);

        /// <param name="turnable">按 R 能换它的方向。</param>
        /// <returns>有几项可以设。</returns>
        int AddSettings(VisualElement into, PieceDef piece, IReadOnlyList<Opening> now, bool turnable, Change change)
        {
            var fields = PieceSettings.ChoicesOf(piece).ToList();
            foreach (var (component, field) in fields)
            {
                void Choose(object value) => change(field, settings => PieceSettings.Set(settings, field, value));
                object value = PieceSettings.Of(now, field);
                var row = SettingRow(into, field.Name, turnable && PieceSettings.Turns(field));
                if (field.Type == typeof(ColorCounts)) AddCounts(into, row, component, (ColorCounts?)value, PieceSettings.HealthOf(piece, now), Choose);
                else if (field.Type == typeof(PieceRef)) AddInside(into, row, component, field, now, change);
                else if (field.Component.Type == typeof(PieceGroup)) AddGroups(into, row, piece, (int?)value ?? 0, field.Otherwise, Choose);
                else if (field.Type == typeof(Directions)) AddFacings(row, PieceSettings.FacingOf(piece, now), Choose);
                else AddOptions(row, component, field, value == null ? (int?)null : (int)value, Choose);
            }
            return fields.Count;
        }

        static VisualElement SettingRow(VisualElement into, string name, bool turnable)
        {
            var head = new VisualElement { tooltip = turnable ? "按 R 换下一个方向" : "" };
            head.AddToClassList("choice-head");
            head.Add(Small(name, "choice-label"));
            if (turnable) head.Add(Small("R", "corner", "corner--beside"));
            into.Add(head);
            var row = new VisualElement();
            row.AddToClassList("choices");
            into.Add(row);
            return row;
        }

        static Button Choice(string text, bool on, Action click, string tooltip = "")
        {
            var button = new Button(click) { text = text, tooltip = tooltip };
            button.AddToClassList("choice");
            button.EnableInClassList("on", on);
            return button;
        }

        /// <summary>图在前面的按钮，没有字的就是一张图。</summary>
        static Button PictureChoice(VisualElement picture, string text, bool on, Action click, string tooltip)
        {
            var button = Choice("", on, click, tooltip);
            button.AddToClassList("choice--picture");
            button.Add(picture);
            if (text.Length > 0) button.Add(Small(text, "small-name", "choice-text"));
            return button;
        }

        /// <summary>先是「不单独设」，后面是能选的。</summary>
        static void AddOptions(VisualElement row, ComponentValue component, OpeningField field, int? now, Action<object> choose)
        {
            row.Add(Choice(field.Otherwise, now == null || field.Type == typeof(YesNo) && now == (int)YesNo.No, () => choose(null)));
            object limit = field.LimitOf(component.Boxed);
            int most = field.Type == typeof(int) && limit != null ? (int)limit : int.MaxValue;
            if (field.Type == typeof(YesNo)) row.Add(Choice("有", now == (int)YesNo.Yes, () => choose(YesNo.Yes)));
            else if (field.Type == typeof(int) && most > MostButtons)
                row.Add(Number(now ?? (limit == null ? 0 : most), 1, NoteOf(component) ?? (limit == null ? "不小于 1" : "1 到 " + most), number => choose(number), most));
            else if (field.Type == typeof(int))
                for (int i = 1; i <= most; i++) { int number = i; row.Add(Choice(i.ToString(), now == i, () => choose(number))); }
            else
                foreach (var (name, option) in Labels.Of(field.Type))
                    if (field.Allows(component.Boxed, option)) row.Add(Choice(name, now == option, () => choose(option)));
        }

        static string NoteOf(ComponentValue component)
            => component.Type.Type == typeof(Producer) ? "同一组合用一个数，改一颗，整组一起变" : component.Type.Type == typeof(Hides) ? "这种棋子每一颗都一样，改一颗，全部一起变" : null;

        static void AddFacings(VisualElement row, Directions now, Action<object> choose)
        {
            foreach (var (name, option) in Labels.Of(typeof(Directions)))
            {
                var direction = (Directions)option;
                row.Add(PictureChoice(Glyphs.Arrow(11, Plain, direction), name, now == direction, () => choose(PieceSettings.Facing(direction)), "朝" + name));
            }
        }

        // ---- 组号 ----

        void AddGroups(VisualElement into, VisualElement row, PieceDef piece, int now, string alone, Action<object> choose)
        {
            row.Add(Choice(alone, now == 0, () => choose(null)));
            foreach (int used in Draft.UsedGroups.Append(now).Where(group => group != 0).Distinct().OrderBy(group => group)) row.Add(Choice(used.ToString(), now == used, () => choose(used)));
            row.Add(Choice("新的", false, () => choose(Draft.NextGroup), "下一个没有用过的号"));
            if (now != 0 && piece.Components.TryGet(out PieceGoal _)) AddCollectNote(into, now);
        }

        // ---- 颜色次数 ----

        void AddCounts(VisualElement into, VisualElement row, ComponentValue component, ColorCounts? now, int health, Action<object> choose)
        {
            bool changes = component.Boxed is ColorHit hit && hit.Kind == ColorHitKind.Changing;
            row.Add(Choice(changes ? "不限" : "随机", now == null, () => choose(null), changes ? "每种颜色都打得动，不限次数" : "开局时随机分，加起来正好是血量"));
            row.Add(Choice("自己写", now != null, () => { if (now == null) choose(PieceSettings.SpreadCounts(Draft.Colors, health)); }, "每种颜色各能打几次，用完就打不动了"));
            if (!(now is ColorCounts counts)) return;

            var table = new VisualElement();
            table.AddToClassList("counts");
            foreach (var (name, option) in LevelDraft.AllColors)
            {
                var color = (Colors)option;
                var cell = new VisualElement();
                cell.AddToClassList("counts-cell");
                var head = Small(name, "small-name", "counts-head");
                head.style.backgroundColor = MarkLooks.Of(color);
                cell.Add(head);
                cell.Add(Number(counts[color], 0, name + "色能打几次，0 是没有这种", number =>
                {
                    var next = counts;
                    next[color] = number;
                    choose(next.Left == Colors.None ? null : (object)next);   // 全是 0 就等于没有写
                }));
                table.Add(cell);
            }
            into.Add(table);
            bool over = counts.Total > health;
            var sum = Small("加起来 " + counts.Total + " 次，" + (over ? "开局只有 " + health + " 点血，多了" : counts.Total == health ? "正好是开局的 " + health + " 点血" : "开局有 " + health + " 点血"), "small-name", "counts-sum");
            sum.EnableInClassList("counts-sum--over", over);
            into.Add(sum);
        }

        // ---- 里面装着 ----

        void AddInside(VisualElement into, VisualElement row, ComponentValue component, OpeningField field, IReadOnlyList<Opening> now, Change change)
        {
            void Choose(object value) => change(field, settings => PieceSettings.Set(settings, field, value));
            var held = PieceSettings.Of(now, field) is PieceRef inside ? inside : PieceRef.To(-1);
            bool random = component.Boxed is Container shell && shell.Random == YesNo.Yes;
            row.Add(Choice(random ? "随机" : "空的", held.IsNone, () => Choose(null), random ? "开局时随机装一种" : ""));
            var able = field.LimitOf(component.Boxed) is PieceSet set ? set.ToList() : Enumerable.Range(0, files.Pieces.Count).ToList();
            foreach (int at in able)
                row.Add(PictureChoice(icons.Of(files.Pieces[at], Array.Empty<Opening>(), 24), "", held.Index == at, () => { if (held.Index != at) Choose(PieceRef.To(at)); }, files.Pieces[at].Name));
            if (held.IsNone) return;

            var piece = files.Pieces[held.Index];
            var inner = now.First(one => one.Field == field).Inner;
            var block = new VisualElement();
            block.AddToClassList("inside");
            var head = new VisualElement();
            head.AddToClassList("inside-head");
            head.Add(Dressed(piece, inner, 20));
            head.Add(Small(piece.Name, "small-name", "inside-name"));
            block.Add(head);
            AddSettings(block, piece, inner, false, (which, how) => change(which, settings =>
            {
                var next = settings.Find(one => one.Field == field).Inner.ToList();
                how(next);
                PieceSettings.Set(settings, field, held, next.ToArray());
            }));
            into.Add(block);
        }

        // ---- 图 ----

        /// <summary>右下角加一个箭头：好些棋子没有配图，光看图不知道朝哪边。</summary>
        VisualElement Dressed(PieceDef piece, IReadOnlyList<Opening> settings, float size)
        {
            var icon = icons.Of(piece, settings, size);
            var facing = piece == null ? Directions.None : PieceSettings.FacingOf(piece, settings);
            if (facing == Directions.None) return icon;
            var arrow = Glyphs.Arrow(Mathf.Round(size * 0.5f), Color.white, facing);
            arrow.AddToClassList("icon-arrow");
            icon.Add(arrow);
            return icon;
        }

        VisualElement IconOf(PaletteItem item, IReadOnlyList<Opening> settings, float size) => item.Mark is CellMark mark ? MarkLooks.Icon(mark, size) : Dressed(item.Piece, settings, size);

        /// <summary>棋盘上棋子右下角的一样东西，大小跟着格子。</summary>
        VisualElement Drawn(Badge badge)
        {
            float cell = frame.Cell;
            if (badge.Inside == null && badge.Facing == Directions.None)
            {
                var text = Small(badge.Text, "small-name", "mark-badge");
                text.style.fontSize = Mathf.Max(8f, Mathf.Round(cell * 0.2f));
                return text;
            }
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("mark-badge");
            box.AddToClassList("mark-badge--picture");
            box.Add(badge.Inside != null ? Dressed(badge.Inside, badge.Settings, Mathf.Round(cell * 0.26f)) : Glyphs.Arrow(Mathf.Round(cell * 0.2f), Color.white, badge.Facing));
            return box;
        }
    }
}
