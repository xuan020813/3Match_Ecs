using System.IO;
using System.Linq;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    public class BoosterAssetTests
    {
        /// <summary>资产和导出的内容文件一一对应，内容一样。不一样说明有人手改了 JSON，或存盘时没有导出。</summary>
        [Test]
        public void Every_booster_asset_matches_its_exported_file()
        {
            var boosters = BoosterExport.All();
            CollectionAssert.IsNotEmpty(boosters);
            CollectionAssert.AreEquivalent(boosters.Select(one => BoosterExport.OutputOf(AssetDatabase.GetAssetPath(one))), Directory.GetFiles(BoosterExport.Output, "*.json").Select(path => path.Replace('\\', '/')));
            foreach (var booster in boosters)
            {
                CollectionAssert.IsEmpty(BoosterExport.Problems(booster, out string text));
                Assert.AreEqual(text, File.ReadAllText(BoosterExport.OutputOf(AssetDatabase.GetAssetPath(booster))), booster.name);
                Assert.IsNotNull(booster.Icon, booster.name);
                Assert.AreEqual(booster.Pick == BoosterPick.Cell, booster.Fx != null, booster.name);
            }
            CollectionAssert.AllItemsAreUnique(boosters.Select(one => one.Order));
        }

        /// <summary>每种效果都有卡片，存了再读出来不变，照固定的先后放。写了新效果却忘了卡片，这里会不通过。</summary>
        [Test]
        public void Every_effect_has_a_card_that_survives_being_saved()
        {
            var booster = ScriptableObject.CreateInstance<BoosterAsset>();
            foreach (var effect in BoosterEffects.All.Reverse()) booster.Add(effect);
            var copy = Object.Instantiate(booster);
            CollectionAssert.AreEqual(BoosterEffects.All, copy.Effects.Select(card => card.Component));
            CollectionAssert.AreEquivalent(BoosterEffects.All, copy.ToDef().Effects.Values.Select(value => value.Type));
            foreach (var effect in BoosterEffects.All) copy.Remove(effect);
            CollectionAssert.IsEmpty(copy.Effects);
        }

        /// <summary>只有道具才有的效果，棋子加不了，写在棋子文件里也读不了。</summary>
        [Test]
        public void Effects_only_boosters_have_are_not_piece_components()
        {
            foreach (var effect in new[] { typeof(Knock), typeof(Reshuffle), typeof(FreeSwap) }.Select(BoosterEffects.TypeOf))
            {
                CollectionAssert.DoesNotContain(GameComponents.All.Types, effect);
                string piece = "{ \"名字\": \"试\", \"占格\": \"1x1\", \"层\": \"棋子层\", \"组件\": { \"" + effect.Name + "\": {} } }";
                StringAssert.Contains("没有「" + effect.Name + "」这个组件", string.Join("\n", PieceFile.Check(piece, "test")));
            }
        }
    }
}
