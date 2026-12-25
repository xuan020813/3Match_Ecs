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
    /// <summary>棋子右下角的一样东西：一个箭头，一张小图，或者几个字。</summary>
    readonly struct Badge
    {
        public Badge(string text, Directions facing = Directions.None, PieceDef inside = null, IReadOnlyList<Opening> settings = null) { Text = text; Facing = facing; Inside = inside; Settings = settings; }

        /// <summary>画成箭头、小图的，这里也有名字。</summary>
        public readonly string Text;
        public readonly Directions Facing;
        /// <summary>里面装着的那一颗，和它自己单独设的。</summary>
        public readonly PieceDef Inside;
        public readonly IReadOnlyList<Opening> Settings;
        public override string ToString() => Text;
    }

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
        readonly List<(SpriteRenderer Cell, Color Color)> tinted = new List<(SpriteRenderer, Color)>();   // 换过底色的格子，和原来的颜色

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
            HashSet<(int, int)> Undecided(Type type) => new HashSet<(int, int)>(level.Placements.Where(one => IsRandom(files.Pieces[one.Piece], type, one.Openings)).Select(one => (one.Piece, one.Cell)));
            HashSet<(int, int)> anyColor = Undecided(typeof(Colors)), anyCounts = Undecided(typeof(ColorCounts));
            level.Placements = level.Placements.Select(one => Settled(files, one)).ToArray();
            level.ExitCells = level.BirthCells = level.WaterCells = Array.Empty<int>();   // 标记换成格子的底色，不画游戏里的草地和箭头
            level.Groups = level.Groups.Where(group => group.Collects.Count > 0).ToArray();
            var state = Sandbox.Lay(new GameConfig(files.Pieces, files.Rules, level));
            board.Show(state, views);

            // 换了形状时，旧的那一份要到这一帧结束才没，新的在后面。
            var cells = board.transform.Cast<Transform>().Last(child => child.name == "Cells").gameObject;
            if (!layers.Marks.Hidden) Tint(cells.transform, draft);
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
                if (!inside && anyCounts.Contains((unit.Piece, unit.Cell))) view.PlayColorsLeft(null);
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
            foreach (var (cell, color) in tinted) if (cell != null) cell.color = color;
            raised.Clear();
            hidden.Clear();
            tinted.Clear();
            veil.gameObject.SetActive(false);
        }

        /// <summary>有标记的格子换底色，有好几种的用排在前面的那一种。</summary>
        void Tint(Transform cells, LevelDraft draft)
        {
            foreach (Transform child in cells)
            {
                var at = new Vector2Int(Mathf.RoundToInt(child.localPosition.x), Mathf.RoundToInt(-child.localPosition.y));
                if (!child.TryGetComponent(out SpriteRenderer cell) || !CellMarks.Tinted.Any(mark => draft.Has(mark, at))) continue;
                tinted.Add((cell, cell.color));
                cell.color = MarkLooks.CellOf(CellMarks.Tinted.First(mark => draft.Has(mark, at)));
            }
        }

        void Hide(GameObject one)
        {
            one.SetActive(false);
            hidden.Add(one);
        }

        /// <param name="order">大于 0，才在灰纱上面。</param>
        void Raise(GameObject one, int order)
        {
            foreach (var own in one.GetComponentsInChildren<SortingGroup>().Where(group => group.sortAtRoot)) Raise(own, true, order + 1);   // 挂在它上面的牌子，画在这一层全部棋子上面
            bool had = one.TryGetComponent(out SortingGroup group);
            Raise(had ? group : one.AddComponent<SortingGroup>(), had, order);
        }

        void Raise(SortingGroup group, bool had, int order)
        {
            raised.Add((group, group.sortingLayerID, group.sortingOrder, had && group.enabled));
            group.sortingLayerID = topLayer;
            group.sortingOrder = order;
            group.enabled = true;
        }

        // ---- 开局才随机的 ----

        /// <summary>这种棋子有好几种颜色（或者方向）可选，又没有单独设，要到开局才定。</summary>
        static bool IsRandom(PieceDef piece, Type type, IEnumerable<Opening> settings)
            => piece.Components.Values.Any(component => component.Type.Openings.Any(field => field.Type == type && IsRandom(component, field, settings)));

        static bool IsRandom(ComponentValue component, OpeningField field, IEnumerable<Opening> settings)
            => (IsPicked(component, field) || component.Boxed is ColorHit hit && hit.Kind == ColorHitKind.Fixed || component.Boxed is Container shell && shell.Random == YesNo.Yes)
                && PieceSettings.HasChoice(component, field) && settings.All(setting => setting.Field != field);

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
            view.PlayColorsLeft(IsRandom(piece, typeof(ColorCounts), settings) ? null : BoardPlayer.ColorsLeft(state.World, state.World.At(0)));
            if (IsRandom(piece, typeof(Colors), settings)) ShowRandomColor(view);
        }

        /// <summary>只摆了这一个的棋盘。</summary>
        static GameState Alone(LevelFiles files, PieceDef piece, IReadOnlyList<Opening> settings)
        {
            int index = files.IndexOf(piece);
            var size = LevelDraft.AreaOf(piece, Vector2Int.zero, settings).size;
            var level = new LevelDef { Width = size.x, Height = size.y, Moves = 1, Colors = Colors.None, Exists = Enumerable.Repeat(true, size.x * size.y).ToArray() };
            level.Placements = new[] { Settled(files, new Placement(index, 0, settings.ToArray())) };
            return Sandbox.Lay(new GameConfig(files.Pieces, files.Rules, level));
        }

        /// <summary>棋子右下角摆什么：朝哪边总是画出来；别的设过的写设成了什么；开局才随机，图上又看不出来的，写问号。组号和颜色次数另有地方画，见 <see cref="BoardNotes"/>；每回合藏几颗整盘都一样，不写。</summary>
        public List<Badge> BadgesOf(Placed one)
        {
            var badges = new List<Badge>();
            foreach (var component in one.Piece.Components.Values)
                foreach (var field in component.Type.Openings)
                {
                    object value = PieceSettings.Of(one.Settings, field);
                    if (field.Type == typeof(Directions))
                    {
                        var facing = PieceSettings.FacingOf(one.Piece, one.Settings);
                        badges.Add(new Badge(Labels.Of(field.Type).Find(label => label.Value == (int)facing).Name, facing));
                    }
                    else if (value == null)
                    {
                        if (IsRandom(component, field, one.Settings) && !(field.Type == typeof(Colors) && HasRandomColor(one.Piece))) badges.Add(new Badge("?"));
                    }
                    else if (value is PieceRef inside) badges.Add(new Badge(files.Pieces[inside.Index].Name, inside: files.Pieces[inside.Index], settings: one.Settings.Find(setting => setting.Field == field).Inner));
                    else if (value is YesNo has) { if (has == YesNo.Yes) badges.Add(new Badge("有")); }
                    else if (component.Type.Type != typeof(PieceGroup) && component.Type.Type != typeof(Hides) && !(value is ColorCounts))
                        badges.Add(new Badge(field.Type.IsEnum ? Labels.Of(field.Type).Find(label => label.Value == (int)value).Name : value.ToString()));
                }
            return badges;
        }

        bool HasRandomColor(PieceDef piece) => views[files.IndexOf(piece)].TryGetComponent(out LookView look) && look.Random != null;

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
