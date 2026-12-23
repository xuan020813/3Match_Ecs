using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Match3.Authoring.Editor
{
    enum PreviewMoment
    {
        [Label("交换")] Swap,
        [Label("换不动")] Blocked,
        [Label("下落")] Fall,
        [Label("死亡")] Die,
    }

    enum PreviewDirection
    {
        [Label("向右")] Right,
        [Label("向左")] Left,
        [Label("向上")] Up,
        [Label("向下")] Down,
    }

    /// <summary>
    /// 预览的舞台：三乘三格，用预制体真的演一遍选中的时刻。移动、动画、特效走的都是游戏里的
    /// <see cref="PieceView"/>、<see cref="FxPool"/>、<see cref="Tweens"/>，这里只负责按顺序喊开始，并代替运行时的时钟。
    /// </summary>
    sealed class PreviewStage : IDisposable
    {
        /// <summary>时间轴上的一条：什么东西，从什么时候开始，持续多久。</summary>
        public sealed class Span
        {
            public string Label;
            public float Start, Seconds;
            internal PieceView Animated;   // 是动画时，正在演它的棋子
        }

        const string CellPrefab = "Assets/Client/Cell.prefab";
        const float FrameSeconds = 1f / 60f, LongestSeconds = 20f;

        readonly PreviewRenderUtility view = new PreviewRenderUtility();
        readonly Transform root;
        readonly PieceDef piece;
        readonly BoardTiming timing;
        readonly PreviewMoment moment;
        readonly Vector3 direction;
        readonly Colors color, otherColor;
        readonly PieceView main, other;   // other：交换时是对面的，死亡时是上面的
        readonly FxPool fx;
        readonly EditorFxClock clock = new EditorFxClock();
        readonly Tweens tweens = new Tweens();
        readonly List<(float At, Action Do)> cues = new List<(float, Action)>();
        readonly List<Span> spans = new List<Span>();
        bool measuring;

        public PreviewStage(PieceView prefab, PieceDef piece, BoardTiming timing, PreviewMoment moment, PreviewDirection direction, Colors color, Colors otherColor)
        {
            this.piece = piece;
            this.timing = timing;
            this.moment = moment;
            this.direction = direction switch
            {
                PreviewDirection.Left => Vector3.left,
                PreviewDirection.Up => Vector3.up,
                PreviewDirection.Down => Vector3.down,
                _ => Vector3.right,
            };
            this.color = color;
            this.otherColor = otherColor;

            var stage = new GameObject("Stage") { hideFlags = HideFlags.HideAndDontSave };
            view.AddSingleGO(stage);
            root = stage.transform;
            BuildCells();
            main = Create(prefab);
            other = Create(prefab);
            fx = new FxPool(root);
            SetUpCamera();

            measuring = true;   // 先不画，从头演到尾，量出每一段多长
            Restart();
            while (!Idle && Time < LongestSeconds) Advance(FrameSeconds);
            measuring = false;
            Length = spans.Select(span => span.Start + span.Seconds).Append(Held).Append(FrameSeconds).Max();
            Restart();
        }

        public float Time { get; private set; }
        public float Length { get; }
        public IReadOnlyList<Span> Spans => spans;

        /// <summary>这个时刻里格子被占用多久；和占用无关的时刻是 0。</summary>
        public float Held => moment == PreviewMoment.Die ? main.HoldSeconds : 0f;

        bool Idle => cues.Count == 0 && !tweens.Busy && !fx.Active.Any();

        public void Dispose()
        {
            Object.DestroyImmediate(root.gameObject);
            view.Cleanup();
        }

        /// <summary>跳到某一刻。往回跳就从头重演，所以同一刻看到的总是一样。</summary>
        public void Seek(float time)
        {
            if (time < Time) Restart();
            while (Time < time) Advance(Mathf.Min(FrameSeconds, time - Time));
        }

        public void Draw(Rect rect)
        {
            view.BeginPreview(rect, GUIStyle.none);
            view.Render(allowScriptableRenderPipeline: true, updatefov: false);
            view.EndAndDrawPreview(rect);
        }

        void Restart()
        {
            Time = 0f;
            tweens.Clear();
            fx.Stop();
            clock.Clear();
            cues.Clear();
            Put(main, color, Vector3.zero);
            other.gameObject.SetActive(false);
            Script();
            RunCues();
            if (!measuring) clock.Advance(fx, 0f);
        }

        /// <summary>和棋盘播放事件时的顺序一致。</summary>
        void Script()
        {
            switch (moment)
            {
                case PreviewMoment.Swap:
                    Put(other, otherColor, direction);
                    cues.Add((0f, () =>
                    {
                        Move("移动", main, direction, timing.Swap);
                        tweens.Move(other.transform, Vector3.zero, timing.Swap);
                        Do("交换", main, () => main.PlaySwap(direction));
                        other.PlaySwap(-direction);
                    }));
                    break;
                case PreviewMoment.Blocked:
                    cues.Add((0f, () => Do("换不动", main, () => main.PlayBlocked(direction))));
                    break;
                case PreviewMoment.Fall:
                    main.transform.localPosition = Vector3.up;
                    cues.Add((0f, () => Fall(main, Vector3.down)));
                    break;
                case PreviewMoment.Die:
                    Put(other, otherColor, Vector3.up);
                    cues.Add((0f, () =>
                    {
                        bool played = false;
                        Do("死亡", main, () => played = main.PlayRemove(fx));
                        if (played) main.gameObject.SetActive(false);
                        else
                        {
                            Add("缩小", timing.Shrink);
                            tweens.Shrink(main.transform, timing.Shrink, shrunk => shrunk.gameObject.SetActive(false));
                        }
                    }));
                    cues.Add((main.HoldSeconds, () => Fall(other, Vector3.zero)));
                    break;
            }
        }

        void Fall(PieceView faller, Vector3 to)
        {
            Move("落下", faller, to, timing.Fall(faller.transform.localPosition.y - to.y), speedUp: true, _ => Do("落地", faller, faller.PlayLand));
            Do("下落", faller, faller.PlayDrop);
        }

        void Move(string label, PieceView mover, Vector3 to, float seconds, bool speedUp = false, Action<Transform> done = null)
        {
            Add(label, seconds);
            tweens.Move(mover.transform, to, seconds, speedUp, done);
        }

        /// <summary>让棋子做一件事，并看看它因此播了什么动画、放了什么特效。</summary>
        void Do(string label, PieceView actor, Action action)
        {
            if (!measuring) { action(); return; }
            var before = new HashSet<GameObject>(fx.Active.Select(item => item.Instance));
            action();
            var playing = Playing(actor);
            if (playing != null)
            {
                foreach (var cut in spans.Where(span => span.Animated == actor)) cut.Seconds = Mathf.Min(cut.Seconds, Time - cut.Start);   // 新的动画打断上一个
                spans.Add(new Span { Label = label + "动画", Start = Time, Seconds = playing.length / playing.speed, Animated = actor });
            }
            foreach (var (instance, seconds) in fx.Active)
                if (!before.Contains(instance)) Add(label + "特效", seconds);
        }

        void Add(string label, float seconds)
        {
            if (measuring) spans.Add(new Span { Label = label, Start = Time, Seconds = seconds });
        }

        void Advance(float seconds)
        {
            Time += seconds;
            tweens.Advance(seconds);
            RunCues();
            fx.Advance(seconds);
            if (measuring) return;
            Animate(main, seconds);
            Animate(other, seconds);
            clock.Advance(fx, seconds);
        }

        void RunCues()
        {
            for (int i = 0; i < cues.Count;)
            {
                if (cues[i].At > Time) { i++; continue; }
                var cue = cues[i];
                cues.RemoveAt(i);
                cue.Do();
            }
        }

        static AnimationState Playing(PieceView actor)
        {
            var player = actor.GetComponentInChildren<Animation>();
            return player == null ? null : player.Cast<AnimationState>().FirstOrDefault(state => state.enabled);
        }

        static void Animate(PieceView actor, float seconds)
        {
            var state = Playing(actor);
            if (state == null) return;
            state.time += seconds * state.speed;
            bool finished = state.wrapMode != WrapMode.Loop && state.wrapMode != WrapMode.PingPong && state.time >= state.length;
            if (finished) state.time = state.length;
            actor.GetComponentInChildren<Animation>().Sample();
            if (finished) state.enabled = false;
        }

        PieceView Create(PieceView prefab)
        {
            var instance = Object.Instantiate(prefab, root);
            instance.Prepare();
            return instance;
        }

        void Put(PieceView actor, Colors look, Vector3 position)
        {
            actor.gameObject.SetActive(true);
            actor.transform.localPosition = position;
            actor.transform.localScale = Vector3.one;
            actor.Show(piece, look);
        }

        void BuildCells()
        {
            var cell = AssetDatabase.LoadAssetAtPath<SpriteRenderer>(CellPrefab);
            if (cell == null) return;
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    var one = Object.Instantiate(cell, root);
                    one.transform.localPosition = new Vector3(x, y, 0f);
                    one.color = (x + y) % 2 == 0 ? new Color(0.20f, 0.27f, 0.42f) : new Color(0.23f, 0.31f, 0.47f);
                }
        }

        void SetUpCamera()
        {
            var camera = view.camera;
            camera.orthographic = true;
            camera.orthographicSize = 1.5f + (Mathf.Max(piece.Width, piece.Height) - 1) / 2f;
            camera.transform.SetPositionAndRotation(new Vector3((piece.Width - 1) / 2f, -(piece.Height - 1) / 2f, -10f), Quaternion.identity);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 50f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.13f, 0.20f);
        }
    }
}
