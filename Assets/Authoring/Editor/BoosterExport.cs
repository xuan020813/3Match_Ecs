using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Content;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>道具资产存盘时，导出成内容文件；改名、删除时，内容文件跟着走。有问题的不导出，保留上一份能用的，并在控制台说明。</summary>
    public static class BoosterExport
    {
        public const string Output = PieceExport.ContentRoot + "/boosters";

        static List<BoosterAsset> all;

        public static bool IsBooster(string path) => path.StartsWith(BoosterAsset.Folder + "/", StringComparison.Ordinal) && path.EndsWith(".asset", StringComparison.Ordinal);

        internal static string OutputOf(string assetPath) => Output + "/" + Path.GetFileNameWithoutExtension(assetPath) + ".json";

        /// <summary>照道具栏里的先后。</summary>
        public static List<BoosterAsset> All()
        {
            if (all == null || all.Exists(booster => booster == null))
                all = !AssetDatabase.IsValidFolder(BoosterAsset.Folder) ? new List<BoosterAsset>()
                    : AssetDatabase.FindAssets("t:" + nameof(BoosterAsset), new[] { BoosterAsset.Folder })
                        .Select(guid => AssetDatabase.LoadAssetAtPath<BoosterAsset>(AssetDatabase.GUIDToAssetPath(guid))).Where(booster => booster != null).ToList();
            return BoosterAsset.Sorted(all).ToList();   // 先后随时能改，不记着
        }

        /// <summary>有什么问题；没有问题就是空的。没有图标、没有特效不算问题。</summary>
        public static IReadOnlyList<string> Problems(BoosterAsset booster) => Problems(booster, out _);

        /// <param name="text">没有问题时是导出的内容。</param>
        internal static IReadOnlyList<string> Problems(BoosterAsset booster, out string text)
        {
            text = "";
            if (booster.HasBrokenCards) return new[] { booster.name + "：有效果读不出来" };
            var problems = new List<string>();
            foreach (var (card, piece) in booster.References)
                if (piece == null) problems.Add(booster.name + "：「" + card.Component.Name + "」选的棋子已经被删掉了");
                else if (piece.HasBrokenCards || PieceExport.Problems(piece).Count > 0) problems.Add(booster.name + "：「" + card.Component.Name + "」选的「" + piece.DisplayName + "」自己还没配好");
            var used = booster.References.Select(one => one.Piece).Where(piece => piece != null && !piece.HasBrokenCards).Distinct().ToList();
            var defs = used.Select(piece => piece.ToDef()).ToList();
            text = BoosterFile.Write(booster.ToDef(used), defs);
            problems.AddRange(BoosterFile.Check(text, booster.name, defs));
            return problems;
        }

        /// <summary>工程里的文件动过以后来一遍，见 <see cref="PieceExport"/>。</summary>
        /// <param name="pieces">有棋子动过：用到棋子的道具，内容里写着它的编号，要重来。</param>
        internal static void Follow(IEnumerable<string> changed, IEnumerable<string> gone, bool pieces)
        {
            all = null;
            foreach (var path in changed.Where(IsBooster).ToList()) Export(AssetDatabase.LoadAssetAtPath<BoosterAsset>(path));
            foreach (var path in gone.Where(IsBooster).ToList())
                if (All().All(booster => booster.name != Path.GetFileNameWithoutExtension(path)) && File.Exists(OutputOf(path))) AssetDatabase.DeleteAsset(OutputOf(path));
            if (pieces) foreach (var booster in All().Where(booster => booster.References.Any())) Export(booster);
        }

        static void Export(BoosterAsset booster)
        {
            if (booster == null) return;
            var problems = Problems(booster, out string text);
            string output = OutputOf(AssetDatabase.GetAssetPath(booster));
            if (problems.Count > 0)
            {
                string list = "\n" + string.Join("\n", problems);
                if (File.Exists(output)) Debug.LogError("道具没有导出，游戏里还是上一份：" + list, booster);
                else Debug.LogWarning("道具还没配好，先不导出：" + list, booster);
                return;
            }
            if (File.Exists(output) && File.ReadAllText(output) == text) return;
            Directory.CreateDirectory(Output);
            File.WriteAllText(output, text);
            AssetDatabase.ImportAsset(output);
        }
    }
}
