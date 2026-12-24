using System;
using System.IO;
using System.Linq;
using Match3.Client;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 外观预制体：给它一张图或一个特效，自动做成 <see cref="PieceLook"/>，都是同样的结构。
    /// 放在棋子自己的 <c>Look</c> 文件夹里；关卡编辑器才用的放在 <c>Editor</c> 里，不会打进包。
    /// </summary>
    public static class LookPrefab
    {
        /// <summary>空的外观，只有描边那一层。会动的本体从它变出来。</summary>
        public const string Base = PiecePrefab.ArtFolder + "/Common/Look.prefab";
        /// <summary>本体是一张图的外观。改它就一起改到全部只有一张图的。</summary>
        public const string PictureBase = PiecePrefab.ArtFolder + "/Common/PictureLook.prefab";
        const string BodyName = "Body";

        /// <summary>为什么不能做成外观；能就是 null。</summary>
        public static string ProblemWith(Object source)
        {
            if (source is Sprite || source is Texture2D) return SpriteOf(source) == null ? source.name + " 没有当成图片导入（Texture Type 要选 Sprite）" : null;
            if (!(source is GameObject effect) || !PrefabUtility.IsPartOfPrefabAsset(effect) || effect.transform.parent != null) return "要选一张图，或者一个预制体";
            return effect.GetComponentInChildren<PieceView>(true) != null ? "这是棋子的预制体，不是外观" : null;
        }

        /// <summary>给这个棋子新做一个，马上存盘。</summary>
        /// <param name="name">文件名，已经有了就在后面加数字。</param>
        /// <param name="editorOnly">只有关卡编辑器才用。</param>
        public static PieceLook Create(Object source, string id, string name, bool editorOnly = false)
        {
            string problem = ProblemWith(source);
            if (problem != null) throw new ArgumentException(problem);
            string parent = PiecePrefab.ArtFolder + "/" + id, folder = parent + (editorOnly ? "/Editor" : "/Look");
            Directory.CreateDirectory(folder);
            AssetDatabase.ImportAsset(folder);
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                bool picture = !(source is GameObject);
                var made = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(picture ? PictureBase : Base), scene);
                Put(made, source);
                return PrefabUtility.SaveAsPrefabAsset(made, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".prefab")).GetComponent<PieceLook>();
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        /// <summary>
        /// 换掉本体，描边留着。图换图的话动画也留着；其余的「平常」先用特效自己的动画，别的重新选，因为换了东西就对不上了。马上存盘，不能撤销。
        /// </summary>
        public static void SetBody(PieceLook look, Object source)
        {
            string problem = ProblemWith(source);
            if (problem != null) throw new ArgumentException(problem);
            AssetDatabase.SaveAssetIfDirty(look.gameObject);   // 下面从硬盘上读，先把没存的改动存下来
            using var edit = new PrefabUtility.EditPrefabContentsScope(AssetDatabase.GetAssetPath(look));
            Put(edit.prefabContentsRoot, source);
        }

        static void Put(GameObject root, Object source)
        {
            var old = root.transform.Find(BodyName);
            var sprite = SpriteOf(source);
            if (sprite != null && old != null && !PrefabUtility.IsAnyPrefabInstanceRoot(old.gameObject) && old.TryGetComponent(out SpriteRenderer picture))
            {
                picture.sprite = sprite;
                return;
            }
            if (old != null) Object.DestroyImmediate(old.gameObject);
            FxClipPlayer player = null;
            if (sprite != null)
            {
                var body = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PictureBase).transform.Find(BodyName).gameObject, root.transform);
                body.name = BodyName;
                body.GetComponent<SpriteRenderer>().sprite = sprite;
            }
            else
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab((GameObject)source, root.transform);
                body.name = BodyName;
                body.transform.localPosition = Vector3.zero;
                player = body.GetComponentInChildren<FxClipPlayer>(true);
            }
            var data = new SerializedObject(root.GetComponent<PieceLook>());
            data.FindProperty("player").objectReferenceValue = player;
            data.FindProperty("rest").objectReferenceValue = player == null ? null : player.Clip;
            data.FindProperty("made").objectReferenceValue = data.FindProperty("land").objectReferenceValue = null;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>本体原来不会动，要给它配动画：加上播放器。</summary>
        public static void AddPlayer(SerializedObject look)
        {
            var player = look.FindProperty("player");
            var body = ((PieceLook)look.targetObject).transform.Find(BodyName);
            if (player.objectReferenceValue != null || body == null) return;
            player.objectReferenceValue = body.TryGetComponent(out FxClipPlayer own) ? own : Undo.AddComponent<FxClipPlayer>(body.gameObject);
        }

        static Sprite SpriteOf(Object source)
            => source as Sprite ?? (source is Texture2D ? AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(source)).OfType<Sprite>().FirstOrDefault() : null);
    }
}
