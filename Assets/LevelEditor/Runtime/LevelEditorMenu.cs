using UnityEditor;
using UnityEditor.SceneManagement;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 菜单「Match3 → 关卡」：用关卡编辑器的场景进播放模式。正开着的场景不用关也不用先保存，退出播放以后还是它。
    /// </summary>
    static class LevelEditorMenu
    {
        public const string ScenePath = "Assets/Scenes/LevelEditor.unity";
        const string Opening = "Match3.LevelEditor.Opening";

        [MenuItem("Match3/关卡", priority = 1)]
        static void Open()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            SessionState.SetBool(Opening, true);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Match3/关卡", validate = true)]
        static bool CanOpen() => !EditorApplication.isPlayingOrWillChangePlaymode;

        /// <summary>只管这一次，之后点播放按钮还是从开着的场景开始。</summary>
        [InitializeOnLoadMethod]
        static void PutBack() => EditorApplication.playModeStateChanged += change =>
        {
            if (!SessionState.GetBool(Opening, false) || change == PlayModeStateChange.ExitingEditMode) return;
            EditorSceneManager.playModeStartScene = null;
            SessionState.EraseBool(Opening);
        };
    }
}
