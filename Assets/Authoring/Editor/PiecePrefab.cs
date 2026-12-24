using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 棋子的预制体：照着数据组件自动搭好，再跟着增减。人只往格子里放图、动画和特效。
    /// <para>预制体就是唯一的一份，配的东西都存在里面。它是「沿用」的那个预制体的变体，只记不同的地方。</para>
    /// </summary>
    public static class PiecePrefab
    {
        /// <summary>全部棋子最底下的那一个：主图、描边、交换和下落的动画，还有没配图时的边框和名字。改它就一起改到。</summary>
        public const string Base = ArtFolder + "/Common/MovablePiece.prefab";
        const string ArtFolder = "Assets/HotUpdate/Art/Pieces", BodyName = "Body";

        static readonly Dictionary<Type, ComponentType> Views = TypeCache.GetTypesWithAttribute<ViewOfAttribute>().ToDictionary(part => part,
            part => GameComponents.All.Types.First(component => component.Type == ((ViewOfAttribute)Attribute.GetCustomAttribute(part, typeof(ViewOfAttribute))).Component));

        public static string PathOf(string id) => ArtFolder + "/" + id + "/" + id + ".prefab";

        // ---- 跟着数据组件增减 ----

        /// <summary>照着底板新建，带上这个棋子要的画面组件。已经有同名的预制体就直接用它。</summary>
        public static GameObject Create(string id, PieceAsset piece)
        {
            string path = PathOf(id);
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            if (!AssetDatabase.IsValidFolder(ArtFolder + "/" + id)) AssetDatabase.CreateFolder(ArtFolder, id);
            return InPreviewScene(scene =>
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Base), scene);
                foreach (var part in MissingParts(piece, instance)) instance.AddComponent(part);
                return PrefabUtility.SaveAsPrefabAsset(instance, path);
            });
        }

        /// <summary>这个画面组件表现的是哪个数据组件；不表现哪一个的就是 null。</summary>
        public static ComponentType ComponentOf(Type part) => Views.TryGetValue(part, out var component) ? component : null;

        /// <summary>棋子有这个数据组件，预制体上却没有对应的画面组件。</summary>
        public static List<Type> MissingParts(PieceAsset piece, GameObject prefab)
            => Views.Where(view => piece.Has(view.Value) && !prefab.TryGetComponent(view.Key, out _)).OrderBy(view => view.Value.Index).Select(view => view.Key).ToList();

        /// <summary>棋子有它要表现的数据组件，或者它不表现哪一个。</summary>
        public static bool IsUsed(PieceAsset piece, PieceViewPart part)
        {
            var component = ComponentOf(part.GetType());
            return component == null || piece.Has(component);
        }

        /// <summary>缺的补上；数据里没有了、又什么都没配过的去掉。配过东西的留着，由人决定。返回有没有改动。</summary>
        /// <param name="undoable">和刚才那次数据改动一起撤销。自己发现不一致时不能记，否则会挡在前面，让人一直撤销不下去。</param>
        public static bool Sync(PieceAsset piece, bool undoable)
        {
            var prefab = piece.Prefab;
            if (prefab == null || piece.HasBrokenCards || !prefab.TryGetComponent<PieceView>(out _)) return false;
            var missing = MissingParts(piece, prefab);
            var spare = prefab.GetComponents<PieceViewPart>()
                .Where(part => !IsUsed(piece, part) && SourceOf(part) == null && !IsConfigured(part) && WhoElseNeeds(piece, part).Count == 0).ToList();
            foreach (var part in missing)
                if (undoable) Undo.AddComponent(prefab, part);
                else prefab.AddComponent(part);
            foreach (var part in spare)
                if (undoable) Undo.DestroyObjectImmediate(part);
                else Object.DestroyImmediate(part, true);
            bool changed = missing.Count + spare.Count > 0;
            if (changed) EditorUtility.SetDirty(prefab);
            return changed;
        }

        /// <summary>和它用同一个预制体，或者沿用它的棋子里，还有谁要这个画面组件。</summary>
        public static List<PieceAsset> WhoElseNeeds(PieceAsset piece, PieceViewPart part)
        {
            var component = ComponentOf(part.GetType());
            return PieceLibrary.All().Where(other => other != piece && other.Prefab != null && other.Has(component) && Follows(other.Prefab, part.gameObject)).ToList();
        }

        /// <summary>在这个预制体上配过东西，和沿用来的不一样；不是沿用来的，就是和刚加上时不一样。</summary>
        public static bool IsConfigured(PieceViewPart part)
        {
            var source = SourceOf(part);
            if (source != null) return AnyDifferent(part, source);
            return WithDefault(part.GetType(), fresh => AnyDifferent(part, fresh));

            // 颜色那几格填过又清空，长度会变，不算配过。
            static bool AnyDifferent(Object own, Object other) => Differences(own, other).Any(at => !at.EndsWith(".Array.size", StringComparison.Ordinal));
        }

        /// <summary>去掉它在这个预制体上配的东西：自己加的就整个移除，沿用来的就变回沿用的样子。</summary>
        public static void Remove(PieceViewPart part)
        {
            if (SourceOf(part) == null) Undo.DestroyObjectImmediate(part);
            else PrefabUtility.RevertObjectOverride(part, InteractionMode.UserAction);
        }

        // ---- 本体动画 ----

        /// <summary>本体动画用的是哪个特效；没有就是 null。</summary>
        public static GameObject BodyOf(GameObject prefab)
        {
            var body = BodyIn(prefab);
            if (body == null) return null;
            var asset = body.gameObject;
            while (asset != null && asset.transform.parent != null) asset = SourceOf(asset);   // 沿用来的，要一级一级往上找
            return asset;
        }

        static Transform BodyIn(GameObject root) => root.GetComponent<PieceView>().Main.transform.Find(BodyName);

        /// <summary>这个特效为什么不能当本体动画；能就是 null。</summary>
        public static string ProblemWithBody(GameObject body)
        {
            if (!PrefabUtility.IsPartOfPrefabAsset(body) || body.transform.parent != null) return "要选一个预制体";
            return body.GetComponentInChildren<PieceView>(true) != null ? "这是棋子的预制体，不是特效" : null;
        }

        /// <summary>换掉会动的本体，空着就是去掉。「平常」先用特效自己的动画，别的动画要重新选，因为换了东西就对不上了。马上存盘，不能撤销。</summary>
        public static void SetBody(GameObject prefab, GameObject body)
        {
            if (BodyOf(prefab) == body) return;
            AssetDatabase.SaveAssetIfDirty(prefab);   // 下面从硬盘上读，先把没存的改动存下来
            using var edit = new PrefabUtility.EditPrefabContentsScope(AssetDatabase.GetAssetPath(prefab));
            PutBody(edit.prefabContentsRoot, body);
        }

        static void PutBody(GameObject root, GameObject body)
        {
            var old = BodyIn(root);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            bool had = root.TryGetComponent(out BodyView part);
            if (body == null)
            {
                if (had) Object.DestroyImmediate(part);
                return;
            }
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(body, root.GetComponent<PieceView>().Main.transform);
            placed.name = BodyName;
            placed.transform.localPosition = Vector3.zero;
            var player = placed.GetComponentInChildren<FxClipPlayer>(true);
            if (player == null) player = placed.AddComponent<FxClipPlayer>();
            if (!had) part = root.AddComponent<BodyView>();
            var data = new SerializedObject(part);
            data.FindProperty("player").objectReferenceValue = player;
            data.FindProperty("rest").objectReferenceValue = player.Clip;
            data.FindProperty("made").objectReferenceValue = data.FindProperty("land").objectReferenceValue = null;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---- 外观沿用 ----

        /// <summary>沿用的是哪个预制体；自成一个的就是 null。</summary>
        public static GameObject ParentOf(GameObject prefab) => SourceOf(prefab);

        /// <summary>给人看的名字：底板，或者用它的那个棋子。</summary>
        public static string NameOf(GameObject prefab)
        {
            if (AssetDatabase.GetAssetPath(prefab) == Base) return "底板";
            var piece = PieceLibrary.All().FirstOrDefault(one => one.Prefab == prefab);
            return piece == null ? prefab.name : PieceList.TitleOf(piece);
        }

        /// <summary>可以改成沿用哪些：底板，和别的棋子。沿用它自己的不行，会绕成一圈。</summary>
        public static List<GameObject> ParentChoices(GameObject prefab)
            => PieceLibrary.All().Select(piece => piece.Prefab).Where(other => other != null && other.TryGetComponent<PieceView>(out _) && !Follows(other, prefab))
                .Prepend(AssetDatabase.LoadAssetAtPath<GameObject>(Base)).Distinct().ToList();

        /// <summary><paramref name="prefab"/> 就是它，或者直接、间接沿用它。</summary>
        public static bool Follows(GameObject prefab, GameObject other)
        {
            for (; prefab != null; prefab = SourceOf(prefab)) if (prefab == other) return true;
            return false;
        }

        /// <summary>改了沿用谁就要重搭。为什么不能重搭；能就是 null。</summary>
        public static string ProblemWithRebuilding(GameObject prefab)
        {
            foreach (var one in Family(prefab))
            {
                var added = one.GetComponentsInChildren<Transform>(true).FirstOrDefault(at => at != one.transform && SourceOf(at) == null);
                if (added != null) return NameOf(one) + "的预制体里手动加过「" + added.name + "」，换了会丢掉。先在预制体里去掉它";
                var removed = PrefabUtility.GetRemovedGameObjects(one).Select(gone => gone.assetGameObject.name).Where(name => name != BodyName)
                    .Concat(PrefabUtility.GetRemovedComponents(one).Where(gone => !(gone.assetComponent is BodyView)).Select(gone => gone.assetComponent.GetType().Name)).FirstOrDefault();
                if (removed != null) return NameOf(one) + "的预制体里手动删过「" + removed + "」，换了会回来。先在预制体里还原它";
            }
            return null;
        }

        /// <summary>
        /// 改成沿用 <paramref name="parent"/>：自己配过的都留着，其余的变成它的样子。马上存盘，不能撤销，可以再改回来。
        /// <para>Unity 不让变体直接换来源，所以照着新的重搭一个，存回原来的位置；沿用它的也跟着重搭，否则它们改过的地方会对不上。</para>
        /// </summary>
        public static void SetParent(GameObject prefab, GameObject parent)
        {
            string problem = Follows(parent, prefab) ? NameOf(parent) + "沿用的就是它" : ProblemWithRebuilding(prefab);
            if (problem != null) throw new ArgumentException(problem);
            var family = Family(prefab);
            foreach (var one in family) AssetDatabase.SaveAssetIfDirty(one);
            var users = PieceLibrary.All().Where(piece => piece.Prefab != null && family.Contains(piece.Prefab)).OrderBy(piece => family.IndexOf(piece.Prefab))
                .Select(piece => (piece, AssetDatabase.GetAssetPath(piece.Prefab))).ToList();
            string parentPath = AssetDatabase.GetAssetPath(parent);
            InPreviewScene(scene =>
            {
                // 先把每一个自己配过的都记下来，再从上往下一个一个存。
                var records = family.Select(one => new Record(one, scene)).ToList();
                foreach (var record in records) record.Rebuild(record == records[0] ? parentPath : record.ParentPath, scene);
                return 0;
            });
            foreach (var (piece, path) in users)
            {
                var now = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (piece.Prefab != now)   // 重搭以后，预制体里面的编号会变，要重新指一次
                {
                    SetPrefab(piece, now);
                    AssetDatabase.SaveAssetIfDirty(piece);
                }
                if (Sync(piece, undoable: false)) AssetDatabase.SaveAssetIfDirty(now);   // 原来靠沿用才有的，现在要自己带上
            }
        }

        /// <summary>它和全部沿用它的，上一级的在前。</summary>
        static List<GameObject> Family(GameObject prefab)
            => AssetDatabase.FindAssets("t:Prefab", new[] { ArtFolder }).Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(one => Follows(one, prefab)).OrderBy(Depth).ToList();

        static int Depth(GameObject prefab)
        {
            int depth = 0;
            for (; prefab != null; prefab = SourceOf(prefab)) depth++;
            return depth;
        }

        /// <summary>一个预制体自己配过的地方，和当时的样子。</summary>
        sealed class Record
        {
            readonly string path;
            readonly GameObject copy;   // 和谁都没有关系的一份，值从这里抄
            readonly List<(string At, Type Type, int Index, List<string> Values)> own = new List<(string, Type, int, List<string>)>();
            readonly GameObject body;
            readonly bool ownBody;   // 本体是自己换的，或者自己去掉的

            public Record(GameObject prefab, Scene scene)
            {
                path = AssetDatabase.GetAssetPath(prefab);
                ParentPath = AssetDatabase.GetAssetPath(ParentOf(prefab));
                body = BodyOf(prefab);
                ownBody = body == null ? BodyOf(ParentOf(prefab)) != null : SourceOf(BodyIn(prefab).gameObject) == body;
                foreach (var (at, values) in OwnValues(prefab))
                {
                    var (name, index) = AddressOf(at, prefab.transform);
                    own.Add((name, at.GetType(), index, values));
                }
                copy = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            public string ParentPath { get; }

            public void Rebuild(string parentPath, Scene scene)
            {
                var made = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(parentPath), scene);
                if (ownBody && BodyOf(made) != body) PutBody(made, body);
                bool sameBody = BodyOf(made) == body;
                string bodyPath = AnimationUtility.CalculateTransformPath(copy.GetComponent<PieceView>().Main.transform, copy.transform) + "/" + BodyName;
                foreach (var (at, type, index, values) in own)
                {
                    // 换了一个本体，给原来那个配的就用不上了。
                    if (!sameBody && (type == typeof(BodyView) || (at + "/").StartsWith(bodyPath + "/", StringComparison.Ordinal))) continue;
                    var to = Find(made, at, type, index, add: true);
                    if (to != null) Apply(Find(copy, at, type, index, add: false), to, values, made);
                }
                PrefabUtility.SaveAsPrefabAsset(made, path);
                Object.DestroyImmediate(made);
            }

            void Apply(Object from, Object to, List<string> values, GameObject made)
            {
                var source = new SerializedObject(from);
                var target = new SerializedObject(to);
                foreach (string value in values)
                {
                    var read = source.FindProperty(value);
                    var write = target.FindProperty(value);
                    if (read == null || write == null) continue;
                    if (read.propertyType == SerializedPropertyType.ArraySize) write.intValue = read.intValue;
                    else if (read.propertyType == SerializedPropertyType.ObjectReference) write.objectReferenceValue = Matching(read.objectReferenceValue, made);
                    else target.CopyFromSerializedProperty(read);
                }
                target.ApplyModifiedPropertiesWithoutUndo();
            }

            /// <summary>指着自己里面的，换成指着新的那一个里面的。</summary>
            Object Matching(Object value, GameObject made)
            {
                var holder = value is Component component ? component.gameObject : value as GameObject;
                if (holder == null || !holder.transform.IsChildOf(copy.transform)) return value;
                var (at, index) = AddressOf(value, copy.transform);
                return Find(made, at, value.GetType(), index, add: false);
            }

            static (string At, int Index) AddressOf(Object at, Transform root)
            {
                if (at is GameObject holder) return (AnimationUtility.CalculateTransformPath(holder.transform, root), 0);
                var component = (Component)at;
                return (AnimationUtility.CalculateTransformPath(component.transform, root), Array.IndexOf(component.GetComponents(at.GetType()), component));
            }

            static Object Find(GameObject root, string at, Type type, int index, bool add)
            {
                var place = at.Length == 0 ? root.transform : root.transform.Find(at);
                if (place == null) return null;
                if (type == typeof(GameObject)) return place.gameObject;
                var found = place.GetComponents(type);
                return index < found.Length ? found[index] : add ? place.gameObject.AddComponent(type) : null;
            }
        }

        // ---- 和沿用的比 ----

        /// <summary>还是刚建好的样子，什么也没有配过。</summary>
        public static bool IsBlank(GameObject prefab)
            => AssetDatabase.GetAssetPath(ParentOf(prefab)) == Base && BodyIn(prefab) == null && ProblemWithRebuilding(prefab) == null && !OwnValues(prefab).Any();

        /// <summary>这个预制体自己配过的地方，沿用来的不算。</summary>
        static IEnumerable<(Object At, List<string> Values)> OwnValues(GameObject prefab)
        {
            foreach (var place in prefab.GetComponentsInChildren<Transform>(true))
            {
                if (SourceOf(place.gameObject) is GameObject source && source != null && Values(place.gameObject, source) is var holder && holder.Count > 0) yield return (place.gameObject, holder);
                foreach (var component in place.GetComponents<Component>())
                {
                    if (component == null) continue;   // 脚本丢了的
                    var from = SourceOf(component);
                    var values = from != null ? Values(component, from) : WithDefault(component.GetType(), fresh => Values(component, fresh));
                    if (values.Count > 0) yield return (component, values);
                }
            }

            static List<string> Values(Object own, Object other) => Differences(own, other).ToList();
        }

        // 谁是谁的上级、属于哪个预制体，这些不是配置。名字跟着文件走。
        static readonly HashSet<string> NotValues = new HashSet<string>
        {
            "m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "m_GameObject", "m_Component", "m_Father", "m_Children", "m_RootOrder",
            "m_LocalEulerAnglesHint", "m_Script", "m_Name", "m_EditorHideFlags", "m_EditorClassIdentifier",
        };

        /// <summary><paramref name="own"/> 的哪些值和 <paramref name="other"/> 不一样。指着自己里面同一个东西的算一样。</summary>
        static IEnumerable<string> Differences(Object own, Object other)
        {
            var value = new SerializedObject(own).GetIterator();
            var others = new SerializedObject(other);
            bool enter = true;
            while (value.Next(enter))
            {
                enter = false;
                if (value.depth == 0 && NotValues.Contains(value.name)) continue;
                if (value.propertyType == SerializedPropertyType.Generic) { enter = true; continue; }
                var match = others.FindProperty(value.propertyPath);
                bool same = value.propertyType == SerializedPropertyType.ObjectReference
                    ? Same(value.objectReferenceValue, match?.objectReferenceValue)
                    : match != null && SerializedProperty.DataEquals(value, match);
                if (!same) yield return value.propertyPath;
            }

            static bool Same(Object a, Object b)
            {
                if (a == b) return true;
                return a != null && b != null && SourceOf(a) == b;
            }
        }

        static T WithDefault<T>(Type component, Func<Component, T> use)
        {
            var holder = new GameObject("Default") { hideFlags = HideFlags.HideAndDontSave };
            try { return use(holder.AddComponent(component)); }
            finally { Object.DestroyImmediate(holder); }
        }

        // ---- 杂项 ----

        public static void SetPrefab(PieceAsset piece, GameObject prefab)
        {
            var data = new SerializedObject(piece);
            data.FindProperty("prefab").objectReferenceValue = prefab;
            data.ApplyModifiedProperties();
        }

        static T SourceOf<T>(T own) where T : Object => PrefabUtility.GetCorrespondingObjectFromSource(own);

        /// <summary>借一个看不见的场景来搭，不碰正打开的。</summary>
        static T InPreviewScene<T>(Func<Scene, T> work)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try { return work(scene); }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
