using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>「全局配置」最下面的「收集」：盘面上有「棋子目标」的每一组要收集什么。卡片上也列出来，点「去改」到这里。</summary>
    public sealed partial class LevelEditorController
    {
        /// <summary>加一种时先填这么多。</summary>
        const int UsualCollect = 10;

        ScrollView drawerBody;
        VisualElement collectSection, collectRows;
        (int Group, int At) openCollect;   // 展开的是哪一组的第几条，组号 0 是都收着

        void BindCollects()
        {
            drawerBody = root.Q<ScrollView>(className: "drawer-body");
            collectSection = root.Q("collect-section");
            collectRows = root.Q("collect-rows");
        }

        void RenderCollects()
        {
            collectSection.style.display = Draft.Groups.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            collectRows.Clear();
            for (int i = 0; i < Draft.Groups.Count; i++)
            {
                var group = Draft.Groups[i];
                collectRows.Add(CollectHead(group, i));
                for (int at = 0; at < group.Collects.Count; at++) collectRows.Add(CollectEntry(group.Group, at, group.Collects[at]));
                if (group.Collects.Count == 0) collectRows.Add(Small("还没有写要收集什么，不能玩", "small-name", "collect-missing"));
            }
        }

        VisualElement CollectHead(GroupGoal group, int at)
        {
            var head = new VisualElement();
            head.AddToClassList("collect-head");
            var square = new VisualElement { pickingMode = PickingMode.Ignore };
            square.AddToClassList("collect-square");
            square.style.backgroundColor = MarkLooks.OfGroup(group.Group);
            head.Add(square);
            head.Add(Small(group.Group + " 组", "small-name", "collect-group"));
            head.Add(Small(string.Join("、", Draft.CollectorsIn(group.Group).Select(one => one.Piece.Name + " " + one.Count + " 颗")), "small-name", "collect-members"));
            Movers(head, at, Draft.Groups.Count, "几组要同一种时，先给排在上面的", by => Edit("收集的先后", draft => draft.MoveGroup(group.Group, by)));
            var add = Choice("加一种", false, null, group.Collects.Count < CollectsLeft.Most ? "给这一组加一种要收集的" : "一组最多写 " + CollectsLeft.Most + " 种");
            add.clicked += () => ShowCollectable(group.Group, add);
            add.SetEnabled(group.Collects.Count < CollectsLeft.Most);
            head.Add(add);
            return head;
        }

        void ShowCollectable(int group, VisualElement under)
        {
            var menu = new GenericDropdownMenu();
            var able = Draft.CollectableBy(group);
            foreach (var piece in able) menu.AddItem(piece.Name, false, () => AddCollect(group, files.IndexOf(piece)));
            if (able.Count == 0) menu.AddDisabledItem("这一组的几种棋子没有都能收集的", false);
            menu.DropDown(under.worldBound, under, DropdownMenuSizeMode.Content);
        }

        void AddCollect(int group, int piece)
        {
            var color = FreeColor(piece, Draft.CollectsOf(group).Where(one => one.Piece == piece).Select(one => one.Color).ToList());
            openCollect = (group, Draft.CollectsOf(group).Count);
            ChangeCollects(group, list => list.Add(new Collect(piece, UsualCollect, color)));
        }

        void ChangeCollects(int group, Action<List<Collect>> change) => Edit("收集", draft =>
        {
            var collects = draft.CollectsOf(group).ToList();
            change(collects);
            draft.SetCollects(group, collects);
        });

        VisualElement CollectEntry(int group, int at, Collect collect)
        {
            bool open = openCollect == (group, at);
            var entry = Entry(looks.Icon(collect.Piece, collect.Color, 20), looks.NameOf(collect.Piece, collect.Color), "", open, () => { openCollect = open ? default : (group, at); RenderCollects(); }, out var row);
            var amount = Number(collect.Count, 1, "要几个", count => ChangeCollects(group, list => list[at] = new Collect(collect.Piece, count, collect.Color)));
            amount.name = "collect-" + group + "-" + at;
            row.Add(amount);
            row.Add(RowIcon(Glyphs.Cross(14, Plain), true, "不收集这种", () => { openCollect = default; ChangeCollects(group, list => list.RemoveAt(at)); }));
            var colors = ColorsOf(collect.Piece);
            if (!open || colors.Count < 2) return entry;
            var choices = Detail(entry, "颜色");
            foreach (var (name, color) in colors.Prepend(("不限", Colors.None))) choices.Add(Choice(name, collect.Color == color, () => ChangeCollects(group, list => list[at] = new Collect(collect.Piece, collect.Count, color))));
            return entry;
        }

        /// <summary>卡片上的一段：这一组要收集什么。盘面上还没有这一组就不写。</summary>
        void AddCollectNote(VisualElement into, int group)
        {
            if (!(Draft.CollectsOf(group) is IReadOnlyList<Collect> collects)) return;
            into.Add(Small(group + " 组要收集", "choice-label"));
            var row = new VisualElement();
            row.AddToClassList("collect-note");
            var list = new VisualElement();
            list.AddToClassList("collect-note-list");
            foreach (var collect in collects)
            {
                var icon = looks.Icon(collect.Piece, collect.Color, 20);
                list.Add(icon);
                list.Add(Small(collect.Count.ToString(), "small-name", "collect-note-count"));
            }
            if (collects.Count == 0) list.Add(Small("还没有写", "small-name", "collect-note-missing"));
            row.Add(list);
            row.Add(Choice("去改", false, () =>
            {
                SetPopup(Popup.Global);
                drawerBody.schedule.Execute(() => drawerBody.ScrollTo(collectSection));   // 刚打开，要等它排好
            }, "打开「全局配置」最下面的「收集」"));
            into.Add(row);
        }
    }
}
