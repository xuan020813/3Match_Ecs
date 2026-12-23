using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Match3.Client;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>固定文件夹里的全部棋子资产：列出、新建、删除，还有给它们配预制体。</summary>
    public static class PieceLibrary
    {
        /// <summary>能移动的棋子共用的底板：主图、描边、交换和下落的动画。各棋子的预制体是它的变体，改它就一起改到。</summary>
        public const string BasePrefab = ArtFolder + "/Common/MovablePiece.prefab";
        const string ArtFolder = "Assets/HotUpdate/Art/Pieces";

        public static string PrefabPathOf(string id) => ArtFolder + "/" + id + "/" + id + ".prefab";

        public static List<PieceAsset> All()
            => AssetDatabase.FindAssets("t:" + nameof(PieceAsset), new[] { PieceAsset.Folder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<PieceAsset>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(piece => piece != null).OrderBy(piece => piece.name, StringComparer.Ordinal).ToList();

        /// <summary>这个编号为什么不能用；能用就是 null。</summary>
        public static string ProblemWithId(string id)
        {
            if (!Regex.IsMatch(id, "^[A-Za-z][A-Za-z0-9_-]*$")) return "编号用英文字母开头，后面可以有字母、数字、下划线和减号";
            if (File.Exists(PieceAsset.PathOf(id))) return "已经有编号是 " + id + " 的棋子";
            return null;
        }

        /// <summary>新建一个空的棋子，还没有预制体，游戏里用 Fallback 显示。</summary>
        public static PieceAsset Create(string id, string displayName)
        {
            string problem = ProblemWithId(id);
            if (problem != null) throw new ArgumentException(problem);
            var piece = ScriptableObject.CreateInstance<PieceAsset>();
            var data = new SerializedObject(piece);
            data.FindProperty("displayName").stringValue = displayName;
            data.ApplyModifiedPropertiesWithoutUndo();
            Directory.CreateDirectory(PieceAsset.Folder);
            AssetDatabase.CreateAsset(piece, PieceAsset.PathOf(id));
            return piece;
        }

        /// <summary>从底板做一个变体，带上这个棋子需要的画面组件。已经有同名的预制体就直接用它。</summary>
        public static GameObject CreatePrefab(PieceAsset piece)
        {
            string path = PrefabPathOf(piece.name);
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            if (!AssetDatabase.IsValidFolder(ArtFolder + "/" + piece.name)) AssetDatabase.CreateFolder(ArtFolder, piece.name);
            var scene = EditorSceneManager.NewPreviewScene();   // 不碰正打开的场景
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefab), scene);
                foreach (var part in MissingParts(piece, instance)) instance.AddComponent(part);
                return PrefabUtility.SaveAsPrefabAsset(instance, path);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        /// <summary>棋子有这个数据组件，预制体上却没有对应的画面组件。</summary>
        public static List<Type> MissingParts(PieceAsset piece, GameObject prefab)
            => TypeCache.GetTypesWithAttribute<ViewOfAttribute>()
                .Where(part => piece.Has(ComponentOf(part)) && prefab.GetComponent(part) == null)
                .OrderBy(part => ComponentOf(part).Index).ToList();

        /// <summary>这个画面组件表现的是哪个数据组件；没有对应的就是 null。</summary>
        public static ComponentType ComponentOf(Type part)
        {
            var viewOf = part.GetCustomAttribute<ViewOfAttribute>();
            return viewOf == null ? null : GameComponents.All.Types.First(component => component.Type == viewOf.Component);
        }

        public static void AddPart(GameObject prefab, Type part)
        {
            AssetDatabase.SaveAssetIfDirty(prefab);   // 下面从硬盘上读，先把没存的改动存下来
            using (var edit = new PrefabUtility.EditPrefabContentsScope(AssetDatabase.GetAssetPath(prefab)))
                edit.prefabContentsRoot.AddComponent(part);
        }

        /// <summary>移到系统回收站，导出的内容文件跟着删掉。预制体和图不动。</summary>
        public static bool Delete(PieceAsset piece) => AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(piece));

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
