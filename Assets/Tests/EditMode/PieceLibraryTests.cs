using System.IO;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Client;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;

namespace Match3.Tests.EditMode
{
    public class PieceLibraryTests
    {
        const string Id = "test-only-piece";
        static readonly string Asset = PieceAsset.PathOf(Id), Exported = PieceExport.OutputOf(Asset);

        [TearDown]
        public void CleanUp()
        {
            AssetDatabase.DeleteAsset(Asset);
            AssetDatabase.DeleteAsset(Exported);
            AssetDatabase.DeleteAsset(Path.GetDirectoryName(PieceLibrary.PrefabPathOf(Id)).Replace('\\', '/'));
        }

        [Test]
        public void A_new_piece_is_exported_without_a_prefab_and_leaves_nothing_behind()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            CollectionAssert.Contains(PieceLibrary.All(), piece);
            Assert.IsNotNull(PieceLibrary.ProblemWithId(Id), "编号已经用过了");
            CollectionAssert.IsEmpty(PieceExport.Problems(piece));
            Assert.AreEqual(PieceExport.TextOf(piece), File.ReadAllText(Exported));

            Assert.IsTrue(AssetDatabase.DeleteAsset(Asset));   // 不用 PieceLibrary.Delete，免得每跑一次回收站里多一个文件
            Assert.IsFalse(File.Exists(Exported));
        }

        [Test]
        public void A_new_prefab_is_a_variant_of_the_base_with_a_view_for_every_component()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            piece.Add(GameComponents.All.Get<PieceColor>());
            var prefab = PieceLibrary.CreatePrefab(piece);
            Assert.AreEqual(PieceLibrary.BasePrefab, AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(prefab)));
            Assert.IsTrue(prefab.TryGetComponent<ColorView>(out _));
            Assert.AreSame(prefab, PieceLibrary.CreatePrefab(piece), "已经有了就用原来的");

            piece.Add(GameComponents.All.Get<Health>());
            CollectionAssert.AreEqual(new[] { typeof(DeathView) }, PieceLibrary.MissingParts(piece, prefab));
            PieceLibrary.AddPart(prefab, typeof(DeathView));
            CollectionAssert.IsEmpty(PieceLibrary.MissingParts(piece, AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(PieceLibrary.PrefabPathOf(Id))));
        }

        [Test]
        public void A_prefab_that_is_not_a_piece_is_a_problem()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            var data = new SerializedObject(piece);
            data.FindProperty("prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/HotUpdate/Art/Pieces/Common/Fx/VFX_FruitMatch.prefab");
            data.ApplyModifiedPropertiesWithoutUndo();
            CollectionAssert.IsNotEmpty(PieceExport.Problems(piece));
        }

        [TestCase("")]
        [TestCase("1st")]
        [TestCase("水果")]
        [TestCase("a/b")]
        [TestCase("a b")]
        public void An_id_that_cannot_be_used_is_refused(string id) => Assert.IsNotNull(PieceLibrary.ProblemWithId(id));

        [Test]
        public void Deleting_a_piece_that_levels_use_is_warned_about()
        {
            CollectionAssert.IsNotEmpty(PieceLibrary.BrokenWithout("fruit"));
            CollectionAssert.IsEmpty(PieceLibrary.BrokenWithout("no-such-piece"));
        }
    }
}
