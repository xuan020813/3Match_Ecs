using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>「全局配置」里的颜色份数、补充口、补充表，和「补充口」笔刷：棋盘上怎么画，卡片上选哪张表。</summary>
    public sealed partial class LevelEditorController
    {
        VisualElement shareRows, entranceRow, tableRows;
        Button newTable;
        char openTable;      // 展开的是哪一张，'\0' 是都收着
        int openItem = -1;   // 那一张里展开的是第几样
        char heldTable;      // 「补充口」笔刷用哪一张，'\0' 是照「补充」

        bool HoldsEntrance => tool == Tool.Brush && held.Mark == CellMark.Entrance;
        /// <summary>那张表去掉了就是 −1，正好是 <see cref="Entrance.NoTable"/>。</summary>
        int HeldTable => Draft.Tables.FindIndex(table => table.Letter == heldTable);

        void BindRefill()
        {
            shareRows = root.Q("share-rows");
            entranceRow = root.Q("entrance-row");
            tableRows = root.Q("table-rows");
            newTable = root.Q<Button>("new-table");
            newTable.clicked += () =>
            {
                Edit("新建补充表", draft => OpenTable(draft.AddTable()));
                ShowTables();
            };
        }

        void OpenTable(char letter)
        {
            openTable = letter;
            openItem = -1;
        }

        /// <summary>滚到最下面那张表。刚画完，要等它排好。</summary>
        void ShowTables() => drawerBody.schedule.Execute(() => drawerBody.ScrollTo(newTable));

        void RenderRefill()
        {
            RenderShares();
            entranceRow.Clear();
            entranceRow.Add(Choice("每列最上面", Draft.Entrances == null, UseUsualEntrances, "新的棋子从每一列最上面那一格进来"));
            entranceRow.Add(Choice(Draft.Entrances == null ? "自己指定" : "自己指定，" + Draft.Entrances.Count + " 格", Draft.Entrances != null, () => Edit("补充口", draft => draft.ChooseEntrances()), "先照每列最上面标好，再用「标记」里的「补充口」画、用橡皮擦"));
            tableRows.Clear();
            for (int i = 0; i < Draft.Tables.Count; i++) tableRows.Add(TableEntry(i));
            newTable.SetEnabled(Draft.CanAddTable);
        }

        void UseUsualEntrances()
        {
            void Use() => Edit("补充口", draft => draft.UseUsualEntrances());
            if (Draft.Tables.Count == 0) Use();
            else modal.Ask("每列最上面", "补充表要写在自己指定的补充口上。改成每列最上面，" + Draft.Tables.Count + " 张表会一起去掉，撤销能回来。", null, ("去掉", Use));
        }

        // ---- 颜色的份数 ----

        void RenderShares()
        {
            shareRows.Clear();
            var open = LevelDraft.AllColors.Where(color => (Draft.Colors & (Colors)color.Value) != 0).ToList();
            if (open.Count < 2) return;
            bool even = Draft.ColorShares.Left == Colors.None;   // 没有写，就是各一份
            long total = even ? open.Count : Draft.ColorShares.Total;
            VisualElement row = null;
            foreach (var (name, value) in open)
            {
                var color = (Colors)value;
                int share = even ? 1 : Draft.ColorShares[color];
                row = new VisualElement();
                row.AddToClassList("share-row");
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("share-dot");
                dot.style.backgroundColor = MarkLooks.Of(color);
                row.Add(dot);
                row.Add(Small(name, "small-name", "share-name"));
                var field = Number(share, 1, name + "色占几份，抽颜色时份数越多越常见", next => Edit("颜色份数", draft => draft.SetShare(color, next)), TableTools.MostNumber);
                field.name = "share-" + name;
                row.Add(field);
                row.Add(Small(Mathf.RoundToInt(100f * share / total) + "%", "spawn-share"));
                shareRows.Add(row);
            }
            var same = Choice("都一样多", false, () => Edit("颜色份数", draft => draft.ColorShares = default));
            same.AddToClassList("share-even");
            same.SetEnabled(!even);
            row.Add(same);
        }

        // ---- 补充表 ----

        void EditTable(int at, Func<RefillTable, RefillTable> change) => Edit("改补充表", draft => draft.Tables[at] = change(draft.Tables[at]));

        void EditItems(int at, Action<List<RefillItem>> change) => EditTable(at, table =>
        {
            var items = table.Items.ToList();
            change(items);
            return TableTools.With(table, items);
        });

        VisualElement TableEntry(int at)
        {
            var table = Draft.Tables[at];
            bool open = table.Letter == openTable;
            int count = Draft.CountUsing(at);
            string used = count == 0 ? "没有补充口用它" : count + " 格在用";
            var entry = Entry(TableIcon(table.Letter), "表 " + table.Letter, open ? used : NameOf(table.Pick) + "，" + table.Items.Count + " 种，" + used, open, () => { OpenTable(open ? default : table.Letter); RenderRefill(); }, out var head);
            head.Add(RowIcon(Glyphs.Cross(14, Plain), true, "去掉这张表，用它的补充口改成照「补充」", () => Edit("去掉补充表", draft => draft.RemoveTable(at))));
            if (open) FillTable(entry, at, table);
            return entry;
        }

        static string NameOf(RefillPick pick) => Labels.Of(typeof(RefillPick)).Find(label => label.Value == (int)pick).Name;

        /// <summary>和棋盘上那一条同一个颜色、同一个字。</summary>
        static VisualElement TableIcon(char letter)
        {
            var icon = Small(letter.ToString(), "small-name", "table-icon");
            icon.style.backgroundColor = MarkLooks.LineOf(CellMark.Entrance);
            icon.style.color = MarkLooks.Ink;
            return icon;
        }

        void FillTable(VisualElement entry, int at, RefillTable table)
        {
            var body = new VisualElement();
            body.AddToClassList("table-body");
            entry.Add(body);

            var picks = new VisualElement();
            picks.AddToClassList("choices");
            foreach (var (name, value) in Labels.Of(typeof(RefillPick)))
            {
                var pick = (RefillPick)value;
                picks.Add(Choice(name, table.Pick == pick, () => EditTable(at, now => TableTools.Picking(now, pick)), pick == RefillPick.InOrder ? "一样一样照先后放，每个补充口各数各的"
                    : pick == RefillPick.ByShare ? "按份数抽一种，不到「最少」的先抽" : "从上往下一样一样试，试中就是它"));
            }
            body.Add(picks);

            var columns = TableTools.ColumnsOf(table.Pick);
            var heads = new VisualElement();
            heads.AddToClassList("table-heads");
            foreach (var column in columns) heads.Add(Small(column.Name, "small-name", "table-head"));
            body.Add(heads);
            for (int i = 0; i < table.Items.Count; i++) AddItem(body, at, table, i, columns);
            if (table.Items.Count == 0) body.Add(Small("还没有写放什么，不能玩", "small-name", "collect-missing"));

            if (table.Pick == RefillPick.InOrder)
            {
                var rounds = new VisualElement();
                rounds.AddToClassList("table-foot");
                rounds.Add(Small("循环", "small-name"));
                rounds.Add(Number(table.Rounds, 1, "从头到尾一共放几轮", number => EditTable(at, now => TableTools.Repeated(now, number)), TableTools.MostNumber));
                rounds.Add(Small("轮", "small-name"));
                body.Add(rounds);
            }

            var foot = new VisualElement();
            foot.AddToClassList("table-foot");
            var add = Choice("加一种", false, null, "同一种棋子可以加好几次，点开各设各的");
            add.clicked += () =>
            {
                var menu = new GenericDropdownMenu();
                foreach (var item in brushes.Where(item => item.Piece != null && TableTools.CanRefill(item.Piece)))
                    menu.AddItem(item.Name, false, () => EditItems(at, items => items.Add(TableTools.NewItem(files.IndexOf(item.Piece), table.Pick))));
                menu.DropDown(add.worldBound, add, DropdownMenuSizeMode.Content);
            };
            foot.Add(add);
            foot.Add(Small(table.Pick == RefillPick.InOrder ? "放完了，照「补充」" : table.Pick == RefillPick.ByShare ? "都到上限了，照「补充」" : "都没中，照「补充」", "small-name", "table-after"));
            body.Add(foot);
        }

        /// <summary>一样一行，点名字展开：单独设的几项和先后。</summary>
        void AddItem(VisualElement body, int at, RefillTable table, int nth, IReadOnlyList<TableColumn> columns)
        {
            var item = table.Items[nth];
            var piece = files.Pieces[item.Piece];
            bool open = nth == openItem;
            void Change(Func<RefillItem, RefillItem> how) => EditItems(at, items => items[nth] = how(items[nth]));

            var row = new VisualElement { tooltip = open ? "点一下收起来" : "点一下展开，单独设它，或者换先后" };
            row.AddToClassList("table-row");
            row.EnableInClassList("table-row--open", open);
            row.Add(Dressed(piece, item.Openings, 20));
            row.Add(Small(piece.Name, "small-name", "table-name"));
            foreach (var column in columns)
            {
                var field = column.Unlimited is int none
                    ? NumberOrNone(column.Of(item), column.Least, none, column.Tip, number => Change(now => column.With(now, number)), column.Most)
                    : (VisualElement)Number(column.Of(item), column.Least, column.Tip, number => Change(now => column.With(now, number)), column.Most);
                field.AddToClassList("table-number");
                field.name = "table-" + nth + "-" + column.Name;
                row.Add(field);
            }
            row.Add(RowIcon(Glyphs.Cross(14, Plain), true, "这张表不放它", () => { openItem = -1; EditItems(at, items => items.RemoveAt(nth)); }));
            row.RegisterCallback<ClickEvent>(_ => { openItem = open ? -1 : nth; RenderRefill(); });
            body.Add(row);
            if (!open) return;

            var block = new VisualElement();
            block.AddToClassList("inside");
            AddSettings(block, piece, item.Openings, false, (_, how) => Change(now =>
            {
                var settings = now.Openings.ToList();
                how(settings);
                return TableTools.Copy(now, settings);
            }));
            Movers(SettingRow(block, "先后", false), nth, table.Items.Count, table.Pick == RefillPick.ByShare ? "按份数抽，先后不影响" : "上面的先放、先试", by => { openItem += by; EditItems(at, items => LevelDraft.Move(items, nth, by)); });
            body.Add(block);
        }

        /// <summary>填一个数，清空或者填的不是数就是「不限」。</summary>
        static TextField NumberOrNone(int value, int least, int none, string tooltip, Action<int> change, int most)
        {
            const string None = "不限";
            var field = new TextField { value = value == none ? None : value.ToString(), isDelayed = true, tooltip = tooltip };
            field.AddToClassList("number");
            field.RegisterValueChangedCallback(e => change(int.TryParse(e.newValue, out int number) ? Mathf.Clamp(number, least, most) : none));
            field.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            return field;
        }

        // ---- 棋盘上、笔刷卡片上 ----

        /// <summary>自己指定的一直画着；平常的只在拿着「补充口」时画，淡一点，好看出从哪里改起。</summary>
        void NoteEntrances(BoardNotes notes)
        {
            notes.UsualEntrances = Draft.Entrances == null;
            if (Draft.Entrances != null) notes.Entrances = Draft.Entrances.Select(one => (one.Key, one.Value == Entrance.NoTable ? "" : Draft.Tables[one.Value].Letter.ToString()));
            else if (HoldsEntrance) notes.Entrances = Draft.UsualEntrances.Select(at => (at, ""));
        }

        void AddEntranceChoices(VisualElement into)
        {
            void Use(char letter)
            {
                heldTable = letter;
                RenderBrushes();
            }

            var row = SettingRow(into, "刷上去的用哪一张", false);
            row.Add(Choice("照「补充」", HeldTable == Entrance.NoTable, () => Use(default), "和没有表时一样"));
            foreach (var table in Draft.Tables) row.Add(Choice("表 " + table.Letter, table.Letter == heldTable, () => Use(table.Letter), NameOf(table.Pick) + "，" + table.Items.Count + " 种"));
            if (Draft.Entrances == null) into.Add(Small("现在是每列最上面。画了就变成自己指定，原来的几格都留着。", "small-name", "brush-note"));
            var link = new Button(() =>
            {
                SetPopup(Popup.Global);
                ShowTables();
            }) { text = "改补充表", tooltip = "打开「全局配置」里的「补充表」" };
            link.AddToClassList("card-link");
            into.Add(link);
        }
    }
}
