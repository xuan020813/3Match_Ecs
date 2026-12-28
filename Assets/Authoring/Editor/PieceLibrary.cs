using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Match3.Content;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>固定文件夹里的全部棋子资产：列出、新建、删除、分目录、存盘。目录就是子文件夹，写相对路径，最外层是空字符串。</summary>
    public static class PieceLibrary
    {
        static List<PieceAsset> all;   // 找一遍要一两毫秒，画一次窗口要问很多次，所以记着

        /// <summary>按编号排。</summary>
        public static List<PieceAsset> All()
        {
            if (all == null || all.Exists(piece => piece == null))
                all = AssetDatabase.FindAssets("t:" + nameof(PieceAsset), new[] { PieceAsset.Folder })
                    .Select(guid => AssetDatabase.LoadAssetAtPath<PieceAsset>(AssetDatabase.GUIDToAssetPath(guid)))
                    .Where(piece => piece != null).OrderBy(piece => piece.name, StringComparer.Ordinal).ToList();
            return all.ToList();
        }

        /// <summary>工程里的文件动过，记着的不算数了。</summary>
        internal static void Forget() => all = null;

        /// <summary>这个编号为什么不能用；能用就是 null。</summary>
        public static string ProblemWithId(string id)
        {
            if (!Regex.IsMatch(id, "^[A-Za-z][A-Za-z0-9_-]*$")) return "编号用英文字母开头，后面可以有字母、数字、下划线和减号";
            string used = PieceAsset.PathOf(id);
            if (used != null) return "已经有编号是 " + id + " 的棋子，在" + NameOf(FolderOf(used));
            return null;
        }

        /// <summary>新建一个空的棋子，预制体一起建好。还没有配图，游戏里只有边框和名字。</summary>
        public static PieceAsset Create(string id, string displayName, string folder = "")
        {
            string problem = ProblemWithId(id);
            if (problem != null) throw new ArgumentException(problem);
            var piece = ScriptableObject.CreateInstance<PieceAsset>();
            var data = new SerializedObject(piece);
            data.FindProperty("displayName").stringValue = displayName;
            data.FindProperty("prefab").objectReferenceValue = PiecePrefab.Create(id, piece);
            data.ApplyModifiedPropertiesWithoutUndo();
            Directory.CreateDirectory(PathOfFolder(folder));
            AssetDatabase.CreateAsset(piece, PathOfFolder(folder) + "/" + id + ".asset");
            return piece;
        }

        // ---- 目录 ----

        /// <summary>全部目录，上级在前，同级的按名字排。</summary>
        public static List<string> Folders()
        {
            var found = new List<string>();
            Add(PieceAsset.Folder);
            return found;

            void Add(string path)
            {
                foreach (var one in AssetDatabase.GetSubFolders(path).OrderBy(Path.GetFileName, Comparer<string>.Create(EditorUtility.NaturalCompare)))
                {
                    found.Add(one.Substring(PieceAsset.Folder.Length + 1));
                    Add(one);
                }
            }
        }

        public static string FolderOf(PieceAsset piece) => FolderOf(AssetDatabase.GetAssetPath(piece));

        static string FolderOf(string assetPath) => ParentOf(assetPath.Substring(PieceAsset.Folder.Length + 1));

        /// <summary>上一级目录。</summary>
        public static string ParentOf(string folder) => folder.Contains("/") ? folder.Substring(0, folder.LastIndexOf('/')) : "";

        /// <summary>给人看的名字，一级一级写全。</summary>
        public static string NameOf(string folder) => folder.Length == 0 ? "最外层" : folder.Replace("/", " › ");

        static string PathOfFolder(string folder) => folder.Length == 0 ? PieceAsset.Folder : PieceAsset.Folder + "/" + folder;

        /// <summary>在 <paramref name="parent"/> 里为什么不能有叫这个名字的目录；能有就是 null。</summary>
        public static string ProblemWithFolder(string parent, string name)
        {
            if (name.Length == 0) return "目录要有名字";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "名字里不能有 \\ / : * ? \" < > |";
            if (name.StartsWith(".") || name.EndsWith(".") || name.EndsWith("~")) return "名字不能用点开头，也不能用点或 ~ 结尾";
            if (Directory.Exists(PathOfFolder(parent) + "/" + name)) return NameOf(parent) + "里已经有「" + name + "」";
            return null;
        }

        /// <summary>返回新目录。</summary>
        public static string CreateFolder(string parent, string name)
        {
            string problem = ProblemWithFolder(parent, name);
            if (problem != null) throw new ArgumentException(problem);
            AssetDatabase.CreateFolder(PathOfFolder(parent), name);
            return parent.Length == 0 ? name : parent + "/" + name;
        }

        /// <summary>里面的棋子和子目录跟着走，返回改名以后的目录。</summary>
        public static string RenameFolder(string folder, string name)
        {
            string parent = ParentOf(folder), problem = ProblemWithFolder(parent, name);
            if (problem != null) throw new ArgumentException(problem);
            foreach (var piece in All().Where(piece => (FolderOf(piece) + "/").StartsWith(folder + "/", StringComparison.Ordinal))) AssetDatabase.SaveAssetIfDirty(piece);
            Check(AssetDatabase.RenameAsset(PathOfFolder(folder), name));
            return parent.Length == 0 ? name : parent + "/" + name;
        }

        /// <summary>里面没有棋子，也没有子目录。</summary>
        public static bool IsEmpty(string folder) => !Directory.EnumerateFileSystemEntries(PathOfFolder(folder)).Any();

        /// <summary>只删空的。</summary>
        public static void DeleteFolder(string folder)
        {
            if (folder.Length == 0 || !IsEmpty(folder)) throw new ArgumentException(NameOf(folder) + "不是空的");
            AssetDatabase.DeleteAsset(PathOfFolder(folder));
        }

        /// <summary>移到另一个目录。编号和导出的内容都不变，别处对它的引用也不会断。</summary>
        public static void Move(PieceAsset piece, string folder)
        {
            if (FolderOf(piece) == folder) return;
            AssetDatabase.SaveAssetIfDirty(piece);   // 移动的是硬盘上的文件，先把没存的改动存下来
            Check(AssetDatabase.MoveAsset(AssetDatabase.GetAssetPath(piece), PathOfFolder(folder) + "/" + piece.name + ".asset"));
        }

        static void Check(string error)
        {
            if (!string.IsNullOrEmpty(error)) throw new IOException(error);
        }

        // ---- 存盘 ----

        /// <summary>棋子、它的预制体或外观改过，还没有存盘。</summary>
        public static bool IsUnsaved(PieceAsset piece) => EditsOf(piece).Unsaved;

        static readonly List<Component> parts = new List<Component>();   // 反复用同一个，免得每次都留下一堆垃圾

        /// <summary>数据、预制体和外观一共改过几次，有没有还没存盘的。要翻遍里面的全部组件，画窗口时用 <see cref="PieceEdits"/>。</summary>
        internal static (int Version, bool Unsaved) EditsOf(PieceAsset piece)
        {
            int version = 0;
            bool unsaved = false;
            Add(piece);
            foreach (var file in PiecePrefab.FilesOf(piece.Prefab))
            {
                Add(file);
                file.GetComponentsInChildren(true, parts);
                foreach (var part in parts) if (part != null) Add(part);
            }
            parts.Clear();
            return (version, unsaved);

            void Add(UnityEngine.Object one)
            {
                version += EditorUtility.GetDirtyCount(one);
                unsaved = unsaved || EditorUtility.IsDirty(one);
            }
        }

        /// <summary>全部棋子、它们的预制体和外观，还有棋盘规则和道具。存盘就会导出。</summary>
        public static void Save()
        {
            foreach (var piece in All())
            {
                foreach (var file in PiecePrefab.FilesOf(piece.Prefab)) AssetDatabase.SaveAssetIfDirty(file);
                AssetDatabase.SaveAssetIfDirty(piece);
            }
            if (RulesExport.Asset != null) AssetDatabase.SaveAssetIfDirty(RulesExport.Asset);
            foreach (var booster in BoosterExport.All()) AssetDatabase.SaveAssetIfDirty(booster);
        }

        // ---- 删除 ----

        /// <summary>移到系统回收站，导出的内容文件跟着删掉。预制体还没配过的一起移过去，配过的不动。</summary>
        public static bool Delete(PieceAsset piece)
        {
            string art = TakesPrefab(piece) ? ParentOf(AssetDatabase.GetAssetPath(piece.Prefab)) : null;
            if (!AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(piece))) return false;
            return art == null || AssetDatabase.MoveAssetToTrash(art);
        }

        /// <summary>删这个棋子时，预制体要不要一起删：是给它自动建的，还没有配过，同一个文件夹里没有别的东西，也没有别人在用。</summary>
        public static bool TakesPrefab(PieceAsset piece)
        {
            var prefab = piece.Prefab;
            if (prefab == null || AssetDatabase.GetAssetPath(prefab) != PiecePrefab.PathOf(piece.name)) return false;
            return Directory.GetFileSystemEntries(ParentOf(PiecePrefab.PathOf(piece.name))).All(path => Path.GetFileName(path).StartsWith(piece.name + ".prefab", StringComparison.Ordinal))
                   && PiecePrefab.IsBlank(prefab) && All().All(other => other == piece || !PiecePrefab.Follows(other.Prefab, prefab));
        }

        /// <summary>删掉这个棋子以后，哪些关卡会出什么问题。</summary>
        public static IReadOnlyList<string> BrokenWithout(string id)
        {
            var files = ContentFiles.FromDirectory(PieceExport.ContentRoot);
            if (!files.Remove("pieces/" + id)) return Array.Empty<string>();
            try { _ = new ContentPack(files); }
            catch (ContentException e) { return e.Errors; }
            return Array.Empty<string>();
        }
    }
}
