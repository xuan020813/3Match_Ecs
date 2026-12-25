using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Client;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Match3.Tests.EditMode
{
    public class PieceLibraryTests
    {
        const string Id = "test-only-piece";
        const string Other = "test-only-other";   // 参数里选了上面那个的
        const string Folder = "test-only-folder", Renamed = "test-only-renamed";
        static readonly string Asset = PieceAsset.Folder + "/" + Id + ".asset", Exported = PieceExport.OutputOf(Asset);

        [TearDown]
        public void CleanUp()
        {
            foreach (var path in PieceAsset.PathsOf(Other).Concat(PieceAsset.PathsOf(Id))) AssetDatabase.DeleteAsset(path);
            foreach (var folder in new[] { Folder, Renamed }) AssetDatabase.DeleteAsset(PieceAsset.Folder + "/" + folder);
            AssetDatabase.DeleteAsset(Exported);
            AssetDatabase.DeleteAsset(PieceExport.OutputOf(Other));
            foreach (string id in new[] { Id, Other }) AssetDatabase.DeleteAsset(Path.GetDirectoryName(PiecePrefab.PathOf(id)).Replace('\\', '/'));
        }

        /// <summary>「转换为」选了别的棋子：导出的是它的编号；它没配好、被删掉，都算这一个的问题。</summary>
        [Test]
        public void A_piece_can_point_at_another_and_notices_when_it_is_gone()
        {
            Assume.That(PieceLibrary.All().Any(PieceLibrary.IsUnsaved), Is.False, "有别的棋子还没存盘，先不替你存");
            var target = PieceLibrary.Create(Id, "测试用");
            var ball = PieceLibrary.Create(Other, "测试用彩球");
            target.Add(GameComponents.All.Get<Health>());   // 没有血量的，转换以后触发不了
            ball.Add(GameComponents.All.Get<ColorBall>());
            foreach (var piece in new[] { target, ball })
                Set(piece, "cards.Array.data[" + piece.Cards.ToList().FindIndex(one => one.Component.Type == typeof(Health)) + "].value.Takes", field => field.intValue = (int)DamageKinds.Explosion);
            CollectionAssert.IsEmpty(PieceExport.Problems(ball));
            StringAssert.Contains("\"转换为\": null", PieceExport.TextOf(ball));

            int card = ball.Cards.ToList().FindIndex(one => one.Component.Type == typeof(ColorBall));
            Set(ball, "cards.Array.data[" + card + "].into", field => field.objectReferenceValue = target);
            PieceLibrary.Save();
            CollectionAssert.IsEmpty(PieceExport.Problems(ball));
            StringAssert.Contains("\"转换为\": \"" + Id + "\"", File.ReadAllText(PieceExport.OutputOf(PieceAsset.PathOf(Other))));

            // 查过的结果是记着的，用到的那个改了就要重新查，还没存盘也算。
            string takes = "cards.Array.data[" + target.Cards.ToList().FindIndex(one => one.Component.Type == typeof(Health)) + "].value.Takes";
            Set(target, takes, field => field.intValue = 0);
            CollectionAssert.IsNotEmpty(PieceExport.Problems(ball));
            Set(target, takes, field => field.intValue = (int)DamageKinds.Explosion);
            CollectionAssert.IsEmpty(PieceExport.Problems(ball));

            LogAssert.Expect(LogType.Error, new Regex("棋子没有导出"));
            Assert.IsTrue(AssetDatabase.DeleteAsset(Asset));
            Assert.AreEqual(Other + "：「彩球」选的棋子已经被删掉了", PieceExport.Problems(ball).Single());
        }

        [Test]
        public void A_new_piece_is_exported_and_leaves_nothing_behind()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            CollectionAssert.Contains(PieceLibrary.All(), piece);
            Assert.IsNotNull(PieceLibrary.ProblemWithId(Id), "编号已经用过了");
            CollectionAssert.IsEmpty(PieceExport.Problems(piece));
            Assert.AreEqual(PieceExport.TextOf(piece), File.ReadAllText(Exported));

            Assert.IsTrue(AssetDatabase.DeleteAsset(Asset));   // 不用 PieceLibrary.Delete，免得每跑一次回收站里多一个文件
            Assert.IsFalse(File.Exists(Exported));
        }

        /// <summary>数据改了，或者预制体改了，都算没有存盘；存一次两边都写进硬盘。</summary>
        [Test]
        public void Saving_writes_the_piece_and_its_prefab()
        {
            Assume.That(PieceLibrary.All().Any(PieceLibrary.IsUnsaved), Is.False, "有别的棋子还没存盘，先不替你存");
            var piece = PieceLibrary.Create(Id, "测试用");
            piece.Add(GameComponents.All.Get<Fallable>());
            PiecePrefab.Sync(piece, undoable: false);
            PieceLibrary.Save();
            Assert.IsFalse(PieceLibrary.IsUnsaved(piece));
            var edits = new PieceEdits();   // 窗口里记着的那一份
            edits.LookOn(PieceLibrary.All(), double.MaxValue);
            Assert.IsFalse(edits.LookOn(PieceLibrary.All(), double.MaxValue), "没有人改，再看一圈也没有变");

            Set(piece.Prefab.GetComponent<PieceView>(), "holdSeconds", field => field.floatValue = 0.375f);
            Assert.IsTrue(PieceLibrary.IsUnsaved(piece), "只改了预制体");
            Assert.IsTrue(edits.LookOn(PieceLibrary.All(), double.MaxValue));
            Assert.IsTrue(edits.IsUnsaved(piece));
            Set(piece, "displayName", field => field.stringValue = "测试用二");
            StringAssert.DoesNotContain("测试用二", File.ReadAllText(Exported));

            PieceLibrary.Save();
            Assert.IsFalse(PieceLibrary.IsUnsaved(piece));
            StringAssert.Contains("测试用二", File.ReadAllText(Exported));
            StringAssert.Contains("0.375", File.ReadAllText(PiecePrefab.PathOf(Id)));
        }

        static void Set(Object target, string name, System.Action<SerializedProperty> change)
        {
            var data = new SerializedObject(target);
            change(data.FindProperty(name));
            data.ApplyModifiedProperties();
        }

        /// <summary>目录只是为了好找：换目录、改目录名，导出的内容一个字也不变，引用也不断。</summary>
        [Test]
        public void Moving_a_piece_between_folders_changes_nothing_else()
        {
            string inner = PieceLibrary.CreateFolder(PieceLibrary.CreateFolder("", Folder), "内层");
            Assert.AreEqual(Folder + "/内层", inner);
            CollectionAssert.IsSubsetOf(new[] { Folder, inner }, PieceLibrary.Folders());

            var piece = PieceLibrary.Create(Id, "测试用", inner);
            Assert.AreEqual(inner, PieceLibrary.FolderOf(piece));
            string text = File.ReadAllText(Exported), guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(piece));
            StringAssert.Contains(PieceLibrary.NameOf(inner), PieceLibrary.ProblemWithId(Id), "别的目录里也不能重复，并说明在哪里");

            string renamed = PieceLibrary.RenameFolder(Folder, Renamed);
            Assert.AreEqual(Renamed + "/内层", PieceLibrary.FolderOf(piece));
            AssertSame();
            PieceLibrary.Move(piece, "");
            Assert.AreEqual(Asset, AssetDatabase.GetAssetPath(piece));
            AssertSame();

            Assert.Throws<System.ArgumentException>(() => PieceLibrary.DeleteFolder(renamed), "里面还有子目录");
            PieceLibrary.DeleteFolder(renamed + "/内层");
            PieceLibrary.DeleteFolder(renamed);
            CollectionAssert.DoesNotContain(PieceLibrary.Folders(), renamed);

            void AssertSame()
            {
                Assert.AreEqual(text, File.ReadAllText(Exported));
                Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(PieceAsset.PathOf(Id)));
                CollectionAssert.IsEmpty(PieceExport.Problems(piece));
            }
        }

        /// <summary>在 Project 窗口里能复制出同编号的，这时两个都不导出，留着上一份；去掉一个就好了。</summary>
        [Test]
        public void Two_pieces_with_the_same_id_are_a_problem_until_one_is_gone()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            string text = File.ReadAllText(Exported), copy = PieceAsset.Folder + "/" + PieceLibrary.CreateFolder("", Folder) + "/" + Id + ".asset";
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("棋子没有导出"));
            Assert.IsTrue(AssetDatabase.CopyAsset(Asset, copy));
            StringAssert.Contains(copy, PieceExport.Problems(piece).Single());

            AssetDatabase.DeleteAsset(copy);
            CollectionAssert.IsEmpty(PieceExport.Problems(piece));
            Assert.AreEqual(text, File.ReadAllText(Exported));
        }

        [TestCase("")]
        [TestCase("a/b")]
        [TestCase("a:b")]
        [TestCase(".a")]
        [TestCase("a~")]
        public void A_folder_name_that_cannot_be_used_is_refused(string name) => Assert.IsNotNull(PieceLibrary.ProblemWithFolder("", name));

        [Test]
        public void A_new_prefab_is_a_variant_of_the_base_with_a_view_for_every_component()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            var prefab = piece.Prefab;
            Assert.AreEqual(PiecePrefab.Base, AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(prefab)));
            Assert.IsTrue(prefab.TryGetComponent<DeathView>(out var death), "没有血量的也会被消除");
            piece.Add(GameComponents.All.Get<Health>());
            piece.Remove(GameComponents.All.Get<Health>());
            Assert.IsFalse(PiecePrefab.Sync(piece, undoable: false));
            Assert.IsTrue(PiecePrefab.IsUsed(piece, death));
            Assert.AreSame(prefab, PiecePrefab.Create(Id, piece), "已经有了就用原来的");

            piece.Add(GameComponents.All.Get<Explosion>());
            CollectionAssert.AreEquivalent(new[] { typeof(HurtView), typeof(ExplosionView) }, PiecePrefab.MissingParts(piece, prefab), "爆炸要有血量，一起加上了");
            PiecePrefab.Sync(piece, undoable: false);
            CollectionAssert.IsEmpty(PiecePrefab.MissingParts(piece, AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(PiecePrefab.PathOf(Id))));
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
