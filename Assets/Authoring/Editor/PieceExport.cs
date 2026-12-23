using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Client;
using Match3.Content;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 棋子资产存盘时，导出成内容文件；资产改名、删除时，内容文件跟着走。最后重新导出棋盘规则，因为它用到了棋子。
    /// 有问题的棋子不导出，保留上一份能用的，并在控制台说明。
    /// </summary>
    public sealed class PieceExport : AssetPostprocessor
    {
        public const string ContentRoot = "Assets/HotUpdate/Content";
        public const string Output = ContentRoot + "/pieces";

        public static bool IsPiece(string path) => path == PieceAsset.PathOf(Path.GetFileNameWithoutExtension(path));

        public static string OutputOf(string assetPath) => Output + "/" + Path.GetFileNameWithoutExtension(assetPath) + ".json";

        public static string TextOf(PieceAsset piece) => PieceFile.Write(piece.ToDef());

        /// <summary>没有选预制体不算问题，游戏里用 Fallback；选了一个不能用的才算。</summary>
        public static IReadOnlyList<string> Problems(PieceAsset piece)
        {
            if (piece.HasBrokenCards) return new[] { piece.name + "：有组件读不出来" };
            var problems = PieceFile.Check(TextOf(piece), piece.name).ToList();
            if (piece.Prefab != null && !piece.Prefab.TryGetComponent<PieceView>(out _)) problems.Add(piece.name + "：预制体 " + piece.Prefab.name + " 的根上没有 PieceView");
            return problems;
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var path in imported.Concat(moved).Where(IsPiece)) Export(path);
            foreach (var path in deleted.Concat(movedFrom).Where(IsPiece))
                if (!File.Exists(path) && File.Exists(OutputOf(path))) AssetDatabase.DeleteAsset(OutputOf(path));
            if (imported.Concat(moved).Concat(deleted).Any(path => IsPiece(path) || path == BoardRulesAsset.Path)) RulesExport.Export();
        }

        static void Export(string path)
        {
            var piece = AssetDatabase.LoadAssetAtPath<PieceAsset>(path);
            if (piece == null) return;
            var problems = Problems(piece);
            string output = OutputOf(path);
            if (problems.Count > 0)
            {
                string list = "\n" + string.Join("\n", problems);
                if (File.Exists(output)) Debug.LogError("棋子没有导出，游戏里还是上一份：" + list, piece);
                else Debug.LogWarning("棋子还没配好，先不导出：" + list, piece);
                return;
            }
            string text = TextOf(piece);
            if (File.Exists(output) && File.ReadAllText(output) == text) return;
            Directory.CreateDirectory(Output);
            File.WriteAllText(output, text);
            AssetDatabase.ImportAsset(output);
        }

        /// <summary>点播放前先存盘，免得改了参数却还在玩旧的。</summary>
        [InitializeOnLoadMethod]
        static void SaveBeforePlay() => EditorApplication.playModeStateChanged += change =>
        {
            if (change != PlayModeStateChange.ExitingEditMode) return;
            foreach (var piece in PieceLibrary.All()) AssetDatabase.SaveAssetIfDirty(piece);
            if (RulesExport.Asset != null) AssetDatabase.SaveAssetIfDirty(RulesExport.Asset);
        };
    }
}
