using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    public class BoardRulesTests
    {
        BoardRulesAsset rules;

        [SetUp]
        public void SetUp() => rules = Object.Instantiate(RulesExport.Asset);   // 改的是副本，不存盘

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(rules);

        static PieceAsset Piece(string id) => AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(id));

        void Edit(string path, System.Action<SerializedProperty> change)
        {
            var data = new SerializedObject(rules);
            change(data.FindProperty(path));
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        IReadOnlyList<string> Problems() => RulesExport.Problems(rules, out _);

        [Test]
        public void The_rules_asset_matches_its_exported_file()
        {
            CollectionAssert.IsEmpty(RulesExport.Problems(RulesExport.Asset, out string text));
            Assert.AreEqual(text, File.ReadAllText(RulesExport.Output).Replace("\r\n", "\n"), "在棋子窗口里打开棋盘规则存一次，就会重新导出");
        }

        [Test]
        public void An_empty_product_only_clears()
        {
            Edit("matches.Array.data[0].product", product => product.objectReferenceValue = null);
            CollectionAssert.IsEmpty(Problems());
            var made = rules.ToRules(PieceLibrary.All(), new List<string>());
            Assert.AreEqual(MatchRule.Nothing, made.Matches[0].Product);
        }

        /// <summary>没填好的一行不挡别的行：预览照样能用，但是不导出。</summary>
        [Test]
        public void An_unfinished_row_is_explained_and_skipped()
        {
            Edit("matches.Array.data[0].shape", shape => shape.arraySize = 0);
            StringAssert.StartsWith("匹配第 1 行：形状至少要有两格", Problems().Single());
            Assert.AreEqual(rules.Matches.Count() - 1, rules.ToRules(PieceLibrary.All(), new List<string>()).Matches.Count);

            Edit("combines.Array.data[0].second", second => second.objectReferenceValue = null);
            Assert.AreEqual("组合第 1 行：三个棋子都要选", Problems()[1]);
        }

        [Test]
        public void An_unfinished_replacement_is_explained_and_skipped()
        {
            Edit("replaces.Array.data[0].key", key => key.stringValue = "");
            StringAssert.Contains("「key」不能是空的", Problems().Single());

            Edit("replaces.Array.data[0].to", to => to.objectReferenceValue = null);
            Assert.AreEqual("替换第 1 行：两个棋子都要选", Problems().Single());
            Assert.IsEmpty(rules.ToRules(PieceLibrary.All(), new List<string>()).Replaces);
        }

        [Test]
        public void An_unfinished_row_of_the_show_is_explained_and_skipped()
        {
            Assert.AreEqual(3, rules.ToRules(PieceLibrary.All(), new List<string>()).Show.Count);
            Edit("show.Array.data[2].share", share => share.intValue = 0);
            Assert.AreEqual("胜利秀第 3 行：份数至少是 1", Problems().Single());
            Edit("show.Array.data[2].piece", piece => piece.objectReferenceValue = null);
            Assert.AreEqual("胜利秀第 3 行：要选一个棋子", Problems().Single());
            Assert.AreEqual(2, rules.ToRules(PieceLibrary.All(), new List<string>()).Show.Count);
        }

        /// <summary>面板上点加号，四张表都多出一行没有填的，新的一行胜利秀已经有份数。</summary>
        [TestCase("matches")]
        [TestCase("replaces")]
        [TestCase("combines")]
        [TestCase("show")]
        public void Each_card_can_add_a_row(string table)
        {
            var editor = UnityEditor.Editor.CreateEditor(rules);
            try
            {
                var list = (ReorderableList)typeof(BoardRulesEditor).GetField(table, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(editor);
                int before = list.count;
                list.onAddCallback(list);
                editor.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                Assert.AreEqual((before + 1, before), (list.count, list.index));
                Assert.IsNotEmpty(Problems(), "还没有填");
                if (table == "show") Assert.AreEqual((true, 10), (rules.Show.Last().piece == null, rules.Show.Last().share));
            }
            finally { Object.DestroyImmediate(editor); }
        }

        [Test]
        public void The_share_is_shown_as_a_percentage()
        {
            Assert.AreEqual("30%", BoardRulesEditor.PercentOf(new[] { 30, 30, 40 }, 30));
            Assert.AreEqual("33%", BoardRulesEditor.PercentOf(new[] { 1, 1, 1 }, 1));
            Assert.AreEqual("100%", BoardRulesEditor.PercentOf(new[] { 7 }, 7));
            Assert.AreEqual("不到 1%", BoardRulesEditor.PercentOf(new[] { 1, 999 }, 1));
            Assert.AreEqual("50%", BoardRulesEditor.PercentOf(new[] { int.MaxValue, int.MaxValue }, int.MaxValue));
            Assert.AreEqual("0%", BoardRulesEditor.PercentOf(new[] { 0 }, 0));
        }

        [Test]
        public void A_deleted_piece_is_not_the_same_as_no_piece()
        {
            var gone = ScriptableObject.CreateInstance<PieceAsset>();
            Edit("matches.Array.data[0].product", product => product.objectReferenceValue = gone);
            Object.DestroyImmediate(gone);
            Assert.AreEqual("匹配第 1 行：生成的棋子已经被删掉了", Problems().Single());
        }

        [Test]
        public void A_piece_knows_where_the_rules_mention_it()
        {
            var mentions = RulesExport.MentionsOf(Piece("drone")).ToList();
            CollectionAssert.IsSubsetOf(new[] { "合成", "和无人机组合成双无人机" }, mentions.Select(one => one.Text));
            Assert.IsNotNull(mentions.First(one => one.Text == "合成").Shape);
            CollectionAssert.AreEqual(new[] { "由无人机和无人机组合成" }, RulesExport.MentionsOf(Piece("double-drone")).Select(one => one.Text));
            Assert.IsEmpty(RulesExport.MentionsOf(Piece("fruit")));
            CollectionAssert.IsSubsetOf(new[] { "合成（竖）", "合成（横）", "胜利秀里放（横），100 份里占 30 份" }, RulesExport.MentionsOf(Piece("rocket")).Select(one => one.Text));
            CollectionAssert.Contains(RulesExport.MentionsOf(Piece("rainbow")).Select(one => one.Text), "带有 super_ball 时，换成超级彩球");
            Assert.AreEqual("带有 super_ball 时，替换彩球", RulesExport.MentionsOf(Piece("super-rainbow")).First().Text);
        }
    }
}
