using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 棋子窗口最左边的列表：按目录分级，能折叠，能搜。棋子拖到目录上是移过去，拖到预览的棋盘上是放下。
    /// 搜索时不分级，每条注明在哪个目录。最上面的「道具」不是真的目录，里面是全部道具，照道具栏里的先后，不能拖。
    /// </summary>
    [Serializable]
    sealed class PieceList
    {
        const string Command = "PieceListNext";
        const string BoosterFolder = "/道具";   // 真的目录前面都没有斜杠
        const float RowHeight = 44f, FolderHeight = 24f, PictureSize = 36f, Indent = 14f, LeastBlank = 40f, BoosterHeight = 26f, IconSize = 18f;

        [SerializeField] string search = "";
        [SerializeField] Vector2 scroll;
        [SerializeField] List<string> closed = new List<string>();   // 折起来的目录

        [NonSerialized] List<PieceAsset> pieces = new List<PieceAsset>();
        [NonSerialized] List<string> folders = new List<string>();
        [NonSerialized] readonly Dictionary<PieceAsset, string> homes = new Dictionary<PieceAsset, string>();   // 在哪个目录
        [NonSerialized] EditorWindow window;
        [NonSerialized] List<BoosterAsset> boosters = new List<BoosterAsset>();
        [NonSerialized] PieceAsset selected;
        [NonSerialized] BoosterAsset selectedBooster;
        [NonSerialized] PiecePictures pictures;
        [NonSerialized] PieceEdits edits;
        [NonSerialized] Action next;       // 菜单里选了什么，等窗口收到 Command 再做
        [NonSerialized] string dropOn;     // 正拖到哪个目录上
        [NonSerialized] Rect viewport;
        [NonSerialized] Vector2 pressedAt;
        [NonSerialized] bool inside;       // 鼠标在列表看得见的范围里，不在滚出去的部分

        /// <summary>点了哪个棋子，或者刚新建了哪个。</summary>
        [field: NonSerialized] public event Action<PieceAsset> Selected;
        /// <summary>点了哪个道具。</summary>
        [field: NonSerialized] public event Action<BoosterAsset> BoosterSelected;
        /// <summary>动过文件，要重新读一遍。</summary>
        [field: NonSerialized] public event Action Changed;

        public IReadOnlyList<PieceAsset> Pieces => pieces;
        public IReadOnlyList<BoosterAsset> Boosters => boosters;

        public void Reload()
        {
            pieces = PieceLibrary.All();
            folders = PieceLibrary.Folders();
            boosters = BoosterExport.All();
            homes.Clear();
            foreach (var piece in pieces) homes[piece] = PieceLibrary.FolderOf(piece);
        }

        /// <summary>把它所在的目录都打开。</summary>
        public void Reveal(PieceAsset piece)
        {
            if (homes.TryGetValue(piece, out string home)) closed.RemoveAll(folder => Within(home, folder));
        }

        /// <summary>道具都收在一起，打开就看得见。</summary>
        public void Reveal(BoosterAsset booster) => closed.Remove(BoosterFolder);

        /// <param name="chosen">右边正在编辑的棋子，没有就是 null。</param>
        /// <param name="chosenBooster">右边正在编辑的道具，没有就是 null。</param>
        public void Draw(EditorWindow owner, PieceAsset chosen, BoosterAsset chosenBooster, PiecePictures shared, PieceEdits seen)
        {
            window = owner;
            selected = chosen;
            selectedBooster = chosenBooster;
            pictures = shared;
            edits = seen;
            RunNext();
            DrawSearch();
            var now = Event.current;
            if (now.type == EventType.Layout) boosters = BoosterExport.All();   // 「排第几」随时能改
            inside = viewport.Contains(now.mousePosition);
            string wasOn = dropOn;
            if (now.type is EventType.DragUpdated or EventType.DragPerform or EventType.DragExited) dropOn = null;
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                if (search.Trim().Length > 0) DrawFound();
                else
                {
                    DrawBoosters();
                    DrawInside("", 0);
                    DrawBlank();
                }
            }
            var wasSeen = viewport.size;
            if (now.type == EventType.Repaint) viewport = GUILayoutUtility.GetLastRect();
            if (dropOn != wasOn || viewport.size != wasSeen) window.Repaint();   // 变大了，刚露出来的那几行还没有画
        }

        // ---- 画 ----

        void DrawSearch()
        {
            search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            if (search.Length > 0 || Event.current.type != EventType.Repaint) return;
            var hint = GUILayoutUtility.GetLastRect();
            hint.xMin += 16f;
            GUI.Label(hint, "搜名字、编号或组件", EditorStyles.centeredGreyMiniLabel);
        }

        void DrawFound()
        {
            var found = pieces.Where(Matches).ToList();
            var foundBoosters = boosters.Where(booster => Matches(booster.name) || Matches(booster.DisplayName)).ToList();
            foreach (var booster in foundBoosters) DrawBooster(booster, 0f, " · 道具");
            foreach (var piece in found) DrawPiece(piece, 0f, homes[piece].Length == 0 ? "" : " · " + PieceLibrary.NameOf(homes[piece]));
            if (found.Count + foundBoosters.Count == 0) EditorGUILayout.LabelField("没有找到", EditorStyles.centeredGreyMiniLabel);
        }

        bool Matches(PieceAsset piece) => Matches(piece.name) || Matches(piece.DisplayName) || piece.Cards.Any(card => card != null && Matches(card.Component.Name));

        bool Matches(string value) => value.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>一个目录里的东西：子目录在上，棋子在下。</summary>
        void DrawInside(string folder, int depth)
        {
            foreach (var child in folders.Where(one => PieceLibrary.ParentOf(one) == folder))
            {
                DrawFolder(child, depth);
                if (!closed.Contains(child)) DrawInside(child, depth + 1);
            }
            foreach (var piece in pieces.Where(piece => homes[piece] == folder))
                HandleDrop(DrawPiece(piece, depth * Indent, ""), folder);
        }

        void DrawFolder(string folder, int depth)
        {
            bool painting = Event.current.type == EventType.Repaint;
            var rect = DrawFolderRow(folder, depth, painting ? homes.Values.Count(home => Within(home, folder)) : 0);
            if (painting && dropOn == folder) DrawDrop(rect);
            HandleDrop(rect, folder);
            Fold(rect, folder);
            if (Asked(rect)) MenuOf(folder, rect).ShowAsContext();
        }

        /// <param name="count">里面一共几个，写在右边。</param>
        Rect DrawFolderRow(string folder, int depth, int count)
        {
            var rect = GUILayoutUtility.GetRect(0f, FolderHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return rect;
            EditorGUI.DrawRect(rect, CardStyles.Bar);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), CardStyles.Divider);
            float x = rect.x + 4f + depth * Indent;
            bool open = !closed.Contains(folder);
            EditorStyles.foldout.Draw(new Rect(x, rect.y + 3f, 14f, 18f), false, false, open, false);
            GUI.DrawTexture(new Rect(x + 15f, rect.y + 4f, 16f, 16f), EditorGUIUtility.IconContent(open ? "FolderOpened Icon" : "Folder Icon").image, ScaleMode.ScaleToFit);
            GUI.Label(new Rect(x + 35f, rect.y + 3f, rect.xMax - x - 65f, 18f), folder.Substring(folder.LastIndexOf('/') + 1), EditorStyles.label);
            GUI.Label(new Rect(rect.xMax - 34f, rect.y + 3f, 28f, 18f), count.ToString(), CardStyles.Note);
            return rect;
        }

        void DrawBoosters()
        {
            Fold(DrawFolderRow(BoosterFolder, 0, boosters.Count), BoosterFolder);
            if (closed.Contains(BoosterFolder)) return;
            foreach (var booster in boosters) DrawBooster(booster, Indent, "");
        }

        /// <summary>一行一个：图标和名字。点一下选中，不能拖。</summary>
        void DrawBooster(BoosterAsset booster, float indent, string where)
        {
            var rect = GUILayoutUtility.GetRect(0f, BoosterHeight, GUILayout.ExpandWidth(true));
            var now = Event.current;
            if (now.type == EventType.MouseDown && now.button == 0 && inside && rect.Contains(now.mousePosition))
            {
                now.Use();
                BoosterSelected?.Invoke(booster);
            }
            if (now.type != EventType.Repaint) return;

            if (booster == selectedBooster) EditorGUI.DrawRect(rect, CardStyles.Selected);
            float x = rect.x + 6f + indent;
            DrawIcon(new Rect(x, rect.y + (BoosterHeight - IconSize) / 2f, IconSize, IconSize), booster);
            x += IconSize + 6f;
            GUI.Label(new Rect(x, rect.y + 4f, rect.xMax - x - 26f, 18f), new GUIContent(TitleOf(booster) + (BoosterEdits.IsUnsaved(booster) ? " *" : "") + where, booster.name), EditorStyles.label);
            if (BoosterEdits.ProblemsOf(booster).Count > 0) GUI.Label(new Rect(rect.xMax - 24f, rect.y + 4f, 18f, 18f), NotReady);
        }

        static GUIContent NotReady => new GUIContent(EditorGUIUtility.IconContent("console.warnicon.sml").image, "还没配好，没有导出");

        /// <summary>道具的图标，按原来的长宽放在正中。还没有配就是一块灰的。</summary>
        public static void DrawIcon(Rect rect, BoosterAsset booster)
        {
            if (Event.current.type != EventType.Repaint) return;
            var icon = booster.Icon;
            if (icon == null)
            {
                EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.18f));
                return;
            }
            Rect part = icon.textureRect;
            var size = part.size * Mathf.Min(rect.width / part.width, rect.height / part.height);
            var whole = new Vector2(icon.texture.width, icon.texture.height);
            GUI.DrawTextureWithTexCoords(new Rect(rect.center - size / 2f, size), icon.texture, new Rect(part.position / whole, part.size / whole));
        }

        Rect DrawPiece(PieceAsset piece, float indent, string where)
        {
            var rect = GUILayoutUtility.GetRect(0f, RowHeight, GUILayout.ExpandWidth(true));
            HandlePiece(rect, piece);
            if (Event.current.type != EventType.Repaint || rect.yMax < scroll.y || rect.y > scroll.y + viewport.height) return rect;   // 滚出去的不画，也不用给它做缩略图、查有没有配好

            if (piece == selected) EditorGUI.DrawRect(rect, CardStyles.Selected);
            float x = rect.x + 6f + indent, y = rect.y + (RowHeight - PictureSize) / 2f;
            pictures.Draw(new Rect(x, y, PictureSize, PictureSize), piece);
            x += PictureSize + 8f;
            float width = rect.xMax - x - 26f;
            GUI.Label(new Rect(x, y, width, 18f), TitleOf(piece) + (edits.IsUnsaved(piece) ? " *" : ""), EditorStyles.label);
            GUI.Label(new Rect(x, y + 18f, width, 16f), new GUIContent(piece.name + where, where.Length > 0 ? piece.name + where : ""), EditorStyles.miniLabel);
            if (PieceExport.Problems(piece).Count > 0) GUI.Label(new Rect(rect.xMax - 24f, rect.y + 13f, 18f, 18f), NotReady);
            return rect;
        }

        /// <summary>列表下面空着的地方就是最外层。</summary>
        void DrawBlank()
        {
            if (pieces.Count == 0 && folders.Count == 0) EditorGUILayout.LabelField("还没有棋子", EditorStyles.centeredGreyMiniLabel);
            var rect = GUILayoutUtility.GetRect(0f, LeastBlank, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (dropOn == "" && Event.current.type == EventType.Repaint)
            {
                DrawDrop(rect);
                GUI.Label(new Rect(rect.x, rect.y, rect.width, LeastBlank), "移到最外层", EditorStyles.centeredGreyMiniLabel);
            }
            HandleDrop(rect, "");
            if (!Asked(rect)) return;
            var menu = new GenericMenu();
            AddNew(menu, rect, "", "", "");
            menu.ShowAsContext();
        }

        static void DrawDrop(Rect rect)
        {
            var color = new Color(0.35f, 0.58f, 0.88f);
            EditorGUI.DrawRect(rect, new Color(color.r, color.g, color.b, 0.18f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1.5f), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1.5f, rect.width, 1.5f), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1.5f, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - 1.5f, rect.y, 1.5f, rect.height), color);
        }

        public static string TitleOf(PieceAsset piece) => TitleOf(piece.DisplayName);
        public static string TitleOf(BoosterAsset booster) => TitleOf(booster.DisplayName);
        static string TitleOf(string name) => name.Length == 0 ? "（没有名字）" : name;

        // ---- 鼠标 ----

        /// <summary>点一下选中，拖出去可以放到目录上，或者预览的棋盘上。</summary>
        void HandlePiece(Rect rect, PieceAsset piece)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive, rect);
            var now = Event.current;
            switch (now.GetTypeForControl(id))
            {
                case EventType.MouseDown when now.button == 0 && inside && rect.Contains(now.mousePosition):
                    GUIUtility.hotControl = id;
                    pressedAt = now.mousePosition;
                    now.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id && (now.mousePosition - pressedAt).sqrMagnitude > 16f:
                    GUIUtility.hotControl = 0;
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.objectReferences = new UnityEngine.Object[] { piece };
                    DragAndDrop.StartDrag(TitleOf(piece));
                    now.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    now.Use();
                    if (rect.Contains(now.mousePosition)) Selected?.Invoke(piece);
                    break;
            }
            if (Asked(rect)) MenuOf(piece).ShowAsContext();
        }

        /// <summary>点一下折起来，再点一下打开。</summary>
        void Fold(Rect rect, string folder)
        {
            var now = Event.current;
            if (now.type != EventType.MouseDown || now.button != 0 || !inside || !rect.Contains(now.mousePosition)) return;
            if (!closed.Remove(folder)) closed.Add(folder);
            now.Use();
        }

        /// <summary>在这里点了右键。</summary>
        bool Asked(Rect rect)
        {
            if (Event.current.type != EventType.ContextClick || !inside || !rect.Contains(Event.current.mousePosition)) return false;
            Event.current.Use();
            return true;
        }

        void HandleDrop(Rect rect, string folder)
        {
            var now = Event.current;
            if (now.type is not (EventType.DragUpdated or EventType.DragPerform) || !inside || !rect.Contains(now.mousePosition)) return;
            var moving = DragAndDrop.objectReferences.OfType<PieceAsset>().Where(piece => homes.TryGetValue(piece, out string home) && home != folder).ToArray();
            DragAndDrop.visualMode = moving.Length > 0 ? DragAndDropVisualMode.Move : DragAndDropVisualMode.Rejected;
            if (moving.Length > 0 && now.type == EventType.DragUpdated) dropOn = folder;
            if (moving.Length > 0 && now.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                Later(() => Move(moving, folder));
            }
            now.Use();
        }

        // ---- 菜单 ----

        GenericMenu MenuOf(PieceAsset piece)
        {
            var menu = new GenericMenu();
            foreach (var folder in folders.Prepend(""))
                menu.AddItem(new GUIContent("移到目录/" + PieceLibrary.NameOf(folder)), folder == homes[piece], () => Later(() => Move(new[] { piece }, folder)));
            return menu;
        }

        GenericMenu MenuOf(string folder, Rect rect)
        {
            var menu = new GenericMenu();
            AddNew(menu, rect, folder, folder, "在这里");
            menu.AddSeparator("");
            var place = GUIUtility.GUIToScreenRect(rect);
            menu.AddItem(new GUIContent("改名"), false, () => Pop(place, new RenameFolderPopup(folder, Renamed)));
            if (PieceLibrary.IsEmpty(folder)) menu.AddItem(new GUIContent("删除"), false, () => Later(() => { PieceLibrary.DeleteFolder(folder); Changed?.Invoke(); }));
            else menu.AddDisabledItem(new GUIContent("删除（空的才能删）"));
            return menu;

            void Renamed(string renamed)
            {
                for (int i = 0; i < closed.Count; i++)
                    if (Within(closed[i], folder)) closed[i] = renamed + closed[i].Substring(folder.Length);
                Changed?.Invoke();
            }
        }

        /// <summary>工具栏上的「新建」。棋子默认放进正在编辑的那个所在的目录。</summary>
        public void ShowNew(Rect rect, PieceAsset beside)
        {
            var menu = new GenericMenu();
            AddNew(menu, rect, beside != null && homes.TryGetValue(beside, out string home) ? home : "", "", null);
            menu.DropDown(rect);
        }

        /// <param name="forPiece">新棋子先选中哪个目录。</param>
        /// <param name="forFolder">新目录先放在哪个目录里。</param>
        /// <param name="where">写在「新建」前面的，null 就连「新建」也不写。</param>
        void AddNew(GenericMenu menu, Rect rect, string forPiece, string forFolder, string where)
        {
            string verb = where == null ? "" : where + "新建";
            var place = GUIUtility.GUIToScreenRect(rect);   // 菜单选完时，坐标已经不是这里的了
            menu.AddItem(new GUIContent(verb + "棋子"), false, () => Pop(place, new NewPiecePopup(folders, forPiece, MadePiece)));
            menu.AddItem(new GUIContent(verb + "目录"), false, () => Pop(place, new NewFolderPopup(folders, forFolder, MadeFolder)));
        }

        void MadePiece(PieceAsset piece)
        {
            Changed?.Invoke();
            Selected?.Invoke(piece);
        }

        void MadeFolder(string folder)
        {
            closed.Remove(PieceLibrary.ParentOf(folder));
            Changed?.Invoke();
        }

        void Move(IEnumerable<PieceAsset> moving, string folder)
        {
            foreach (var piece in moving) PieceLibrary.Move(piece, folder);
            Changed?.Invoke();
        }

        void Later(Action what)
        {
            next += what;
            EditorApplication.delayCall += () => { if (window != null) window.SendEvent(EditorGUIUtility.CommandEvent(Command)); };
        }

        /// <summary>菜单关掉以后才弹小窗。</summary>
        /// <param name="place">挨着哪里弹，屏幕上的位置。</param>
        void Pop(Rect place, PopupWindowContent content) => Later(() => PopupWindow.Show(GUIUtility.ScreenToGUIRect(place), content));

        /// <summary>
        /// 菜单里选的、拖放的，都等到这里才做。文件一动，列表就变了；弹小窗也会打断这一次的处理。
        /// 所以单独占一个事件，不在布局和绘制的时候做，否则两边的控件数会对不上。
        /// </summary>
        void RunNext()
        {
            var now = Event.current;
            if (now.type != EventType.ExecuteCommand || now.commandName != Command) return;
            now.Use();
            var run = next;
            next = null;
            run?.Invoke();
            window.Repaint();
            GUIUtility.ExitGUI();
        }

        /// <summary>是它，或者在它里面。</summary>
        static bool Within(string folder, string parent) => folder == parent || folder.StartsWith(parent + "/", StringComparison.Ordinal);
    }
}
