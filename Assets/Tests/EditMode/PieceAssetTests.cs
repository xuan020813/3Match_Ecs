using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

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
                foreach (var field in Authored[i].Fields.Where(field => field.Type != typeof(PieceRef) && field.Type != typeof(PieceSet) && field.Type != typeof(Fate)))   // 选棋子的，资产里存的是引用，卡片各自存
                    Assert.IsNotNull(data.FindProperty("cards").GetArrayElementAtIndex(i).FindPropertyRelative("value." + field.MemberName),
                        "「" + Authored[i].Name + "」的「" + field.Name + "」存不进资产，组件上缺 [Serializable]");
            data.FindProperty("cards").GetArrayElementAtIndex(Array.FindIndex(Authored, c => c.Type == typeof(Health)))
                .FindPropertyRelative("value.Max").intValue = 7;
            data.ApplyModifiedPropertiesWithoutUndo();

            var copy = Object.Instantiate(piece);
            Assert.IsTrue(copy.ToDef().Components.TryGet(out Health health));
            Assert.AreEqual(7, health.Max);
            Assert.AreEqual(Authored.Length, copy.ToDef().Components.Values.Count);
        }

        /// <summary>「打到空」导出时次数总是 1，不管原来填了几；「指定棋子」空着就不写。</summary>
        [Test]
        public void Settings_that_do_not_apply_are_left_out_of_the_file()
        {
            var piece = ScriptableObject.CreateInstance<PieceAsset>();
            piece.name = "test-piece";
            foreach (var type in new[] { typeof(Explosion), typeof(Seek), typeof(PieceDirection) }) piece.Add(Authored.Single(c => c.Type == type));
            var data = new SerializedObject(piece);
            SerializedProperty Of(string path) => Enumerable.Range(0, piece.Cards.Count).Select(i => data.FindProperty("cards").GetArrayElementAtIndex(i).FindPropertyRelative(path)).First(found => found != null);
            Of("value.UntilEmpty").intValue = (int)YesNo.Yes;
            Of("value.Area.Shape").intValue = (int)AreaShape.Ahead;
            data.ApplyModifiedPropertiesWithoutUndo();
            StringAssert.Contains("\"爆炸\": { \"范围\": \"向前一排\", \"伤害\": 1, \"次数\": 1, \"打到空\": true }", PieceExport.TextOf(piece));
            StringAssert.DoesNotContain("指定棋子", PieceExport.TextOf(piece));
            StringAssert.DoesNotContain("直接消除", PieceExport.TextOf(piece));

            data.FindProperty("cards").GetArrayElementAtIndex(piece.Cards.ToList().FindIndex(card => card is ExplosionCard)).FindPropertyRelative("value.Count").intValue = 3;
            var chosen = Of("pieces");
            chosen.arraySize = 1;
            chosen.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("fruit"));
            Of("value.Destroys").intValue = (int)YesNo.Yes;
            data.ApplyModifiedPropertiesWithoutUndo();
            StringAssert.Contains("\"次数\": 1, \"打到空\": true", PieceExport.TextOf(piece));
            StringAssert.Contains("\"指定棋子\": [\"fruit\"], \"直接消除\": true", PieceExport.TextOf(piece));
        }

        [Component("吃棋子的")]
        struct Eater { [Field("吃哪些")] public PieceSet Food; }

        /// <summary>卡片上存的是资产，现在还没有哪个正式的组件选好几种棋子。</summary>
        sealed class Plate : ScriptableObject
        {
            [Serializable]
            public sealed class Card { public int value; public List<PieceAsset> food = new List<PieceAsset>(); }
            public Card card = new Card();
        }

        sealed class Window : EditorWindow
        {
            public Action Draw;
            void OnGUI() => Draw?.Invoke();
        }

        /// <summary>选几种棋子的那一列：点加号添一行空的，点减号去掉那一行，别的不变。</summary>
        [Test]
        public void A_list_of_pieces_grows_and_shrinks_row_by_row()
        {
            var plate = ScriptableObject.CreateInstance<Plate>();
            var data = new SerializedObject(plate);
            var eater = new ComponentSet().Add<Eater>().Get<Eater>();
            PieceAsset bomb = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("bomb")), fruit = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("fruit"));
            plate.card.food.AddRange(new[] { bomb, fruit });
            var last = new Rect();
            var window = ScriptableObject.CreateInstance<Window>();
            window.Draw = () =>
            {
                data.Update();
                new CardGui(data.FindProperty("card"), eater, new PieceChooser(new[] { bomb, fruit })).Field(nameof(Eater.Food));
                if (Event.current.type == EventType.Repaint) last = GUILayoutUtility.GetLastRect();
                data.ApplyModifiedPropertiesWithoutUndo();
            };
            window.ShowUtility();
            try
            {
                window.position = new Rect(200f, 200f, 360f, 160f);
                Click(0);
                CollectionAssert.AreEqual(new[] { bomb, fruit, null }, plate.card.food);
                Click(3);
                CollectionAssert.AreEqual(new[] { fruit, null }, plate.card.food);
                Click(1);
                Click(1);
                CollectionAssert.IsEmpty(plate.card.food);
                Click(0);
                CollectionAssert.AreEqual(new PieceAsset[] { null }, plate.card.food);
            }
            finally
            {
                window.Close();
                Object.DestroyImmediate(plate);
            }

            // 从最后一行往上数第几行，点它右边的按钮。
            void Click(int up)
            {
                window.SendEvent(new Event { type = EventType.Repaint });
                var at = new Vector2(last.xMax - 10f, last.center.y - up * (EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing));
                foreach (var type in new[] { EventType.MouseDown, EventType.MouseUp }) window.SendEvent(new Event { type = type, mousePosition = at, button = 0, clickCount = 1 });
            }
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
