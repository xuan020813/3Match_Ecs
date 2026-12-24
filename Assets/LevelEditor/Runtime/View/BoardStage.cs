using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 编辑时的棋盘画面：照草稿把真的棋子摆出来，用的是游戏里那一个 <see cref="BoardView"/>。
    /// 再按层栏的状态改样子：藏着的不画，有置顶的层时，别的都在一层灰纱下面。
    /// </summary>
    sealed class BoardStage
    {
        readonly LevelFiles files;
        readonly BoardView board;
        readonly IReadOnlyList<PieceView> views;
        readonly SpriteRenderer veil;
        readonly int topLayer = SortingLayer.layers[SortingLayer.layers.Length - 1].id;
        readonly List<(SortingGroup Group, int Layer, int Order, bool Enabled)> raised = new List<(SortingGroup, int, int, bool)>();   // 提上来的，和原来画在哪里
        readonly List<GameObject> hidden = new List<GameObject>();

        public BoardStage(LevelFiles files, BoardView board, IReadOnlyList<PieceView> views)
        {
            this.files = files;
            this.board = board;
            this.views = views;
            veil = new GameObject("Veil").AddComponent<SpriteRenderer>();
            veil.transform.SetParent(board.transform.parent, false);
            var white = Texture2D.whiteTexture;
            veil.sprite = Sprite.Create(white, new Rect(0f, 0f, white.width, white.height), new Vector2(0.5f, 0.5f), white.width);
            veil.color = new Color(0.11f, 0.12f, 0.15f, 0.72f);
            veil.sortingLayerID = topLayer;
            veil.gameObject.SetActive(false);
        }

        public void Show(LevelDraft draft, EditorLayers layers)
        {
            Restore();
            var level = draft.ToDef();
            var anyColor = new HashSet<(int, int)>(level.Placements.Where(one => IsRandom(files.Pieces[one.Piece], typeof(Colors), one.Openings)).Select(one => (one.Piece, one.Cell)));
            level.Placements = level.Placements.Select(one => Settled(files, one)).ToArray();
            var state = Sandbox.Lay(new GameConfig(files.Pieces, files.Rules, level));
            board.Show(state, views);

            var cells = board.transform.Find("Cells").gameObject;
            if (layers.Cells.Hidden) Hide(cells);
            else if (layers.Focus == layers.Cells) Raise(cells, 1);
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                var piece = files.Pieces[unit.Piece];
                if (!board.TryGetView(entity, out var view)) continue;
                bool inside = !unit.OnBoard;   // 装在壳里，透过壳看得见的
                if (inside ? state.World.TryGet(entity, out PieceColor color) && color.Value == Colors.None : anyColor.Contains((unit.Piece, unit.Cell))) ShowRandomColor(view);
                if (!layers.Visible(piece)) { Hide(view.gameObject); continue; }
                if (layers.Focus != null && layers.InFocus(piece)) Raise(view.gameObject, 1 + (piece.Layer - Layer.Ground) * 2 - (inside ? 1 : 0));   // 一起置顶的，还是上面的盖着下面的
            }
            veil.gameObject.SetActive(layers.Focus != null);
            veil.transform.localScale = new Vector3(draft.Width, draft.Height, 1f);
        }

        /// <summary>改过的样子都还原。同一批棋子接着要拿去试玩，或者重新摆。</summary>
        public void Restore()
        {
            foreach (var (group, layer, order, enabled) in raised) (group.sortingLayerID, group.sortingOrder, group.enabled) = (layer, order, enabled);
            foreach (var one in hidden) one.SetActive(true);
            raised.Clear();
            hidden.Clear();
            veil.gameObject.SetActive(false);
        }

        void Hide(GameObject one)
        {
            one.SetActive(false);
            hidden.Add(one);
        }

        /// <param name="order">大于 0，才在灰纱上面。</param>
        void Raise(GameObject one, int order)
        {
            bool had = one.TryGetComponent(out SortingGroup group);
            if (!had) group = one.AddComponent<SortingGroup>();
            raised.Add((group, group.sortingLayerID, group.sortingOrder, had && group.enabled));
            group.sortingLayerID = topLayer;
            group.sortingOrder = order;
            group.enabled = true;
        }

        // ---- 开局才随机的 ----

        /// <summary>血量最多 1、只有一种颜色的，没有什么可选。颜色次数、装着哪种棋子还没有地方选，设好的原样留着。</summary>
        public static bool HasChoice(ComponentValue component, OpeningField field)
        {
            if (field.Type != typeof(int) && !field.Type.IsEnum) return false;
            if (!(field.LimitOf(component.Boxed) is object limit)) return true;
            int most = (int)limit;
            return field.Type == typeof(int) ? most > 1 : (most & (most - 1)) != 0;
        }

        /// <summary>这种棋子有好几种颜色（或者方向）可选，又没有单独设，要到开局才定。</summary>
        static bool IsRandom(PieceDef piece, Type type, IEnumerable<Opening> settings)
            => piece.Components.Values.Any(component => component.Type.Openings.Any(field => field.Type == type && IsRandom(component, field, settings)));

        static bool IsRandom(ComponentValue component, OpeningField field, IEnumerable<Opening> settings)
            => IsPicked(component, field) && HasChoice(component, field) && settings.All(setting => setting.Field != field);

        /// <summary>没有单独设，就从能选的里面抽一个的。没有写能选哪些的不抽，例如朝向，没设就是朝上。</summary>
        static bool IsPicked(ComponentValue component, OpeningField field) => field.Type.IsEnum && field.LimitOf(component.Boxed) != null;

        /// <summary>配了「随机颜色」的图就换上，没配的还是挑好的那种颜色。</summary>
        static void ShowRandomColor(PieceView view) { if (view.Look != null) view.Look.ShowRandom(); }

        /// <summary>没有图可以表示随机的，画面上总得选一种来画。按格子来选，这样改别处时它不会跟着变。</summary>
        static Placement Settled(LevelFiles files, Placement placement)
        {
            var openings = placement.Openings.ToList();
            foreach (var component in files.Pieces[placement.Piece].Components.Values)
                foreach (var field in component.Type.Openings)
                {
                    if (!IsPicked(component, field) || openings.Any(opening => opening.Field == field)) continue;
                    var options = Labels.Of(field.Type).Where(label => field.Allows(component.Boxed, label.Value)).ToList();
                    if (options.Count > 0) openings.Add(new Opening(field, options[(placement.Cell * 7 + placement.Cell / LevelDraft.MostWidth) % options.Count].Value));
                }
            return new Placement(placement.Piece, placement.Cell, openings.ToArray());
        }

        /// <summary>单独一个，照它单独设过的几项来画。</summary>
        public static void Dress(PieceView view, LevelFiles files, PieceDef piece, IReadOnlyList<Opening> settings)
        {
            var state = Alone(files, piece, settings);
            state.World.TryGet(state.World.At(0), out Health health);
            view.Show(piece, Traits.Of(state.World, state.World.At(0)), health.Current);
            if (IsRandom(piece, typeof(Colors), settings)) ShowRandomColor(view);
        }

        /// <summary>只摆了这一个的棋盘。</summary>
        static GameState Alone(LevelFiles files, PieceDef piece, IReadOnlyList<Opening> settings)
        {
            int index = files.IndexOf(piece);
            var level = new LevelDef { Width = piece.Width, Height = piece.Height, Moves = 1, Colors = Colors.None, Exists = Enumerable.Repeat(true, piece.Width * piece.Height).ToArray() };
            level.Placements = new[] { Settled(files, new Placement(index, 0, settings.ToArray())) };
            return Sandbox.Lay(new GameConfig(files.Pieces, files.Rules, level));
        }

        /// <summary>棋子右下角写什么：设过的写设成了什么；开局才随机，图上又看不出来的，写问号。</summary>
        public string BadgeOf(Placed one)
        {
            var texts = new List<string>();
            foreach (var component in one.Piece.Components.Values)
                foreach (var field in component.Type.Openings)
                {
                    int at = one.Settings.FindIndex(setting => setting.Field == field);
                    if (at >= 0) texts.Add(NameOf(one.Settings[at]));
                    else if (IsRandom(component, field, one.Settings) && !(field.Type == typeof(Colors) && HasRandomColor(one.Piece))) texts.Add("?");
                }
            return string.Join(" ", texts);
        }

        bool HasRandomColor(PieceDef piece) => views[files.IndexOf(piece)].TryGetComponent(out LookView look) && look.Random != null;

        string NameOf(Opening setting)
        {
            if (setting.Value is PieceRef inside) return files.Pieces[inside.Index].Name;
            if (setting.Value is ColorCounts counts) return string.Concat(LevelDraft.AllColors.Where(color => counts[(Colors)color.Value] > 0).Select(color => color.Name + counts[(Colors)color.Value]));
            return setting.Field.Type.IsEnum ? Labels.Of(setting.Field.Type).Find(label => label.Value == (int)setting.Value).Name : setting.Value.ToString();
        }

        /// <summary>单独设了些什么，写成一行：设得不一样，写出来就不一样。</summary>
        public static string KeyOf(IEnumerable<Opening> settings)
            => string.Concat(settings.OrderBy(one => one.Field.Name, StringComparer.Ordinal).Select(one => "|" + one.Field.Name + "=" + ValueOf(one)));

        static string ValueOf(Opening setting)
        {
            if (setting.Value is PieceRef inside) return inside.Index + "(" + KeyOf(setting.Inner) + ")";
            if (setting.Value is ColorCounts counts) return string.Join(",", LevelDraft.AllColors.Select(color => counts[(Colors)color.Value]));
            return setting.Value.ToString();
        }
    }
}
