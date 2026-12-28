using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>棋盘规则资产导出成内容文件。它自己存盘时导出；棋子改名、删除、修改以后也要重来一遍，因为规则里写着棋子的编号。</summary>
    public static class RulesExport
    {
        public const string Output = PieceExport.ContentRoot + "/" + ContentPack.Rules + ".json";

        /// <summary>还没有这个资产时是 null。</summary>
        public static BoardRulesAsset Asset => AssetDatabase.LoadAssetAtPath<BoardRulesAsset>(BoardRulesAsset.Path);

        /// <summary>规则有什么问题，没有问题时 <paramref name="text"/> 是导出的内容。</summary>
        public static IReadOnlyList<string> Problems(BoardRulesAsset rules, out string text)
        {
            var pieces = PieceLibrary.All().Where(piece => PieceExport.Problems(piece).Count == 0).ToList();
            var defs = pieces.Select(piece => piece.ToDef(pieces)).ToList();
            var problems = new List<string>();
            var made = rules.ToRules(pieces, problems);
            text = RulesFile.Write(made, defs);
            if (problems.Count == 0) problems.AddRange(RulesFile.Check(text, defs));
            return problems;
        }

        public static void Export()
        {
            var rules = Asset;
            if (rules == null) return;
            var problems = Problems(rules, out string text);
            if (problems.Count > 0)
            {
                Debug.LogError("棋盘规则没有导出，游戏里还是上一份：\n" + string.Join("\n", problems), rules);
                return;
            }
            if (File.Exists(Output) && File.ReadAllText(Output) == text) return;
            File.WriteAllText(Output, text);
            AssetDatabase.ImportAsset(Output);
        }

        /// <summary>规则里提到这个棋子的地方：由什么合成，换成谁，和谁组合，胜利秀里放不放。<c>Shape</c> 是形状，不是匹配表里的就是空的。</summary>
        public static IEnumerable<(string[] Shape, string Text)> MentionsOf(PieceAsset piece)
        {
            var rules = Asset;
            if (rules == null) yield break;
            foreach (var row in rules.Matches)
                if (row.product == piece) yield return (row.shape, "合成" + AxisText(row.axis & BoardRulesAsset.AxesOf(piece)) + (row.trigger ? "，并立即触发" : ""));
            foreach (var row in rules.Replaces)
            {
                if (row.from == null || row.to == null) continue;
                if (row.from == piece) yield return (null, "带有 " + row.key + " 时，换成" + row.to.DisplayName);
                if (row.to == piece) yield return (null, "带有 " + row.key + " 时，替换" + row.from.DisplayName);
            }
            foreach (var row in rules.Combines)
            {
                if (row.first == null || row.second == null || row.product == null) continue;
                if (row.product == piece) yield return (null, "由" + row.first.DisplayName + "和" + row.second.DisplayName + "组合成");
                if (row.first == piece) yield return (null, "和" + row.second.DisplayName + "组合成" + row.product.DisplayName);
                else if (row.second == piece) yield return (null, "和" + row.first.DisplayName + "组合成" + row.product.DisplayName);
            }

            int all = rules.Show.Sum(row => row.share);
            foreach (var row in rules.Show)
                if (row.piece == piece) yield return (null, "胜利秀里放" + AxisText(row.axis & BoardRulesAsset.AxesOf(piece)) + "，" + all + " 份里占 " + row.share + " 份");

            static string AxisText(Axes axis) => axis == Axes.None ? "" : "（" + Labels.Of(typeof(Axes)).Find(label => label.Value == (int)axis).Name + "）";
        }
    }
}
