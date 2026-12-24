using System.IO;
using System.Linq;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    public class PieceAssetTests
    {
        static readonly ComponentType[] Authored = GameComponents.All.Types.Where(c => c.Type != typeof(Unit)).ToArray();

        /// <summary>资产和导出的内容文件一一对应，内容一样。不一样说明有人手改了 JSON，或存盘时没有导出。</summary>
        [Test]
        public void Every_piece_asset_matches_its_exported_file()
        {
            var assets = AssetDatabase.FindAssets("t:PieceAsset", new[] { PieceAsset.Folder }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
            CollectionAssert.IsNotEmpty(assets);
            CollectionAssert.AreEquivalent(assets.Select(PieceExport.OutputOf),
                Directory.GetFiles(PieceExport.Output, "*.json").Select(p => p.Replace('\\', '/')));
            foreach (var path in assets)
            {
                var piece = AssetDatabase.LoadAssetAtPath<PieceAsset>(path);
                CollectionAssert.IsEmpty(PieceExport.Problems(piece));
                Assert.AreEqual(File.ReadAllText(PieceExport.OutputOf(path)), PieceExport.TextOf(piece), path);
            }
        }

        /// <summary>每个组件都有卡片，参数存进资产再读出来不变。写了新组件却忘了卡片或 [Serializable]，这里会不通过。</summary>
        [Test]
        public void Every_component_has_a_card_that_survives_being_saved()
        {
            var piece = ScriptableObject.CreateInstance<PieceAsset>();
            foreach (var component in Authored) piece.Add(component);
            CollectionAssert.AreEqual(Authored, piece.Cards.Select(c => c.Component));

            var data = new SerializedObject(piece);
            for (int i = 0; i < Authored.Length; i++)
                foreach (var field in Authored[i].Fields.Where(field => field.Type != typeof(PieceRef)))   // 选棋子的，资产里存的是引用，卡片各自存
                    Assert.IsNotNull(data.FindProperty("cards").GetArrayElementAtIndex(i).FindPropertyRelative("value." + field.MemberName),
                        "「" + Authored[i].Name + "」的「" + field.Name + "」存不进资产，组件上缺 [Serializable]");
            data.FindProperty("cards").GetArrayElementAtIndex(System.Array.FindIndex(Authored, c => c.Type == typeof(Health)))
                .FindPropertyRelative("value.Max").intValue = 7;
            data.ApplyModifiedPropertiesWithoutUndo();

            var copy = Object.Instantiate(piece);
            Assert.IsTrue(copy.ToDef().Components.TryGet(out Health health));
            Assert.AreEqual(7, health.Max);
            Assert.AreEqual(Authored.Length, copy.ToDef().Components.Values.Count);
        }

        [Test]
        public void Requirements_come_along_and_go_together()
        {
            var piece = ScriptableObject.CreateInstance<PieceAsset>();
            piece.Add(GameComponents.All.Get<Trigger>());
            Assert.IsTrue(piece.Has(GameComponents.All.Get<Health>()));
            piece.Remove(GameComponents.All.Get<Health>());
            CollectionAssert.IsEmpty(piece.Cards);
        }
    }
}
