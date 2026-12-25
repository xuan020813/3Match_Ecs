using UnityEditor;
using UnityEditor.SceneManagement;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 菜单「Match3 → 关卡」：用关卡编辑器的场景进播放模式。正开着的场景不用关也不用先保存，退出播放以后还是它。
    /// <para>不重新载入脚本：那一步在 Unity 开久了以后要一分钟。所以这里用到的静态字段，退出时都要自己还原。</para>
    /// </summary>
    static class LevelEditorMenu
    {
        public const string ScenePath = "Assets/Scenes/LevelEditor.unity";
        const string Opening = "Match3.LevelEditor.Opening", Usual = Opening + ".Usual";

        [MenuItem("Match3/关卡", priority = 1)]
        static void Open()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            SessionState.SetBool(Opening, true);
            SessionState.SetInt(Usual, (int)EditorSettings.enterPlayModeOptions);
            EditorSettings.enterPlayModeOptions |= EnterPlayModeOptions.DisableDomainReload;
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
            EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)SessionState.GetInt(Usual, 0);
            SessionState.EraseBool(Opening);
        };
    }
}
