using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Authoring;
using Match3.Ecs;
using UnityEditor;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>关卡编辑器自己的配置，左下角的「配置」会在检视面板里打开它。和关卡、和游戏都没有关系。</summary>
    sealed class LevelEditorSettings : ScriptableObject
    {
        [Serializable]
        sealed class CustomLayer
        {
            [Tooltip("层栏上的名字")] public string name = "";
            [Tooltip("层栏上的图形，一个字")] public string glyph = "◇";
            [Tooltip("哪些棋子算在这一层")] public List<PieceAsset> pieces = new List<PieceAsset>();
        }

        [Tooltip("自定义层：把几种棋子凑成一层，可以一起置顶、藏起来、锁住。最多 5 个，用 F6 到 F10")]
        [SerializeField] List<CustomLayer> layers = new List<CustomLayer>();

        /// <summary>每改一次就加一，编辑器看到变了就重画。</summary>
        public int Version { get; private set; }

        void OnValidate() => Version++;

        public IEnumerable<EditorLayer> Layers => layers.Where(layer => layer.name.Length > 0).Select(layer =>
        {
            var ids = new HashSet<string>(layer.pieces.Where(piece => piece != null).Select(piece => piece.name));
            return new EditorLayer("custom:" + layer.name, layer.name, layer.glyph, true, piece => piece != null && ids.Contains(piece.Id));
        });

        public void RemoveLayer(EditorLayer layer)
        {
            layers.RemoveAll(one => "custom:" + one.name == layer.Id);
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssetIfDirty(this);
            Version++;
        }
    }
}
