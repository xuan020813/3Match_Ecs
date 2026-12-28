using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Client;
using Match3.Content;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 棋子资产存盘时，导出成内容文件；资产改名、删除时，内容文件跟着走。最后重新导出棋盘规则和道具，因为它们用到了棋子。
    /// 有问题的棋子不导出，保留上一份能用的，并在控制台说明。
    /// </summary>
    public sealed class PieceExport : AssetPostprocessor
    {
        public const string ContentRoot = "Assets/HotUpdate/Content";
        public const string Output = ContentRoot + "/pieces";

        public static bool IsPiece(string path) => path.StartsWith(PieceAsset.Folder + "/", StringComparison.Ordinal) && path.EndsWith(".asset", StringComparison.Ordinal);

        public static string OutputOf(string assetPath) => Output + "/" + Path.GetFileNameWithoutExtension(assetPath) + ".json";

        public static string TextOf(PieceAsset piece)
        {
            var used = UsedBy(piece);
            return PieceFile.Write(piece.ToDef(used), DefsOf(used));
        }

        /// <summary>参数里选的别的棋子，读得出来的。</summary>
        static List<PieceAsset> UsedBy(PieceAsset piece) => piece.References.Select(one => one.Piece).Where(one => one != null && !one.HasBrokenCards).Distinct().ToList();

        static List<PieceDef> DefsOf(IEnumerable<PieceAsset> pieces) => pieces.Select(piece => piece.ToDef()).ToList();

        // 上次查出来的，和当时牵扯到的东西各改过几次。查一个要一毫秒，换个棋子看就要全部查一遍，所以记着。工程里的文件一动就全部忘掉。
        static readonly Dictionary<PieceAsset, (List<(UnityEngine.Object Thing, int Edits)> Seen, IReadOnlyList<string> Found)> known
            = new Dictionary<PieceAsset, (List<(UnityEngine.Object, int)>, IReadOnlyList<string>)>();

        /// <summary>没有预制体、没有配图都不算问题，游戏里显示边框和名字；预制体不能当棋子用才算。</summary>
        public static IReadOnlyList<string> Problems(PieceAsset piece)
        {
            if (known.TryGetValue(piece, out var last) && last.Seen.TrueForAll(one => one.Thing != null && EditorUtility.GetDirtyCount(one.Thing) == one.Edits)) return last.Found;
            var problems = OwnProblems(piece).ToList();
            // 用到的棋子没有导出，这一个导出了游戏也读不了。
            var reached = new List<PieceAsset> { piece };
            for (int i = 0; i < reached.Count; i++) reached.AddRange(UsedBy(reached[i]).Except(reached).ToList());
            foreach (var other in reached.Skip(1))
                if (OwnProblems(other).Count > 0) problems.Add(piece.name + "：用到的「" + other.DisplayName + "」自己还没配好");
            var seen = reached.Concat(reached.Where(one => one.Prefab != null).Select(one => (UnityEngine.Object)one.Prefab));
            known[piece] = (seen.Select(one => (one, EditorUtility.GetDirtyCount(one))).ToList(), problems);
            return problems;
        }

        static IReadOnlyList<string> OwnProblems(PieceAsset piece)
        {
            var same = PieceAsset.PathsOf(piece.name);
            if (same.Length > 1) return new[] { "编号 " + piece.name + " 有 " + same.Length + " 个棋子在用，改掉多余的：" + string.Join("、", same) };
            if (piece.HasBrokenCards) return new[] { piece.name + "：有组件读不出来" };
            var problems = PieceFile.Check(TextOf(piece), piece.name, DefsOf(UsedBy(piece))).ToList();
            foreach (var (card, other) in piece.References)
                if (other == null) problems.Add(piece.name + "：「" + card.Component.Name + "」选的棋子已经被删掉了");
                else if (other.HasBrokenCards) problems.Add(piece.name + "：「" + card.Component.Name + "」选的「" + other.DisplayName + "」有组件读不出来");
            if (piece.Prefab != null && !piece.Prefab.TryGetComponent<PieceView>(out _)) problems.Add(piece.name + "：预制体 " + piece.Prefab.name + " 的根上没有 PieceView");
            return problems;
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            PieceLibrary.Forget();
            known.Clear();
            foreach (var path in imported.Concat(moved).Where(IsPiece)) Export(path);
            foreach (var path in deleted.Concat(movedFrom).Where(IsPiece))
            {
                // 只是换了目录，或者还有一个同编号的，内容文件就要留着。
                string left = PieceAsset.PathOf(Path.GetFileNameWithoutExtension(path));
                if (left != null) Export(left);
                else if (File.Exists(OutputOf(path))) AssetDatabase.DeleteAsset(OutputOf(path));
            }
            var changed = imported.Concat(moved).Concat(deleted).ToList();
            // 用到了别的棋子的，内容里写着它的编号；它改名、删掉、配好了，都要重来一遍。
            if (changed.Any(IsPiece))
                foreach (var piece in PieceLibrary.All().Where(piece => piece.References.Any())) Export(AssetDatabase.GetAssetPath(piece));
            if (changed.Any(path => IsPiece(path) || path == BoardRulesAsset.Path)) RulesExport.Export();
            BoosterExport.Follow(imported.Concat(moved), deleted.Concat(movedFrom), pieces: changed.Any(IsPiece));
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
            if (change == PlayModeStateChange.ExitingEditMode) PieceLibrary.Save();
        };
    }
}
