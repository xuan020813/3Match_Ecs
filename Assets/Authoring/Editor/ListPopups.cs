using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>棋子列表里几个填名字的小窗共用的部分：几行输入，一行说明哪里不对，一个按钮。</summary>
    abstract class ListPopup : PopupWindowContent
    {
        const float Line = 20f;
        readonly int lines;
        readonly string button;

        protected ListPopup(int lines, string button) { this.lines = lines; this.button = button; }

        public override Vector2 GetWindowSize() => new Vector2(300f, 78f + lines * Line);

        public override void OnGUI(Rect rect)
        {
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 40f;
            bool enter = Event.current.type == EventType.KeyDown && Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
            EditorGUILayout.Space(4f);
            DrawFields();
            EditorGUIUtility.labelWidth = labelWidth;

            string problem = Untouched ? null : Problem();
            GUILayout.Label(problem ?? "", EditorStyles.wordWrappedMiniLabel, GUILayout.Height(28f));
            using (new EditorGUI.DisabledScope(Untouched || problem != null))
                if (!GUILayout.Button(button) && !(enter && GUI.enabled)) return;
            editorWindow.Close();
            Do();
            GUIUtility.ExitGUI();
        }

        protected abstract void DrawFields();
        /// <summary>还没有填，不用提醒哪里不对。</summary>
        protected abstract bool Untouched { get; }
        protected abstract string Problem();
        protected abstract void Do();

        /// <summary>选一个目录，最前面是最外层。</summary>
        protected static string ChooseFolder(IReadOnlyList<string> folders, string now)
        {
            var all = folders.Prepend("").ToList();
            int chosen = EditorGUILayout.Popup("目录", Mathf.Max(0, all.IndexOf(now)), all.Select(PieceLibrary.NameOf).ToArray());
            return all[chosen];
        }
    }

    sealed class NewPiecePopup : ListPopup
    {
        readonly IReadOnlyList<string> folders;
        readonly Action<PieceAsset> created;
        string id = "", displayName = "", folder;

        public NewPiecePopup(IReadOnlyList<string> folders, string folder, Action<PieceAsset> created) : base(3, "创建")
        {
            this.folders = folders;
            this.folder = folder;
            this.created = created;
        }

        protected override void DrawFields()
        {
            id = EditorGUILayout.TextField(new GUIContent("编号", "也是文件名，关卡里用它指这个棋子。不同目录里也不能重复"), id).Trim();
            displayName = EditorGUILayout.TextField("名字", displayName);
            folder = ChooseFolder(folders, folder);
        }

        protected override bool Untouched => id.Length == 0;
        protected override string Problem() => PieceLibrary.ProblemWithId(id);
        protected override void Do() => created(PieceLibrary.Create(id, displayName.Trim(), folder));
    }

    /// <summary>新建目录，填名字，选放在哪个目录里。</summary>
    sealed class NewFolderPopup : ListPopup
    {
        readonly IReadOnlyList<string> folders;
        readonly Action<string> created;
        string name = "", parent;

        public NewFolderPopup(IReadOnlyList<string> folders, string parent, Action<string> created) : base(2, "创建")
        {
            this.folders = folders;
            this.parent = parent;
            this.created = created;
        }

        protected override void DrawFields()
        {
            name = EditorGUILayout.TextField("名字", name);
            parent = ChooseFolder(folders, parent);
        }

        protected override bool Untouched => name.Trim().Length == 0;
        protected override string Problem() => PieceLibrary.ProblemWithFolder(parent, name.Trim());
        protected override void Do() => created(PieceLibrary.CreateFolder(parent, name.Trim()));
    }

    sealed class RenameFolderPopup : ListPopup
    {
        readonly string folder, old;
        readonly Action<string> renamed;
        string name;

        /// <param name="renamed">参数是改名以后的目录。</param>
        public RenameFolderPopup(string folder, Action<string> renamed) : base(1, "改名")
        {
            this.folder = folder;
            this.renamed = renamed;
            name = old = folder.Substring(folder.LastIndexOf('/') + 1);
        }

        protected override void DrawFields() => name = EditorGUILayout.TextField("名字", name);
        protected override bool Untouched => name.Trim() == old;
        protected override string Problem() => PieceLibrary.ProblemWithFolder(PieceLibrary.ParentOf(folder), name.Trim());
        protected override void Do() => renamed(PieceLibrary.RenameFolder(folder, name.Trim()));
    }
}
