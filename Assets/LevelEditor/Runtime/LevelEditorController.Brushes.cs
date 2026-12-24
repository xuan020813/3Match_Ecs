using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Authoring;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>左下角：笔刷分组、棋子面板、当前笔刷配置卡、吸管。</summary>
    public sealed partial class LevelEditorController
    {
        /// <summary>血量不超过这么多，就一个数一个按钮。</summary>
        const int MostButtons = 10;

        List<PaletteItem> brushes;
        PaletteItem held;                                            // 拿着的笔刷
        readonly List<Opening> heldSettings = new List<Opening>();   // 摆的时候一起设上
        string openGroup;
        TextField search;
        VisualElement catBar, catPanel, tiles, card;
        Button eraserButton, destroyButton, eyeButton;

        void BindBrushes()
        {
            var found = new Dictionary<string, (PieceAsset, string)>();
            foreach (var path in AssetDatabase.FindAssets("t:" + nameof(PieceAsset), new[] { PieceAsset.Folder }).Select(AssetDatabase.GUIDToAssetPath))
                found[Path.GetFileNameWithoutExtension(path)] = (AssetDatabase.LoadAssetAtPath<PieceAsset>(path), Path.GetDirectoryName(path).Replace('\\', '/').Substring(PieceAsset.Folder.Length).TrimStart('/'));
            brushes = Palette.Items(files.Pieces, found);

            catBar = root.Q("cat-bar");
            catPanel = root.Q("cat-panel");
            tiles = root.Q("tiles");
            card = root.Q("brush-box");
            search = root.Q<TextField>("search-field");
            search.RegisterValueChangedCallback(_ => RenderBrushes());
            eyeButton = root.Q<Button>("eye-button");
            eyeButton.clicked += TakePicked;
            eraserButton = root.Q<Button>("eraser-button");
            eraserButton.clicked += () => Toggle(Tool.Eraser);
            destroyButton = root.Q<Button>("destroy-button");
            destroyButton.clicked += () => Toggle(Tool.Destroy);
        }

        /// <summary>拿的东西、开着的分组、点选变了，重画左下角。</summary>
        void RenderBrushes()
        {
            eraserButton.EnableInClassList("on", tool == Tool.Eraser);
            destroyButton.EnableInClassList("on", tool == Tool.Destroy);

            var groups = Palette.Groups(brushes, memory.Favorites.All);
            var open = groups.Find(group => group.Id == openGroup);
            catBar.Clear();
            foreach (var group in groups)
            {
                var button = Square(catBar, () => OpenGroup(group.Id), group.Name + (group.Key.Length > 0 ? "（" + group.Key + "）" : ""));
                button.EnableInClassList("on", group == open);
                button.Add(Small(group.Key, "corner"));
                var icon = GroupIcon(group, 22);
                icon.AddToClassList("group-icon");
                button.Add(icon);
                button.Add(Small(group.Name, "small-name"));
            }
            var configure = Square(catBar, () => { Selection.activeObject = settings; EditorGUIUtility.PingObject(settings); }, "在检视面板里配置自定义层。分组就是「棋子」窗口里的目录，在那里改");
            configure.Add(Glyphs.Gear(20, Plain));
            configure.Add(Small("配置", "small-name"));

            catPanel.style.display = open != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (open != null) RenderTiles(open);
            RenderCard();
            RenderEye();
        }

        static Button Square(VisualElement parent, Action click, string tooltip)
        {
            var button = new Button(click) { tooltip = tooltip };
            button.AddToClassList("bar-square");
            parent.Add(button);
            return button;
        }

        static Label Small(string text, params string[] looks)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            foreach (var look in looks) label.AddToClassList(look);
            return label;
        }

        VisualElement GroupIcon(PaletteGroup group, float size)
            => group.Glyph != null ? PieceIcons.Glyph(group.Glyph, size) : icons.Of(group.Items[0].Piece, Array.Empty<Opening>(), size);

        // ---- 棋子面板 ----

        void OpenGroup(string id)
        {
            openGroup = openGroup == id ? null : id;
            search.SetValueWithoutNotify("");
            RenderBrushes();
        }

        bool OpenGroupByKey(string key)
        {
            var group = Palette.Groups(brushes, memory.Favorites.All).Find(one => one.Key == key);
            if (group != null) OpenGroup(group.Id);
            return group != null;
        }

        void RenderTiles(PaletteGroup open)
        {
            var icon = root.Q("cat-head-icon");
            icon.Clear();
            icon.Add(GroupIcon(open, 18));
            root.Q<Label>("cat-head-name").text = open.Name;

            string wanted = search.value.Trim();
            var shown = wanted.Length == 0 ? open.Items : brushes.Where(item => item.Matches(wanted)).ToList();
            tiles.Clear();
            foreach (var item in shown) tiles.Add(Tile(item));
            if (shown.Count == 0) tiles.Add(Small(wanted.Length > 0 ? "没有找到" : open.Favorites ? "点棋子右上角的 ★ 置顶到这里" : "这里没有能单独摆的棋子", "tiles-empty"));
        }

        VisualElement Tile(PaletteItem item)
        {
            var tile = new VisualElement { tooltip = item.Piece == null ? "开局时照「全局配置」里「补充」的份数，随机放一个" : item.Id };
            tile.AddToClassList("tile");
            tile.EnableInClassList("tile--on", tool == Tool.Brush && held.Id == item.Id);
            if (item.Piece != null && item.Piece.Width * item.Piece.Height > 1) tile.Add(Small(item.Piece.Width + "×" + item.Piece.Height, "corner"));
            var icon = icons.Of(item.Piece, Array.Empty<Opening>(), 30);
            icon.AddToClassList("tile-icon");
            tile.Add(icon);
            tile.Add(Small(item.Name, "small-name", "tile-name"));

            bool pinned = memory.Favorites.IsPinned(item.Id);
            var star = new Label("★") { tooltip = pinned ? "从常用里拿掉" : "置顶到常用" };
            star.AddToClassList("tile-star");
            star.EnableInClassList("tile-star--pinned", pinned);
            star.RegisterCallback<ClickEvent>(e =>
            {
                e.StopPropagation();
                memory.Favorites.Pin(item.Id, !pinned);
                memory.Save();
                RenderBrushes();
            });
            tile.Add(star);
            tile.RegisterCallback<ClickEvent>(_ => Take(item, Array.Empty<Opening>()));
            return tile;
        }

        void Take(PaletteItem item, IEnumerable<Opening> with)
        {
            held = item;
            var copy = with.ToList();
            heldSettings.Clear();
            heldSettings.AddRange(copy);
            Hold(Tool.Brush);
        }

        // ---- 当前笔刷配置卡 ----

        /// <summary>拿着笔刷时，设的是接下来摆的；空手点选了一颗，设的就是那一颗。</summary>
        void RenderCard()
        {
            card.Clear();
            Placed picked = null;
            bool holding = tool == Tool.Brush, picking = tool == Tool.None && picker.TryGet(Draft, layers, out picked) && picked != null;
            card.parent.style.display = holding || picking ? DisplayStyle.Flex : DisplayStyle.None;
            if (!holding && !picking) return;
            var piece = holding ? held.Piece : picked.Piece;
            var now = holding ? heldSettings : picked.Settings;

            var head = new VisualElement();
            head.AddToClassList("brush-head");
            head.Add(icons.Of(piece, now, 22));
            var text = new VisualElement();
            text.AddToClassList("brush-head-text");
            text.Add(Small(piece == null ? "随机" : piece.Name, "brush-title"));
            text.Add(Small(piece == null ? "开局时照「补充」的份数放一个" : piece.Id + " · " + Labels.Of(typeof(Layer)).Find(layer => layer.Value == (int)piece.Layer).Name + " · 占 " + piece.Width + "×" + piece.Height, "brush-meta"));
            head.Add(text);
            head.Add(Small(holding ? "右键放下" : "只改这一颗", "brush-hint"));
            card.Add(head);

            var fields = piece == null ? new List<(ComponentValue Component, OpeningField Field)>() : piece.Components.Values.SelectMany(component => component.Type.Openings, (component, field) => (component, field)).Where(one => BoardStage.HasChoice(one.component, one.field)).ToList();
            foreach (var (component, field) in fields) card.Add(Choices(component, field, now, value =>
            {
                if (holding)
                {
                    Set(heldSettings, field, value);
                    RenderBrushes();
                }
                else if (layers.WhyNot(piece) is string why) Say(piece.Name + "改不了：" + why);
                else Edit("设" + piece.Name, draft => Set(draft.Pieces.Single(one => one.Piece == piece && one.At == picked.At).Settings, field, value));
            }));
            if (fields.Count == 0) card.Add(Small("没有可以单独设的", "brush-empty"));
            if (piece == null) return;
            var link = new Button(() =>
            {
                var asset = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(piece.Id));
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }) { text = "看棋子资产", tooltip = "棋子本身的组件在那里改，改完要重新打开关卡编辑器" };
            link.AddToClassList("card-link");
            card.Add(link);
        }

        /// <param name="value">null 是不单独设。</param>
        static void Set(List<Opening> settings, OpeningField field, int? value)
        {
            settings.RemoveAll(one => one.Field == field);
            if (value != null) settings.Add(new Opening(field, value.Value));
        }

        /// <summary>一项一行：先是「不单独设」，后面是能选的。</summary>
        static VisualElement Choices(ComponentValue component, OpeningField field, List<Opening> settings, Action<int?> choose)
        {
            int at = settings.FindIndex(one => one.Field == field);
            int? now = at < 0 ? (int?)null : (int)settings[at].Value;
            var line = new VisualElement();
            line.Add(Small(field.Name, "choice-label"));
            var row = new VisualElement();
            row.AddToClassList("choices");
            line.Add(row);
            row.Add(Choice(field.Otherwise, now == null, () => choose(null)));
            object limit = field.LimitOf(component.Boxed);
            int most = field.Type == typeof(int) && limit != null ? (int)limit : int.MaxValue;
            if (field.Type == typeof(int) && most > MostButtons)
            {
                var number = new IntegerField { value = now ?? (limit == null ? 0 : most), isDelayed = true, tooltip = limit == null ? "不小于 1" : "1 到 " + most };
                number.RegisterValueChangedCallback(e => choose(Mathf.Clamp(e.newValue, 1, most)));
                row.Add(number);
            }
            else if (field.Type == typeof(int))
                for (int i = 1; i <= most; i++) { int value = i; row.Add(Choice(i.ToString(), now == i, () => choose(value))); }
            else
                foreach (var (name, value) in Labels.Of(field.Type))
                    if (field.Allows(component.Boxed, value)) row.Add(Choice(name, now == value, () => choose(value)));
            return line;
        }

        static Button Choice(string text, bool on, Action click)
        {
            var button = new Button(click) { text = text };
            button.AddToClassList("choice");
            button.EnableInClassList("on", on);
            return button;
        }

        // ---- 吸管 ----

        /// <summary>按 B：把点选的那一颗连同单独设的一起拿到手上。</summary>
        void TakePicked()
        {
            if (!picker.TryGet(Draft, layers, out var one)) { Say("先空手点一个棋子，再按 B"); return; }
            var item = one == null ? brushes.Find(brush => brush.Piece == null) : brushes.Find(brush => brush.Piece == one.Piece);
            if (item == null) Say(one.Piece.Name + "不是独立笔刷，不能单独摆");
            else Take(item, one == null ? Enumerable.Empty<Opening>() : one.Settings);
        }

        void RenderEye()
        {
            bool any = picker.TryGet(Draft, layers, out var one);
            if (picker.Cell is Vector2Int at) frame.Mark("pick", new[] { one?.Area ?? new RectInt(at, Vector2Int.one) }, PickBlue, 0.22f);
            else frame.Unmark("pick");

            eyeButton.Clear();
            eyeButton.Add(Small("B", "corner"));
            eyeButton.tooltip = "吸管（B）：空手点一格就点选，再点同一格往下一层；按这里或 B，把它连同单独设的一起拿到手上";
            if (!any)
            {
                eyeButton.Add(Glyphs.Dropper(20, Plain));
                eyeButton.Add(Small("吸管", "small-name"));
                return;
            }
            var icon = icons.Of(one?.Piece, one?.Settings, 26);
            icon.AddToClassList("eye-icon");
            eyeButton.Add(icon);
            var badge = new VisualElement { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("eye-badge");
            badge.Add(Glyphs.Dropper(10, Color.white, 2f));
            eyeButton.Add(badge);
            string name = one == null ? "随机" : one.Piece.Name;
            eyeButton.Add(Small(name.Length > 4 ? name.Substring(0, 4) : name, "small-name"));
        }
    }
}
