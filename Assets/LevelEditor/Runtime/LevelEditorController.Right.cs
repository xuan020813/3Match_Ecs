using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>右边：层栏和层详情、检查、全局配置。后面三个同时只开一个。</summary>
    public sealed partial class LevelEditorController
    {
        VisualElement layerBar, layerRows, issuePanel;
        Label issueSummary;
        ScrollView issueList;
        VisualElement colorRow, spawnRows;
        DropdownField addSpawn;
        Button globalButton;
        TextField idField, nameField;
        IntegerField widthField, heightField;
        string nextField;   // 正要点进去的框，只在离开上一个框的那一下有

        void BindRight()
        {
            layerBar = root.Q("layer-bar");
            layerRows = root.Q<ScrollView>("layer-rows").contentContainer;
            issuePanel = root.Q("validation-panel");
            issueSummary = root.Q<Label>("validation-summary");
            issueList = root.Q<ScrollView>("validation-list");
            issueList.style.display = DisplayStyle.None;
            root.Q("validation-head").RegisterCallback<ClickEvent>(_ => TogglePopup(Popup.Issues));
            globalButton = root.Q<Button>("global-button");
            globalButton.clicked += () => TogglePopup(Popup.Global);
            root.Q<Button>("drawer-close").clicked += () => SetPopup(Popup.None);
            foreach (var panel in new[] { root.Q("layer-detail"), issuePanel, root.Q("drawer") })
                panel.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button != 1 || popup == Popup.None || InField(e.target)) return;
                    SetPopup(Popup.None);
                    e.StopPropagation();
                });

            idField = root.Q<TextField>("id-field");
            nameField = root.Q<TextField>("name-field");
            nameField.RegisterValueChangedCallback(e => Edit("名字", draft => draft.Name = e.newValue.Trim()));
            widthField = root.Q<IntegerField>("width-field");
            widthField.RegisterValueChangedCallback(e => Edit("大小", draft => draft.Resize(e.newValue, draft.Height)));
            heightField = root.Q<IntegerField>("height-field");
            heightField.RegisterValueChangedCallback(e => Edit("大小", draft => draft.Resize(draft.Width, e.newValue)));
            colorRow = root.Q("color-row");
            spawnRows = root.Q("spawn-rows");
            root.Q("drawer").RegisterCallback<FocusOutEvent>(e => Leave(e.relatedTarget as VisualElement), TrickleDown.TrickleDown);
            addSpawn = root.Q<DropdownField>("add-spawn");
            addSpawn.RegisterValueChangedCallback(e =>
            {
                var piece = brushes.Find(item => item.Piece != null && item.Name == e.newValue)?.Piece;
                if (piece != null) Edit("补充", draft => draft.Spawns.Add(new Spawn { Piece = piece, Weight = 1 }));
            });
        }

        // ---- 同时只开一个 ----

        void TogglePopup(Popup which) => SetPopup(popup == which ? Popup.None : which);

        void SetPopup(Popup next)
        {
            if (popup == Popup.Global) Commit();
            popup = next;
            root.Q("drawer").style.display = popup == Popup.Global ? DisplayStyle.Flex : DisplayStyle.None;
            globalButton.EnableInClassList("on", popup == Popup.Global);
            issueList.style.display = popup == Popup.Issues ? DisplayStyle.Flex : DisplayStyle.None;
            issuePanel.EnableInClassList("validation-panel--open", popup == Popup.Issues);
            if (popup != Popup.Issues) frame.Unmark("issue");
            RenderLayers();
            // 开着的盖住旁边的。
            if (popup != Popup.None) root.Q(popup == Popup.Global ? "hud-global-drawer" : "hud-top-right").BringToFront();
        }

        // ---- 层 ----

        void RenderLayers()
        {
            layerBar.Clear();
            var usual = LayerRow();
            var custom = LayerRow();
            LayerButton(usual, Small("◎", "small-name", "layer-glyph"), "全部", "F1", layers.Focus == null, () => { layers.ShowAll(); Render(); }, "都照原样显示（F1）");
            foreach (var layer in layers.All)
                LayerButton(layer.Custom ? custom : usual, LayerGlyph(layer, 15), layer.Name.Length > 3 ? layer.Name.Substring(0, 3) : layer.Name, layers.KeyOf(layer), layers.Focus == layer,
                    () => { layers.Toggle(layer); Render(); }, layer.Name + "置顶，其余变灰（" + layers.KeyOf(layer) + "）");
            var menu = Glyphs.Menu(15, Plain);
            menu.AddToClassList("menu-glyph");
            LayerButton(custom, menu, "详情", "", popup == Popup.Layers, () => TogglePopup(Popup.Layers), "每一层单独显示、隐藏、锁住（右键关闭）");

            root.Q("layer-detail").style.display = popup == Popup.Layers ? DisplayStyle.Flex : DisplayStyle.None;
            layerRows.Clear();
            layerRows.Add(Small(layers.Focus == null ? "点层名置顶" : "「" + layers.Focus.Name + "」置顶，其余变灰（F1 或再点一次回到全部）", "layer-hint"));
            foreach (var layer in layers.All) layerRows.Add(LayerLine(layer));
        }

        static VisualElement LayerGlyph(EditorLayer layer, float size)
        {
            if (layer.Glyph.Length > 0) return Small(layer.Glyph, "small-name", "layer-glyph");
            var flag = Glyphs.Flag(size, Plain);
            flag.AddToClassList("menu-glyph");
            return flag;
        }

        VisualElement LayerRow()
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("layer-bar-row");
            layerBar.Add(row);
            return row;
        }

        static void LayerButton(VisualElement row, VisualElement glyph, string name, string key, bool on, Action click, string tooltip)
        {
            var button = new Button(click) { tooltip = tooltip };
            button.AddToClassList("layer-button");
            button.EnableInClassList("on", on);
            button.Add(glyph);
            button.Add(Small(name, "small-name", "small-name--10"));
            button.Add(Small(key, "corner", "corner--key"));
            row.Add(button);
        }

        VisualElement LayerLine(EditorLayer layer)
        {
            var row = new VisualElement();
            row.AddToClassList("layer-row");
            var glyph = LayerGlyph(layer, 13);
            glyph.AddToClassList("layer-glyph--row");
            row.Add(glyph);
            var name = new Label(layer.Name + (layer.Custom ? "  ·自定义" : "")) { tooltip = "置顶 / 取消置顶" };
            name.AddToClassList("layer-name");
            name.EnableInClassList("layer-name--hidden", layer.Hidden);
            name.EnableInClassList("layer-name--focused", layers.Focus == layer);
            name.RegisterCallback<ClickEvent>(_ => { layers.Toggle(layer); Render(); });
            row.Add(name);
            if (layer.Custom) row.Add(RowIcon(Glyphs.Cross(14, Plain), true, "删除这一层", () => modal.Ask("删除层", "删除自定义层「" + layer.Name + "」？棋子和关卡都不会变。", null, ("删除", () => settings.RemoveLayer(layer)))));
            row.Add(RowIcon(Glyphs.Eye(16, Plain), !layer.Hidden, layer.Hidden ? "藏着，点一下显示" : "显示着，点一下藏起来", () => { layer.Hidden = !layer.Hidden; Render(); }));
            row.Add(RowIcon(Glyphs.Lock(16, Plain), layer.Locked, layer.Locked ? "锁着，点一下解开" : "锁住就不能画、擦、销毁", () => { layer.Locked = !layer.Locked; Render(); }));
            return row;
        }

        static VisualElement RowIcon(VisualElement icon, bool on, string tooltip, Action click)
        {
            var button = new VisualElement { tooltip = tooltip };
            button.AddToClassList("row-icon");
            button.EnableInClassList("row-icon--off", !on);
            button.Add(icon);
            button.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); click(); });
            return button;
        }

        // ---- 检查 ----

        void RenderIssues()
        {
            int stops = issues.Count(issue => issue.Stops), warnings = issues.Count - stops;
            issueSummary.text = (stops == 0 ? "可以玩" : stops + " 个错误") + (warnings > 0 ? "，" + warnings + " 个提醒" : "");
            issueSummary.EnableInClassList("validation-summary--bad", stops > 0);
            issueList.Clear();
            foreach (var issue in issues)
            {
                var line = new Button(() => frame.Mark("issue", issue.Cells.Where(Draft.Inside).Select(at => new RectInt(at, Vector2Int.one)), Orange, 0.45f)) { text = (issue.Stops ? "错误　" : "提醒　") + issue.Text, tooltip = issue.Cells.Count > 0 ? "点一下，在棋盘上标出来" : "" };
                line.AddToClassList("diag-button");
                line.AddToClassList(issue.Stops ? "diag-button--error" : "diag-button--warning");
                issueList.Add(line);
            }
        }

        // ---- 全局配置 ----

        void RenderDrawer()
        {
            idField.SetValueWithoutNotify(session.Id);
            nameField.SetValueWithoutNotify(Draft.Name);
            widthField.SetValueWithoutNotify(Draft.Width);
            heightField.SetValueWithoutNotify(Draft.Height);

            colorRow.Clear();
            foreach (var (name, value) in LevelDraft.AllColors)
            {
                bool on = (Draft.Colors & (Colors)value) != 0;
                var button = Choice(name, on, () =>
                {
                    if (on && Draft.Colors == (Colors)value) Say("至少要有一种颜色");
                    else Edit("颜色", draft => draft.Colors ^= (Colors)value);
                });
                colorRow.Add(button);
            }

            spawnRows.Clear();
            int total = Draft.Spawns.Sum(spawn => spawn.Weight);
            foreach (var spawn in Draft.Spawns) spawnRows.Add(SpawnLine(spawn, total));
            addSpawn.choices = brushes.Where(item => item.Piece != null && TableTools.CanRefill(item.Piece) && Draft.Spawns.All(spawn => spawn.Piece != item.Piece)).Select(item => item.Name).ToList();
            addSpawn.SetValueWithoutNotify("");
            RenderRefill();
            RenderCollects();
            if (nextField == null) return;
            string wanted = nextField;
            root.schedule.Execute(() => root.Q("drawer").Q(wanted)?.Focus());
        }

        /// <summary>填完一个框直接点了下一个：改动这时才生效，几个列表重画，点的那个框已经换成新的了。记下名字，画完再放进去，不然每个框都要点两次。</summary>
        void Leave(VisualElement to)
        {
            while (to != null && !(to is TextField) && !(to is IntegerField)) to = to.parent;
            nextField = string.IsNullOrEmpty(to?.name) ? null : to.name;
            root.schedule.Execute(() => nextField = null);   // 没有改什么，就不会重画
        }

        VisualElement SpawnLine(Spawn spawn, int total)
        {
            void Change(int weight) => Edit("补充", draft =>
            {
                int at = draft.Spawns.FindIndex(one => one.Piece == spawn.Piece);
                if (weight > 0) draft.Spawns[at] = new Spawn { Piece = spawn.Piece, Weight = weight };
                else draft.Spawns.RemoveAt(at);
            });

            var row = new VisualElement();
            row.AddToClassList("spawn-row");
            row.Add(icons.Of(spawn.Piece, Array.Empty<Opening>(), 20));
            row.Add(Small(spawn.Piece.Name, "spawn-name"));
            var weight = new IntegerField { name = "spawn-" + spawn.Piece.Id, value = spawn.Weight, isDelayed = true, tooltip = "份数" };
            weight.AddToClassList("spawn-weight");
            weight.RegisterValueChangedCallback(e => Change(Mathf.Max(1, e.newValue)));
            row.Add(weight);
            row.Add(Small(Mathf.RoundToInt(100f * spawn.Weight / total) + "%", "spawn-share"));
            row.Add(RowIcon(Glyphs.Cross(14, Plain), true, "不再补充这种", () => Change(0)));
            return row;
        }
    }
}
