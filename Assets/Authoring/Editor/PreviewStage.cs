using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 预览的舞台：一个小棋盘，规则是真的（<see cref="Sandbox"/>），画面也是真的（<see cref="BoardPlayer"/>）。
    /// 开始时只有本棋子，在最下面一行的中间；试道具时没有本棋子，棋盘是摆满的。这里负责重演手势、代替运行时的时钟，并记下时间轴。
    /// </summary>
    sealed class PreviewStage : IDisposable
    {
        const string CellPrefab = "Assets/Client/Cell.prefab";
        const float FrameSeconds = 1f / 60f, LongestSeconds = 20f;

        /// <summary>试道具的棋盘，字母是水果的颜色，* 是炸弹，| 是竖着的火箭。没有连成线的。</summary>
        static readonly string[] Filled = { "GB*PR", "BRYGK", "PYGRY", "RPBGR", "GRYP|" };
        /// <summary>哪几格盖着冰。</summary>
        static readonly int[] Iced = { 15, 16 };

        readonly PreviewRenderUtility view = new PreviewRenderUtility();
        readonly Transform root;
        readonly List<PieceAsset> pieces;
        readonly int focusKind;   // 试道具时是 −1
        readonly BoosterAsset booster;   // 正在试的道具，试棋子时是 null
        readonly BoardRunner asker;      // 只用来问道具会打到哪里
        readonly GameConfig config;
        readonly IReadOnlyCollection<string> keys;
        readonly BoardPlayer player;
        readonly EditorFxClock clock = new EditorFxClock();
        readonly ActTimer timer = new ActTimer();
        readonly Dictionary<PieceView, string> names = new Dictionary<PieceView, string>();   // 别的棋子怎么称呼

        IReadOnlyList<PreviewMove> before = Array.Empty<PreviewMove>();
        PreviewMove? last;
        PieceView focusView;
        Entity focus;
        int heldCell;
        bool recording;
        RecordedStep step;   // 用道具的这一步，没有用成就是 null
        bool freshFx;        // 道具的特效刚放出来，还没有哪一颗开始演

        /// <param name="keys">开局带着哪些 key。</param>
        /// <param name="alone">只有本棋子，没有别的棋子，也没有棋盘规则。</param>
        public PreviewStage(PieceAsset focus, int width, int height, BoardTiming timing, IReadOnlyCollection<string> keys = null, bool alone = false)
            : this(focus, null, width, height, timing, keys, alone) { }

        /// <summary>试道具：棋盘摆满，不补充。道具要已经配好，见 <see cref="BoosterEdits.ProblemsOf"/>。</summary>
        public PreviewStage(BoosterAsset booster, BoardTiming timing) : this(null, booster, Filled[0].Length, Filled.Length, timing, null, false) { }

        PreviewStage(PieceAsset focus, BoosterAsset booster, int width, int height, BoardTiming timing, IReadOnlyCollection<string> keys, bool alone)
        {
            Width = width;
            Height = height;
            this.keys = keys;
            this.booster = booster;
            pieces = alone ? new List<PieceAsset> { focus } : PieceLibrary.All().Where(piece => piece == focus || PieceExport.Problems(piece).Count == 0).ToList();
            focusKind = pieces.IndexOf(focus);
            var rules = alone ? null : RulesExport.Asset;   // 没存盘的改动也算
            config = new GameConfig(pieces.Select(piece => piece.ToDef(pieces)).ToList(),
                rules == null ? new BoardRules(new MatchRule[0]) : rules.ToRules(pieces, new List<string>()), new LevelDef
            {
                Id = "preview",
                Width = width,
                Height = height,
                Moves = int.MaxValue,
                Colors = Labels.Of(typeof(Colors)).Aggregate(Colors.None, (all, color) => all | (Colors)color.Value),
                Exists = Enumerable.Repeat(true, width * height).ToArray(),
                Placements = booster == null ? new Placement[0] : Fill().ToArray(),
            }, boosters: booster == null ? null : new[] { booster.ToDef(pieces) });

            var stage = new GameObject("Stage") { hideFlags = HideFlags.HideAndDontSave };
            view.AddSingleGO(stage);
            root = stage.transform;
            player = new BoardPlayer(root, AssetDatabase.LoadAssetAtPath<SpriteRenderer>(CellPrefab), AssetDatabase.LoadAssetAtPath<BoardGround>(GameAssets.Root + LevelAssets.GroundPlace),
                BoardPlayer.CellColor, BoardPlayer.CellColorAlternate, timing, pieces.Select(ViewOf).ToList(), preparedFx: 0);
            player.Acted += OnActed;
            if (booster != null)
            {
                asker = new BoardRunner();
                player.Boosters = new[] { booster };
                player.Planned += plan => step = new RecordedStep(plan);
            }
            SetUpCamera();
            Show(before, null);
        }

        public int Width { get; }
        public int Height { get; }
        public float Time { get; private set; }
        public PreviewTimeline Timeline { get; private set; }
        /// <summary>手势过后，本棋子还在不在棋盘上。</summary>
        public bool FocusAlive { get; private set; }
        /// <summary>棋盘放不放得下本棋子。</summary>
        public bool FocusFits => focusKind >= 0 && FocusCell >= 0;
        /// <summary>死亡以后，上面的棋子要等一会儿才能掉过来。铺在地上的不占位置，不用等。</summary>
        public bool FocusHolds => FocusDef.Layer != Layer.Ground;

        /// <summary>现在还被本棋子占着的格子，没有就是 −1。</summary>
        public int HeldCell => Timeline.DiedAt >= 0f && Time >= Timeline.DiedAt && Time < Timeline.DiedAt + Timeline.HoldSeconds ? heldCell : -1;

        /// <summary>本棋子现在在哪里，单位是格，从棋盘左上角算起。不在棋盘上就是 null。</summary>
        public Rect? FocusArea
        {
            get
            {
                if (focusView == null || !player.Pieces.Contains(focusView)) return null;
                var size = new Vector2(focusView.Size.Width, focusView.Size.Height);
                return new Rect(PlaceOf(focusView) - size / 2f, size);
            }
        }

        /// <summary>别的棋子现在的中心在哪里，单位同上。</summary>
        public IEnumerable<Vector2> Others => player.Pieces.Where(piece => piece != focusView).Select(PlaceOf);

        static Vector2 PlaceOf(PieceView piece) => new Vector2(piece.transform.localPosition.x + 0.5f, 0.5f - piece.transform.localPosition.y);

        PieceDef FocusDef => config.Pieces[focusKind];

        int FocusCell => FocusDef.Width > Width || FocusDef.Height > Height ? -1 : (Height - FocusDef.Height) * Width + (Width - FocusDef.Width) / 2;

        public void Dispose()
        {
            Object.DestroyImmediate(root.gameObject);
            view.Cleanup();
        }

        /// <summary>先做好 <paramref name="done"/> 里的，再演 <paramref name="gesture"/>。停在它刚要开始的时候。</summary>
        public void Show(IReadOnlyList<PreviewMove> done, PreviewMove? gesture)
        {
            before = done;
            last = gesture;
            Timeline = new PreviewTimeline();
            recording = true;   // 先不画，从头演到尾，把时间轴记下来
            Restart();
            while ((player.Busy || player.Fx.Active.Any()) && Time < LongestSeconds) Advance(FrameSeconds);
            if (step != null) RecordUse();
            recording = false;
            Restart();
        }

        /// <summary>跳到某一刻。往回跳就从头重演，所以同一刻看到的总是一样。</summary>
        public void Seek(float time)
        {
            if (time < Time) Restart();
            while (Time < time) Advance(Mathf.Min(FrameSeconds, time - Time));
        }

        public void Draw(Rect rect)
        {
            SortingGroup.UpdateAllSortingGroups();   // 刚跳到这一刻，不等 Unity 下一帧自己更新
            view.BeginPreview(rect, GUIStyle.none);
            view.Render(allowScriptableRenderPipeline: true, updatefov: false);
            view.EndAndDrawPreview(rect);
        }

        /// <summary>棋盘上只有这一个棋子时的样子，画成一张正方形的图。用完由调用的人销毁。</summary>
        public static Texture2D PictureOf(PieceAsset piece, int pixels)
        {
            var def = piece.ToDef();
            using var stage = new PreviewStage(piece, def.Width, def.Height, new BoardTiming(), alone: true);
            stage.view.camera.orthographicSize = Mathf.Max(def.Width, def.Height) / 2f;
            stage.view.BeginStaticPreview(new Rect(0f, 0f, pixels, pixels));
            stage.view.Render(allowScriptableRenderPipeline: true, updatefov: false);
            var picture = stage.view.EndStaticPreview();
            picture.hideFlags = HideFlags.HideAndDontSave;
            return picture;
        }

        /// <summary>做完这些以后的局面，用来判断下一个手势能不能做。和正在演的互不影响。</summary>
        public Sandbox Replay(IEnumerable<PreviewMove> moves) => Replay(moves, out _);

        /// <summary>这个棋子放在这里，最后会停在哪一格；放不下就是 −1。</summary>
        /// <param name="look">什么颜色、朝哪边；不给就是头一种。</param>
        public int LandingOf(IEnumerable<PreviewMove> moves, PieceAsset piece, int cell, Traits? look = null)
        {
            var sandbox = Replay(moves);
            int kind = pieces.IndexOf(piece);
            if (kind < 0) return -1;
            var traits = look ?? LooksOf(piece).FirstOrDefault();
            if (!sandbox.Fits(kind, cell, traits)) return -1;
            var events = sandbox.Place(kind, cell, traits);
            var placed = events.First(e => e.Kind == EventKind.Spawned).Entity;
            foreach (var e in events)
                if (e.Kind == EventKind.Fell && e.Entity == placed) cell = e.To;   // 可以分好几段掉
            return cell;
        }

        /// <summary>这个棋子可以是哪些样子：每种颜色配上每种方向、每个朝向。</summary>
        public List<Traits> LooksOf(PieceAsset piece) => LooksOf(config.Pieces[pieces.IndexOf(piece)]);

        static List<Traits> LooksOf(PieceDef def)
        {
            var colors = def.Components.TryGet(out PieceColor own) ? Each<Colors>((int)own.Options) : new List<Colors> { Colors.None };
            var axes = def.Components.TryGet(out PieceAxis ways) ? Each<Axes>((int)ways.Options) : new List<Axes> { Axes.None };
            var directions = def.Components.TryGet(out PieceDirection _) ? Each<Directions>(~0) : new List<Directions> { Directions.None };
            return (from color in colors from axis in axes from direction in directions select new Traits(color, axis, direction)).ToList();

            static List<T> Each<T>(int options) => Labels.Of(typeof(T)).Where(label => (options & label.Value) != 0).Select(label => (T)Enum.ToObject(typeof(T), label.Value)).ToList();
        }

        /// <summary>做完这些以后，道具用在这里会打到哪几格；用不了就是空的。</summary>
        public void Look(IEnumerable<PreviewMove> moves, in PreviewMove use, List<BoosterHit> hits) => asker.Look(Replay(moves).State, InputOf(use), hits);

        /// <summary>做完这些以后，拿着道具能不能选这一格。</summary>
        public bool CanPick(IEnumerable<PreviewMove> moves, int cell) => asker.CanPick(Replay(moves).State, booster.name, cell);

        PlayerInput InputOf(in PreviewMove use) => PlayerInput.Use(booster.name, use.Cell, use.To);

        /// <summary>照 <see cref="Filled"/> 摆。哪一种棋子没有了，或者还没配好，就空着。</summary>
        IEnumerable<Placement> Fill()
        {
            for (int cell = 0; cell < Width * Height; cell++)
            {
                char letter = Filled[cell / Width][cell % Width];
                if (letter == '*') { if (Has("bomb", out int bomb)) yield return new Placement(bomb, cell); }
                else if (letter == '|') { if (Has("rocket", out int rocket)) yield return Turned(rocket, cell, GameComponents.All.Get<PieceAxis>(), Axes.Vertical); }
                else if (Has("fruit", out int fruit)) yield return Turned(fruit, cell, GameComponents.All.Get<PieceColor>(), ColorOf(letter));
            }
            if (Has("ice", out int ice)) foreach (int cell in Iced) yield return new Placement(ice, cell);

            bool Has(string id, out int kind) => (kind = pieces.FindIndex(piece => piece.name == id)) >= 0;
        }

        /// <summary>摆一颗，颜色或方向定好；它没有这一种，就随它自己。</summary>
        Placement Turned(int kind, int cell, ComponentType component, object value)
        {
            var opening = new Opening(component.Openings[0], value);
            return pieces[kind].ToDef().Components.Allows(opening) ? new Placement(kind, cell, opening) : new Placement(kind, cell);
        }

        static Colors ColorOf(char letter) => letter switch
        {
            'R' => Colors.Red, 'G' => Colors.Green, 'B' => Colors.Blue, 'Y' => Colors.Yellow, 'P' => Colors.Purple, _ => Colors.Pink,
        };

        /// <summary>这一格最上面的棋子是哪一个，没有就是 null。</summary>
        public PieceAsset PieceAt(Sandbox sandbox, int cell)
        {
            var entity = sandbox.State.Board.TopOrGround(cell);
            return entity.IsNone ? null : pieces[sandbox.State.World.Get<Unit>(entity).Piece];
        }

        Sandbox Replay(IEnumerable<PreviewMove> moves, out Entity focused)
        {
            var sandbox = new Sandbox(config, keys);
            focused = Entity.None;
            if (FocusFits) Apply(sandbox, PreviewMove.Place(pieces[focusKind], FocusCell, default), ref focused);
            foreach (var move in moves) Apply(sandbox, move, ref focused);
            return sandbox;
        }

        /// <summary>本棋子没了以后，再放上来的第一个同种棋子就成为本棋子。</summary>
        Reject Apply(Sandbox sandbox, in PreviewMove move, ref Entity focused)
        {
            switch (move.Kind)
            {
                case PreviewMove.Kinds.Swap: return sandbox.Swap(move.Cell, move.To).Reject;
                case PreviewMove.Kinds.Destroy: return sandbox.Destroy(move.Cell).Reject;
                case PreviewMove.Kinds.Hit: return sandbox.Hit(move.Cell, move.Damage) ? Reject.None : Reject.NotClickable;
                case PreviewMove.Kinds.Use: return sandbox.Use(InputOf(move)).Reject;
                case PreviewMove.Kinds.Change:
                    return sandbox.Change(move.Cell, move.Traits) ? Reject.None : Reject.NoCell;
                default:
                    int kind = pieces.IndexOf(move.Piece);   // 可能已经删掉了
                    if (kind < 0) return Reject.NoCell;
                    var looks = LooksOf(config.Pieces[kind]);
                    var look = looks.Contains(move.Traits) ? move.Traits : looks.FirstOrDefault();
                    if (!sandbox.Fits(kind, move.Cell, look)) return Reject.NoCell;
                    bool adopt = kind == focusKind && !sandbox.State.World.IsAlive(focused);
                    var events = sandbox.Place(kind, move.Cell, look);
                    if (adopt) focused = events.First(e => e.Kind == EventKind.Spawned).Entity;
                    return Reject.None;
            }
        }

        void Restart()
        {
            Time = 0f;
            step = null;
            clock.Clear();
            var sandbox = Replay(before, out focus);
            player.Show(sandbox.State);
            timer.Clear();
            player.TryGetView(focus, out focusView);
            NameOthers(sandbox.State);
            if (last is PreviewMove move)
                if (move.Kind == PreviewMove.Kinds.Use) PlayUse(sandbox, move);
                else Play(sandbox, move);
            FocusAlive = sandbox.State.World.IsAlive(focus);
            if (!recording) clock.Advance(player.Fx, player.Seen, 0f);
        }

        /// <summary>让核心算出结果，再按结果播放，和 <see cref="PlayController.Submit"/> 一样。</summary>
        void Play(Sandbox sandbox, in PreviewMove move)
        {
            var board = sandbox.State.Board;
            Entity top = board.TopOrGround(move.Cell), ground = board.At(Layer.Ground, move.Cell);
            var (who, health, keeps) = Describe(sandbox.State, top);
            var under = Describe(sandbox.State, ground);
            var reject = Apply(sandbox, move, ref focus);
            var events = sandbox.State.Events;
            if (IsHurt(ground) && !IsHurt(top)) (who, health, keeps) = under;   // 上面的不吃，只打到了地面
            foreach (var e in events)
                if (e.Kind == EventKind.Died && e.Entity == focus) heldCell = e.To;
            Timeline.Title = TitleOf(move, who, health, keeps, reject);
            if (reject == Reject.None) player.Play(events);
            else if (reject == Reject.NoEffect) player.PlaySwapBack(move.Cell, move.To);
            else if (reject == Reject.NotSwappable) player.PlayBlocked(move.Cell, move.To);

            bool IsHurt(Entity entity) => events.Any(e => e.Kind == EventKind.Damaged && e.Entity == entity);
        }

        void PlayUse(Sandbox sandbox, in PreviewMove move)
        {
            freshFx = booster.Fx != null && move.Cell >= 0;
            if (Apply(sandbox, move, ref focus) == Reject.None) player.Play(sandbox.State.Events);
            Timeline.Title = step != null ? step.Title : booster.DisplayName + (booster.Pick == BoosterPick.Cell ? "：这一格用不了" : booster.Pick == BoosterPick.Pair ? "：这两格换不了" : "：现在用不了");
        }

        /// <summary>头一行是道具自己的特效，下面是它引起的。</summary>
        void RecordUse()
        {
            if (booster.Fx != null && last.Value.Cell >= 0) Timeline.AddOwn(booster.DisplayName + " 特效", 0f, player.Fx.SecondsOf(booster.Fx, 1f));
            Timeline.HitAt = booster.HitAt;
            Timeline.AddStep(step);
        }

        /// <param name="health">这一格的棋子原来有几点血，没有血量就是 0。</param>
        /// <param name="keeps">它挨了打不扣血。</param>
        string TitleOf(in PreviewMove move, string who, int health, bool keeps, Reject reject)
        {
            switch (move.Kind)
            {
                case PreviewMove.Kinds.Place: return reject == Reject.None ? "放下" + move.Piece.DisplayName : "放不下";
                case PreviewMove.Kinds.Destroy: return "点击" + who + (reject == Reject.None ? "" : "：没有血量，打不掉");
                case PreviewMove.Kinds.Hit:   // 打中了没死的，棋子上看不出来，所以血量写在这里
                    int damage = (int)move.Damage;
                    string kind = Labels.Of(typeof(DamageKinds)).First(label => label.Value == damage).Name;
                    return "点击" + who + "：" + (reject == Reject.None ? "受到 1 点" + kind + "伤害，" + (keeps ? "不扣血" : "血量 " + health + " → " + (health - 1))
                        : health > 0 ? "不吃" + kind + "伤害，没有反应" : "没有血量，没有反应");
                case PreviewMove.Kinds.Swap:
                    bool upright = move.To % Width == move.Cell % Width;
                    string way = upright ? (move.To > move.Cell ? "下" : "上") : move.To > move.Cell ? "右" : "左";
                    return who + "往" + way + "换" + (reject == Reject.NoEffect ? "：连不成线，换回来" : reject == Reject.NotSwappable ? "：换不动" : "");
                default: return "";
            }
        }

        void Advance(float seconds)
        {
            Time += seconds;
            timer.NextFrame(player);
            player.Advance(seconds);
            foreach (var piece in player.Seen) Animate(piece, seconds);
            if (!recording) clock.Advance(player.Fx, player.Seen, seconds);
        }

        void OnActed(PieceView piece, PieceAct act, float seconds)
        {
            if (act == PieceAct.Appear)
            {
                if (player.TryGetView(focus, out var focused) && focused == piece) focusView = piece;
                else names[piece] = "新放的棋子";
            }
            if (!recording) return;

            // 移动多久由棋盘告诉，动画和特效看它刚刚开始了什么。
            string name = Labels.Of(typeof(PieceAct)).First(label => label.Value == (int)act).Name;
            var (animation, effects) = timer.Read(player, piece);
            if (step != null)
            {
                if (freshFx && Time == 0f) effects.RemoveAt(0);   // 一放出来就敲到的，道具的特效也混在里面，它最先放，排在最前面
                freshFx = false;
                step.Play(player.OwnerOf(piece), act, Time, effects.Append(seconds).Append(animation).Max());
                return;
            }

            if (piece != focusView)
            {
                float longest = effects.Append(seconds).Append(animation).Max();
                if (longest > 0f) Timeline.AddOther(piece, names[piece], act == PieceAct.Struck ? MovingName(act) : name, Time, longest);
                return;
            }
            if (animation > 0f || act == PieceAct.Die) Timeline.CutOwnAnimation(Time);
            if (act == PieceAct.Shoot || act == PieceAct.Struck) animation = animation > 0f ? seconds : 0f;   // 循环着播，一直到射完
            if (seconds > 0f && act != PieceAct.Shoot) Timeline.AddOwn(MovingName(act), Time, seconds);
            if (animation > 0f) Timeline.AddOwn(name + "动画", Time, animation, animation: true);
            string effect = act == PieceAct.Ray ? name : (act == PieceAct.Die && FocusDef.Components.TryGet(out ColorBall _) ? "收尾" : name) + "特效";
            foreach (float left in effects) Timeline.AddOwn(effect, Time, left);
            if (act != PieceAct.Die) return;
            Timeline.DiedAt = Time;
            Timeline.HoldSeconds = FocusHolds ? piece.HoldSeconds : 0f;
        }

        static string MovingName(PieceAct act)
        {
            switch (act)
            {
                case PieceAct.Swap: return "移动";
                case PieceAct.Drop: return "落下";
                case PieceAct.Merge: return "滑去合成";
                case PieceAct.Struck: return "亮着等";
                case PieceAct.Release: return "放出来";
                case PieceAct.Move: return "搬动";
                case PieceAct.Shuffle: return "洗牌";
                default: return "缩小";
            }
        }

        /// <summary>别的棋子按手势开始前和本棋子的位置来称呼。</summary>
        void NameOthers(GameState state)
        {
            names.Clear();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (entity != focus && player.TryGetView(entity, out var piece)) names[piece] = state.World.Get<Unit>(entity).OnBoard ? NameOf(state, entity) : "里面的棋子";
            }
        }

        /// <summary>怎么称呼它，还有几点血，没有血量就是 0；挨了打扣不扣。</summary>
        (string Name, int Health, bool Keeps) Describe(GameState state, Entity entity)
        {
            if (entity.IsNone) return ("", 0, false);
            state.World.TryGet(entity, out Health health);
            return (entity == focus ? "本棋子" : NameOf(state, entity), health.Current, health.KeepsHealth == YesNo.Yes);
        }

        string NameOf(GameState state, Entity entity)
        {
            var board = state.Board;
            var unit = state.World.Get<Unit>(entity);
            int cell = unit.Cell;
            string what = unit.Layer == Layer.Ground ? "地面" : "棋子";
            if (!state.World.IsAlive(focus)) return "第" + (board.X(cell) + 1) + "列第" + (board.Y(cell) + 1) + "行";
            int from = state.World.Get<Unit>(focus).Cell, dx = board.X(cell) - board.X(from), dy = board.Y(cell) - board.Y(from);
            string x = dx < 0 ? "左" : dx > 0 ? "右" : "", y = dy < 0 ? "上" : dy > 0 ? "下" : "";
            if (Math.Abs(dx) > 1 || Math.Abs(dy) > 1) return (dx == 0 ? "" : x + Math.Abs(dx)) + (dy == 0 ? "" : y + Math.Abs(dy)) + "的" + what;
            return (dx == 0 && dy == 0 ? "同一格的" : dx == 0 ? y + "面的" : dy == 0 ? x + "边的" : x + y + "的") + what;
        }

        static void Animate(PieceView piece, float seconds)
        {
            foreach (var body in piece.GetComponentsInChildren<FxClipPlayer>()) body.Time += seconds * body.Speed;
            var state = ActTimer.Playing(piece);
            if (state == null) return;
            state.time += seconds * state.speed;
            bool finished = state.wrapMode != WrapMode.Loop && state.wrapMode != WrapMode.PingPong && state.time >= state.length;
            if (finished) state.time = state.length;
            piece.GetComponentInChildren<Animation>().Sample();
            if (finished) state.enabled = false;
        }

        static PieceView ViewOf(PieceAsset piece)
        {
            if (piece.Prefab != null && piece.Prefab.TryGetComponent(out PieceView own)) return own;
            return AssetDatabase.LoadAssetAtPath<GameObject>(GameAssets.Root + LevelAssets.Fallback).GetComponent<PieceView>();
        }

        void SetUpCamera()
        {
            var camera = view.camera;
            camera.orthographic = true;
            camera.orthographicSize = Height / 2f;
            camera.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 50f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.13f, 0.20f);
        }
    }
}
