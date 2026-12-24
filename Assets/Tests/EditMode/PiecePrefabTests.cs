using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Authoring;
using Match3.Authoring.Editor;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    public class PiecePrefabTests
    {
        const string Id = "test-only-piece", Heir = "test-only-heir";
        const string Pieces = "Assets/HotUpdate/Art/Pieces/";

        [TearDown]
        public void CleanUp()
        {
            foreach (string id in new[] { Heir, Id })
            {
                foreach (var path in PieceAsset.PathsOf(id)) AssetDatabase.DeleteAsset(path);
                AssetDatabase.DeleteAsset(PieceExport.OutputOf(PieceAsset.Folder + "/" + id + ".asset"));
                AssetDatabase.DeleteAsset(Path.GetDirectoryName(PiecePrefab.PathOf(id)).Replace('\\', '/'));
            }
        }

        static ComponentType Type<T>() where T : unmanaged => GameComponents.All.Get<T>();
        static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);
        static GameObject PrefabOf(string id) => Load(PiecePrefab.PathOf(id));

        static void Set(Object target, string name, Object value)
        {
            var data = new SerializedObject(target);
            data.FindProperty(name).objectReferenceValue = value;
            data.ApplyModifiedProperties();
        }

        static Object Get(Object target, string name) => new SerializedObject(target).FindProperty(name).objectReferenceValue;

        /// <summary>和编辑器里点「添加组件」一样：数据和预制体算同一步。</summary>
        static void Change(PieceAsset piece, System.Action change)
        {
            Undo.IncrementCurrentGroup();
            Undo.RegisterCompleteObjectUndo(piece, "测试");
            change();
            EditorUtility.SetDirty(piece);
            PiecePrefab.Sync(piece, undoable: true);
        }

        [Test]
        public void Views_come_and_go_with_the_data_and_undo_takes_one_step()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            Assert.AreEqual(PiecePrefab.PathOf(Id), AssetDatabase.GetAssetPath(piece.Prefab));
            Assert.AreEqual(PiecePrefab.Base, AssetDatabase.GetAssetPath(PiecePrefab.ParentOf(piece.Prefab)));

            Change(piece, () => piece.Add(Type<Explosion>()));
            Assert.IsTrue(piece.Prefab.TryGetComponent<ExplosionView>(out _));
            Assert.IsTrue(PieceLibrary.IsUnsaved(piece));
            Undo.PerformUndo();
            Assert.IsFalse(piece.Has(Type<Explosion>()));
            Assert.IsFalse(piece.Prefab.TryGetComponent<ExplosionView>(out _));
            Assert.IsFalse(PiecePrefab.Sync(piece, undoable: false), "撤销以后两边对得上，不用再改");
            Undo.PerformRedo();
            Assert.IsTrue(piece.Has(Type<Explosion>()) && piece.Prefab.TryGetComponent<ExplosionView>(out _));

            Change(piece, () => piece.Remove(Type<Explosion>()));
            Assert.IsFalse(piece.Prefab.TryGetComponent<ExplosionView>(out _), "什么都没配过，跟着去掉");
        }

        [Test]
        public void A_view_with_something_in_it_stays_until_it_is_removed_by_hand()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            Change(piece, () => piece.Add(Type<Explosion>()));
            Set(piece.Prefab.GetComponent<ExplosionView>(), "fx", Load(Pieces + "bomb/Fx/FX_Bangalore_Hit.prefab"));
            Change(piece, () => piece.Remove(Type<Explosion>()));

            var view = piece.Prefab.GetComponent<ExplosionView>();
            Assert.IsNotNull(view);
            Assert.IsFalse(PiecePrefab.IsUsed(piece, view));
            PiecePrefab.Remove(view);
            Assert.IsFalse(piece.Prefab.TryGetComponent<ExplosionView>(out _));
        }

        /// <summary>别的棋子沿用着它的预制体，还要这个画面组件，就不能去掉。</summary>
        [Test]
        public void A_view_that_a_follower_needs_is_not_taken_away()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            piece.Add(Type<Explosion>());
            PiecePrefab.Sync(piece, undoable: false);
            var heir = Copy("bomb", Heir);
            PiecePrefab.SetParent(heir.Prefab, piece.Prefab);
            Assert.IsNotNull(PrefabUtility.GetCorrespondingObjectFromSource(heir.Prefab.GetComponent<ExplosionView>()));

            Change(piece, () => piece.Remove(Type<Explosion>()));
            Assert.IsTrue(piece.Prefab.TryGetComponent<ExplosionView>(out var view));
            CollectionAssert.AreEqual(new[] { heir }, PiecePrefab.WhoElseNeeds(piece, view));
        }

        /// <summary>不管给的是图还是特效，做出来都是一样的结构。</summary>
        [Test]
        public void A_picture_or_an_effect_is_made_into_a_look()
        {
            PieceLibrary.Create(Id, "测试用");
            Sprite red = Load<Sprite>(Pieces + "fruit/Sprites/dot_red.png"), blue = Load<Sprite>(Pieces + "fruit/Sprites/dot_blue.png");
            GameObject bomb = Load(Pieces + "bomb/Fx/FX_Bangalore_Main.prefab"), drone = Load(Pieces + "drone/Fx/FX_UAV_Main.prefab");
            Assert.IsNotNull(LookPrefab.ProblemWith(PrefabOf("bomb")), "棋子不能当外观");
            Assert.IsNotNull(LookPrefab.ProblemWith(null));

            var look = LookPrefab.Create(red, Id, Id + "-look");
            StringAssert.StartsWith(Pieces + Id + "/Look/", AssetDatabase.GetAssetPath(look));
            Assert.AreSame(red, BodyOf(look).GetComponent<SpriteRenderer>().sprite);
            var clip = Load<AnimationClip>(Pieces + "bomb/Animation/FX_Bangalore_Start.anim");
            var data = new SerializedObject(look);
            LookPrefab.AddPlayer(data);
            data.FindProperty("made").objectReferenceValue = clip;
            data.ApplyModifiedProperties();
            Set(Get(look, "outline"), "m_Sprite", red);

            LookPrefab.SetBody(look, blue);
            Assert.AreSame(blue, BodyOf(look).GetComponent<SpriteRenderer>().sprite);
            Assert.AreSame(clip, Get(look, "made"), "图换图，动画留着");

            foreach (var effect in new[] { bomb, drone })
            {
                LookPrefab.SetBody(look, effect);
                Assert.AreSame(effect, PrefabUtility.GetCorrespondingObjectFromOriginalSource(BodyOf(look).gameObject));
                Assert.AreSame(effect.GetComponentInChildren<FxClipPlayer>(true).Clip, Get(look, "rest"), "「平常」先用它自己的");
                Assert.IsNull(Get(look, "made"), "换了东西，原来的动画对不上");
                Assert.IsTrue(((Component)Get(look, "player")).transform.IsChildOf(BodyOf(look)));
                Assert.AreSame(red, Get(Get(look, "outline"), "m_Sprite"), "描边留着");
            }
            Assert.AreNotEqual(AssetDatabase.GetAssetPath(look), AssetDatabase.GetAssetPath(LookPrefab.Create(red, Id, Id + "-look")), "同名的不能盖掉");
        }

        static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);
        static Transform BodyOf(PieceLook look) => look.transform.Find("Body");

        /// <summary>旧工程里找不到图的，先显示边框和名字。配了图就从这里去掉。</summary>
        static readonly string[] NoPicture =
        {
            "stone",
            // 样子还没搬过来的，搬一种删一种。
            "crate", "colored-crate", "cage", "magic-chain", "mushroom-box", "chess", "gem-cutter", "sea-mine", "curtain", "liquid-explosive-box",
            "weapon-rack", "chestnut", "perfume-box", "explosive-barrel-set", "marble", "target-rack", "target", "color-changing-gem", "candle-box",
            "leaves", "snow-field", "bridge-arch", "turtle", "bird", "bird-feather", "ice-sculpture", "beehive", "beehive-closed", "stacked-small",
            "stacked-medium", "stacked-big",
            "acorn", "acorn-box", "acorn-box-closed", "anchor-launcher", "bamboo", "bat-niche", "bonsai", "cauldron", "conveyor", "dryad-chest",
            "duck-egg", "flowerbed", "gummy-maker", "hamster-box", "harvester", "hopping-frog", "ice", "lantern", "magic-key", "mint-cart",
            "monster-book", "monster-book-connection-point", "owl-mailbox", "packaged-gummy-horizontal", "packaged-gummy-vertical", "rabbit-hole",
            "red-tile", "roller-blind", "rolling-log", "shrub", "snowball-machine", "snowball-machine-closed", "trophy", "trophy-rack",
            "turtle-nest", "vase-maker", "wheat",
        };

        /// <summary>全部外观都是同一种结构，只用一张图的也是。棋子自己的预制体上不放图。</summary>
        [Test]
        public void Every_look_is_built_the_same_way()
        {
            var bases = new[] { Load(LookPrefab.Base), Load(LookPrefab.PictureBase) };
            foreach (var piece in PieceLibrary.All())
            {
                Assert.IsTrue(piece.Prefab.TryGetComponent(out LookView view), piece.name);
                Assert.AreEqual(!NoPicture.Contains(piece.name), view.All.Any(), piece.name + " 有没有外观");
                CollectionAssert.IsEmpty(piece.Prefab.GetComponent<PieceView>().Gem.GetComponents<Renderer>(), piece.name);
                Assert.IsNull(piece.Prefab.GetComponentInChildren<FxClipPlayer>(true), piece.name);
                foreach (var look in view.All)
                {
                    string name = AssetDatabase.GetAssetPath(look);
                    CollectionAssert.Contains(bases, PrefabUtility.GetCorrespondingObjectFromSource(look.gameObject), name);
                    CollectionAssert.AreEquivalent(new[] { "Body", "Outline" }, look.transform.Cast<Transform>().Select(child => child.name), name);
                    Assert.AreSame(look.transform.Find("Outline"), ((Component)Get(look, "outline")).transform, name);
                    Assert.IsFalse(look.transform.Find("Outline").gameObject.activeSelf, name);
                    var player = Get(look, "player");
                    if (player != null) Assert.IsNotNull(Get(look, "rest"), name + " 会动，但没有配「平常」");
                }
            }
        }

        /// <summary>
        /// 炸弹改成沿用无人机，再改回底板：炸弹自己的、沿用炸弹的那个棋子自己的，全都要和原来一样。中间那一步，自己没有的要变成无人机的。
        /// </summary>
        [Test]
        public void Following_another_piece_and_going_back_loses_nothing()
        {
            var piece = Copy("bomb", Id);
            var heir = Copy("bomb", Heir);
            PiecePrefab.SetParent(heir.Prefab, piece.Prefab);
            var windUp = Load(Pieces + "bomb-bomb/Fx/FX_Bangalore_Double.prefab");
            Set(heir.Prefab.GetComponent<ExplosionView>(), "windUp", windUp);
            PieceLibrary.Save();
            var before = new[] { ContentsOf(piece.Prefab), ContentsOf(heir.Prefab) };
            Assert.AreEqual(ContentsOf(PrefabOf("bomb")).Count, before[0].Count);
            var drone = PrefabOf("drone");
            CollectionAssert.DoesNotContain(PiecePrefab.ParentChoices(piece.Prefab), heir.Prefab, "会绕成一圈");

            PiecePrefab.SetParent(piece.Prefab, drone);
            Assert.AreSame(drone, PiecePrefab.ParentOf(piece.Prefab));
            Assert.AreSame(piece.Prefab, PiecePrefab.ParentOf(heir.Prefab));
            foreach (var one in new[] { piece, heir })
            {
                Assert.AreEqual("bomb-look", Get(one.Prefab.GetComponent<LookView>(), "common").name);
                Assert.AreEqual("FX_Bangalore_Hit", Get(one.Prefab.GetComponent<ExplosionView>(), "fx").name);
                Assert.AreSame(Get(drone.GetComponent<SeekView>(), "flyer"), Get(one.Prefab.GetComponent<SeekView>(), "flyer"));
            }
            Assert.AreSame(windUp, Get(heir.Prefab.GetComponent<ExplosionView>(), "windUp"));

            PiecePrefab.SetParent(piece.Prefab, Load(PiecePrefab.Base));
            AssertSame(before[0], ContentsOf(piece.Prefab));
            AssertSame(before[1], ContentsOf(heir.Prefab));
            Assert.IsNull(PiecePrefab.ProblemWithRebuilding(piece.Prefab));
        }

        [Test]
        public void A_prefab_changed_by_hand_is_not_rebuilt()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            using (var edit = new PrefabUtility.EditPrefabContentsScope(PiecePrefab.PathOf(Id))) new GameObject("手动加的").transform.SetParent(edit.prefabContentsRoot.transform);
            StringAssert.Contains("手动加的", PiecePrefab.ProblemWithRebuilding(piece.Prefab));
            Assert.Throws<System.ArgumentException>(() => PiecePrefab.SetParent(piece.Prefab, PrefabOf("drone")));
            Assert.IsFalse(PieceLibrary.TakesPrefab(piece), "动过的不能跟着删");
        }

        [Test]
        public void An_untouched_prefab_goes_with_its_piece()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            piece.Add(Type<Explosion>());
            PiecePrefab.Sync(piece, undoable: false);
            Assert.IsTrue(PieceLibrary.TakesPrefab(piece));
            Set(piece.Prefab.GetComponent<ExplosionView>(), "fx", Load(Pieces + "bomb/Fx/FX_Bangalore_Hit.prefab"));
            Assert.IsFalse(PieceLibrary.TakesPrefab(piece));
            Assert.IsFalse(PieceLibrary.TakesPrefab(AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf("bomb"))));
            PieceLibrary.Save();
        }

        /// <summary>现有的棋子打开窗口时不会被改动。</summary>
        [Test]
        public void Existing_pieces_are_already_in_step()
        {
            foreach (var piece in PieceLibrary.All())
            {
                Assert.IsNotNull(piece.Prefab, piece.name);
                CollectionAssert.IsEmpty(PiecePrefab.MissingParts(piece, piece.Prefab), piece.name);
                Assert.IsNull(PiecePrefab.ProblemWithRebuilding(piece.Prefab), piece.name);
            }
        }

        /// <summary>「随机颜色」的图只给关卡编辑器看。打包会跳过名叫 Editor 的文件夹，放在别处就带进去了。</summary>
        [Test]
        public void Random_color_pictures_stay_out_of_the_bundles()
        {
            foreach (var piece in PieceLibrary.All())
                if (piece.Prefab != null && piece.Prefab.TryGetComponent(out LookView look) && look.Random != null)
                    foreach (string path in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(look.Random)).Where(path => path.StartsWith(Pieces + piece.name + "/")))
                        StringAssert.Contains("/Editor/", path, piece.name);
        }

        /// <summary>没有外观就显示边框和名字；有外观，但不是这种颜色的，也一样。</summary>
        [Test]
        public void A_piece_without_a_look_shows_its_name()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            piece.Add(Type<PieceColor>());
            PiecePrefab.Sync(piece, undoable: false);
            var look = LookPrefab.Create(Load<Sprite>(Pieces + "fruit/Sprites/dot_red.png"), Id, Id + "-look");
            Assert.IsTrue(ShowsName(piece));

            AddRow(piece.Prefab, Colors.Blue, Axes.None, 0, look);
            Assert.IsTrue(ShowsName(piece), "只配了蓝的");
            AddRow(piece.Prefab, Colors.Red, Axes.None, 0, look);
            Assert.IsFalse(ShowsName(piece));
            new SerializedObject(piece.Prefab.GetComponent<LookView>()).With(data => data.FindProperty("rows").arraySize = 0);
            Assert.IsTrue(ShowsName(piece));
            Set(piece.Prefab.GetComponent<LookView>(), "common", look);
            Assert.IsFalse(ShowsName(piece));
            PieceLibrary.Save();

            static bool ShowsName(PieceAsset piece)
            {
                var view = Object.Instantiate(piece.Prefab).GetComponent<PieceView>();
                try
                {
                    view.Prepare();
                    view.Show(piece.ToDef(), Colors.Red);
                    var title = view.GetComponentInChildren<TextMesh>();   // 关着的找不到
                    if (title != null) Assert.AreEqual("测试用", title.text);
                    return title != null;
                }
                finally { Object.DestroyImmediate(view.gameObject); }
            }
        }

        static void AddRow(GameObject prefab, Colors color, Axes axis, int health, PieceLook look) => new SerializedObject(prefab.GetComponent<LookView>()).With(data =>
        {
            var rows = data.FindProperty("rows");
            rows.arraySize++;
            var row = rows.GetArrayElementAtIndex(rows.arraySize - 1);
            row.FindPropertyRelative("color").intValue = (int)color;
            row.FindPropertyRelative("axis").intValue = (int)axis;
            row.FindPropertyRelative("health").intValue = health;
            row.FindPropertyRelative("look").objectReferenceValue = look;
        });

        /// <summary>条件多的那一行优先；血量写的是「还剩这么多或更少」，挨了打就换。</summary>
        [Test]
        public void The_most_specific_look_is_used_and_changes_with_the_health()
        {
            var piece = PieceLibrary.Create(Id, "测试用");
            var picture = Load<Sprite>(Pieces + "fruit/Sprites/dot_red.png");
            PieceLook Make(string name) => LookPrefab.Create(picture, Id, name);
            Set(piece.Prefab.GetComponent<LookView>(), "common", Make("full"));
            AddRow(piece.Prefab, Colors.None, Axes.None, 1, Make("one"));
            AddRow(piece.Prefab, Colors.None, Axes.None, 3, Make("three"));
            AddRow(piece.Prefab, Colors.Red, Axes.None, 0, Make("red"));
            AddRow(piece.Prefab, Colors.Red, Axes.None, 1, Make("red-one"));
            PieceLibrary.Save();

            var view = Object.Instantiate(piece.Prefab).GetComponent<PieceView>();
            try
            {
                view.Prepare();
                view.Show(piece.ToDef(), Colors.Blue, 5);
                var seen = new List<string> { view.Look.Shown.name };
                for (int left = 4; left > 0; left--) { view.PlayHurt(left); seen.Add(view.Look.Shown.name); }
                CollectionAssert.AreEqual(new[] { "full", "full", "three", "three", "one" }, seen);
                view.Show(piece.ToDef(), Colors.Red, 5);
                Assert.AreEqual("red", view.Look.Shown.name);
                view.PlayHurt(1);
                Assert.AreEqual("red-one", view.Look.Shown.name);
                view.PlayRecolored(Colors.Blue);
                Assert.AreEqual("one", view.Look.Shown.name, "换了色，还是那么多血");
                view.PlayRecolored(Colors.Red);
                view.PlayHealed(5);
                Assert.AreEqual("red", view.Look.Shown.name, "回了血就换回来");
                view.Show(piece.ToDef(), default);
                Assert.AreEqual("full", view.Look.Shown.name, "没有血量的，不看血量那几行");
                Assert.AreEqual(1, view.GetComponentsInChildren<PieceLook>().Length, "同时只有一个亮着");
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }

        /// <summary>火箭横竖各用自己的本体和描边，换来换去只留一个亮着；没分横竖的，两个方向一样。</summary>
        [Test]
        public void Each_direction_shows_its_own_look()
        {
            foreach (var (id, own) in new[] { ("rocket", true), ("drone-rocket", false) })
            {
                var piece = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(id));
                var view = Object.Instantiate(piece.Prefab).GetComponent<PieceView>();
                try
                {
                    view.Prepare();
                    var seen = new List<string>();
                    foreach (var axis in new[] { Axes.Horizontal, Axes.Vertical, Axes.Horizontal })
                    {
                        view.Show(piece.ToDef(), axis);
                        Assert.IsNull(view.GetComponentInChildren<TextMesh>(), id + " 应该有样子，不显示名字");
                        Assert.AreEqual(1, view.GetComponentsInChildren<FxClipPlayer>().Length, id + " 同时只有一个亮着");
                        seen.Add(view.Look.Shown.name);
                    }
                    Assert.AreEqual(seen[0], seen[2]);
                    Assert.AreEqual(own, seen[0] != seen[1], id + "：" + string.Join("、", seen));
                }
                finally { Object.DestroyImmediate(view.gameObject); }
            }
        }

        /// <summary>把现成的棋子连同预制体复制一份，拿来折腾。外观还用原来的。</summary>
        static PieceAsset Copy(string id, string to)
        {
            AssetDatabase.CreateFolder(Pieces.TrimEnd('/'), to);
            Assert.IsTrue(AssetDatabase.CopyAsset(PiecePrefab.PathOf(id), PiecePrefab.PathOf(to)));
            Assert.IsTrue(AssetDatabase.CopyAsset(PieceAsset.PathOf(id), PieceAsset.Folder + "/" + to + ".asset"));
            var piece = AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(to));
            PiecePrefab.SetPrefab(piece, PrefabOf(to));
            AssetDatabase.SaveAssetIfDirty(piece);
            return piece;
        }

        static void AssertSame(SortedDictionary<string, string> expected, SortedDictionary<string, string> actual)
            => CollectionAssert.IsEmpty(expected.Except(actual).Select(pair => "原来 " + pair).Concat(actual.Except(expected).Select(pair => "现在 " + pair)).Take(12));

        /// <summary>整个预制体里的每一个值。指着自己里面的，写成路径。</summary>
        static SortedDictionary<string, string> ContentsOf(GameObject prefab)
        {
            var all = new SortedDictionary<string, string>(System.StringComparer.Ordinal);
            foreach (var place in prefab.GetComponentsInChildren<Transform>(true))
            {
                string at = AnimationUtility.CalculateTransformPath(place, prefab.transform);
                all[at + " 开着"] = place.gameObject.activeSelf.ToString();
                foreach (var component in place.GetComponents<Component>())
                {
                    var value = new SerializedObject(component).GetIterator();
                    for (bool first = true; value.NextVisible(first); first = value.propertyType == SerializedPropertyType.Generic)
                    {
                        string text;
                        switch (value.propertyType)
                        {
                            case SerializedPropertyType.Generic: continue;
                            case SerializedPropertyType.ObjectReference: text = NameOf(value.objectReferenceValue); break;
                            case SerializedPropertyType.AnimationCurve: text = string.Join(";", value.animationCurveValue.keys.Select(key => key.time + "," + key.value + "," + key.inTangent)); break;
                            default: text = value.boxedValue?.ToString() ?? ""; break;
                        }
                        all[at + "|" + component.GetType().Name + "." + value.propertyPath] = text;
                    }
                }
            }
            return all;

            string NameOf(Object value)
            {
                if (value == null) return "";
                var holder = value is Component component ? component.transform : (value as GameObject)?.transform;
                return holder != null && holder.IsChildOf(prefab.transform) ? "自己的 " + AnimationUtility.CalculateTransformPath(holder, prefab.transform) + value.GetType().Name
                    : AssetDatabase.GetAssetPath(value) + "#" + value.name;
            }
        }
    }

    static class SerializedObjectChange
    {
        public static void With(this SerializedObject data, System.Action<SerializedObject> change)
        {
            change(data);
            data.ApplyModifiedProperties();
        }
    }
}
