using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 棋子的小图：把真的预制体摆在棋盘外面很远的地方，单独画一张，所以和棋盘上看到的一样，没有配图的也一样。
    /// 一次画一个，画好之前先空着。
    /// </summary>
    sealed class PieceIcons : IDisposable
    {
        const int Pixels = 128;
        static readonly Vector3 Stage = new Vector3(0f, 1000f, 0f);

        readonly LevelFiles files;
        readonly IReadOnlyList<PieceView> views;
        readonly Camera camera;
        readonly Dictionary<string, RenderTexture> made = new Dictionary<string, RenderTexture>();
        readonly Queue<(PieceDef Piece, IReadOnlyList<Opening> Settings, RenderTexture Into)> waiting = new Queue<(PieceDef, IReadOnlyList<Opening>, RenderTexture)>();

        /// <param name="views">每种棋子的预制体，和内容里的棋子一一对应。</param>
        public PieceIcons(LevelFiles files, IReadOnlyList<PieceView> views, Transform parent)
        {
            this.files = files;
            this.views = views;
            camera = new GameObject("Icon Camera").AddComponent<Camera>();
            camera.transform.SetParent(parent, false);
            camera.transform.position = Stage + Vector3.back * 10f;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = BoardPlayer.CellColor;
            camera.enabled = false;
        }

        public void Dispose()
        {
            foreach (var texture in made.Values)
            {
                texture.Release();
                Object.Destroy(texture);
            }
            made.Clear();
            waiting.Clear();
        }

        /// <summary>由场景里的组件当协程一直跑着。</summary>
        public IEnumerator Run()
        {
            while (true)
            {
                if (waiting.Count == 0) { yield return null; continue; }
                var (piece, settings, into) = waiting.Dequeue();
                var view = Object.Instantiate(views[files.IndexOf(piece)], camera.transform.parent);
                view.Prepare();
                BoardStage.Dress(view, files, piece, settings);
                view.transform.position = Stage - new Vector3((piece.Width - 1) / 2f, (1 - piece.Height) / 2f, 0f);   // 它自己的位置是左上角那一格
                camera.orthographicSize = Mathf.Max(piece.Width, piece.Height) / 2f;
                camera.targetTexture = into;
                camera.enabled = true;
                yield return null;
                yield return null;   // 有的本体要到下一帧才摆好
                camera.enabled = false;
                camera.targetTexture = null;
                Object.Destroy(view.gameObject);
            }
        }

        /// <param name="piece">null 是「随机」。</param>
        /// <param name="settings">单独设过的几项，设过颜色的就画成那个颜色。</param>
        public VisualElement Of(PieceDef piece, IReadOnlyList<Opening> settings, float size)
        {
            if (piece == null) return Glyph("?", size);
            string key = piece.Id + string.Concat(settings.Where(one => one.Field.Type.IsEnum).OrderBy(one => one.Field.Name).Select(one => "|" + one.Field.Name + one.Value));
            if (!made.TryGetValue(key, out var texture))
            {
                texture = new RenderTexture(Pixels, Pixels, 24) { name = key };
                texture.Create();
                made.Add(key, texture);
                waiting.Enqueue((piece, settings.ToArray(), texture));
            }
            var box = Box(size);
            box.style.backgroundImage = Background.FromRenderTexture(texture);
            return box;
        }

        public static VisualElement Glyph(string text, float size)
        {
            var box = Box(size);
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("icon-glyph");
            label.style.fontSize = Mathf.Round(size * 0.7f);
            box.Add(label);
            return box;
        }

        static VisualElement Box(float size)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("icon-box");
            box.style.width = box.style.height = size;
            return box;
        }
    }
}
