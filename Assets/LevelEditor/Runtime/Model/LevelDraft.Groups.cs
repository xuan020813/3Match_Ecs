using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>组号相同的，和几颗合用一个数的：改了一颗，别的跟着变。里面装着的也算。</summary>
    sealed partial class LevelDraft
    {
        /// <summary>要写得一样、关卡才读得进的几项：总数同一组合用，藏几颗同一种合用。</summary>
        static readonly OpeningField[] Shared = GameComponents.All.Types.Where(type => type.Type == typeof(Producer) || type.Type == typeof(Hides)).SelectMany(type => type.Openings).Where(field => field.Type == typeof(int)).ToArray();

        List<GroupGoal> groups = new List<GroupGoal>();

        /// <summary>有「棋子目标」的每一组要收集什么，还没有写的是空的。先后就是谁先拿。</summary>
        public IReadOnlyList<GroupGoal> Groups => groups;

        /// <summary>不和谁一组就是 0。</summary>
        public static int GroupOf(IEnumerable<Opening> settings) => settings.Where(one => one.Field.Component.Type == typeof(PieceGroup)).Select(one => (int)one.Value).FirstOrDefault();

        IEnumerable<(PieceDef Piece, IReadOnlyList<Opening> Settings)> Everyone => pieces.SelectMany(one => WithInside(one.Piece, one.Settings));

        IEnumerable<(PieceDef Piece, IReadOnlyList<Opening> Settings)> WithInside(PieceDef piece, IReadOnlyList<Opening> settings)
            => settings.Where(one => one.Value is PieceRef).SelectMany(one => WithInside(all[((PieceRef)one.Value).Index], one.Inner)).Prepend((piece, settings));

        // ---- 组号 ----

        /// <summary>已经用过的组号，从小到大。</summary>
        public List<int> UsedGroups => Everyone.Select(one => GroupOf(one.Settings)).Where(group => group != 0).Distinct().OrderBy(group => group).ToList();

        /// <summary>下一个没有用过的。</summary>
        public int NextGroup
        {
            get
            {
                var used = UsedGroups;
                return Enumerable.Range(1, used.Count + 1).First(group => !used.Contains(group));
            }
        }

        /// <summary>这一组的棋子盖住哪几格。</summary>
        public List<Vector2Int> CellsIn(int group)
        {
            var cells = new List<Vector2Int>();
            foreach (var one in pieces.Where(one => WithInside(one.Piece, one.Settings).Any(each => GroupOf(each.Settings) == group)))
                foreach (var cell in one.Area.allPositionsWithin) cells.Add(cell);
            return cells;
        }

        // ---- 收集 ----

        static bool Collects(PieceDef piece) => piece.Components.TryGet(out PieceGoal _);

        /// <summary>这一组里有「棋子目标」的，各有几颗。</summary>
        public List<(PieceDef Piece, int Count)> CollectorsIn(int group)
            => Everyone.Where(one => Collects(one.Piece) && GroupOf(one.Settings) == group).GroupBy(one => one.Piece).Select(kind => (kind.Key, kind.Count())).ToList();

        /// <summary>这一组能收集哪些：组里每一种都能收集的才行。</summary>
        public List<PieceDef> CollectableBy(int group)
            => CollectorsIn(group).Select(one => one.Piece.Components.TryGet(out PieceGoal goal) ? goal.Allowed.ToList() : new List<int>()).DefaultIfEmpty(new List<int>()).Aggregate((a, b) => a.Intersect(b).ToList()).Select(at => all[at]).ToList();

        /// <summary>没有这一组就是 null。</summary>
        public IReadOnlyList<Collect> CollectsOf(int group) => groups.Find(one => one.Group == group)?.Collects;

        public void SetCollects(int group, IEnumerable<Collect> collects) => groups[groups.FindIndex(one => one.Group == group)] = new GroupGoal(group, collects.ToArray());

        /// <param name="by">−1 是上移，1 是下移。</param>
        public void MoveGroup(int group, int by) => Move(groups, groups.FindIndex(one => one.Group == group), by);

        public static void Move<T>(List<T> list, int at, int by)
        {
            var one = list[at];
            list.RemoveAt(at);
            list.Insert(at + by, one);
        }

        /// <summary>每次改完都理一遍颜色的份数和组。一组的最后一颗没了，要求跟着去掉，不然存不了盘；新出现的一组排在最后，等着写。</summary>
        internal void Tidy()
        {
            TidyShares();
            var numbers = Everyone.Where(one => Collects(one.Piece)).Select(one => GroupOf(one.Settings)).Where(group => group != 0).Distinct().OrderBy(group => group).ToList();
            groups = groups.Where(one => numbers.Contains(one.Group)).GroupBy(one => one.Group).Select(same => same.First()).ToList();
            groups.AddRange(numbers.Where(number => CollectsOf(number) == null).Select(number => new GroupGoal(number, Array.Empty<Collect>())));
        }

        // ---- 单独设 ----

        /// <summary>改一颗单独设的。换了朝向，占的格子跟着变，左上角那一格不动；转过去放不下，或者会压到别的棋子，就不改。</summary>
        /// <param name="changed">改的是哪一项，里面装着的那一颗的也一样。</param>
        /// <returns>为什么没有改；改好了就是 null。</returns>
        public string Set(Placed one, OpeningField changed, Action<List<Opening>> change)
        {
            var next = one.Settings.ToList();
            change(next);
            var area = AreaOf(one.Piece, one.At, next);
            if (!area.Equals(one.Area))
            {
                var other = Under(one.Piece, one.At, next).Find(each => each != one);
                string why = WhyNotOn(one.Piece, area) ?? (other == null ? null : "会压到" + other.Piece.Name);
                if (why != null) return why;
            }
            one.Settings = next;
            Clear(one);
            Agree(one, changed);
            return null;
        }

        /// <summary>和谁合用这一项：一样的就是一起的，null 是各设各的。</summary>
        static object SharedBy(OpeningField field, PieceDef piece, IReadOnlyList<Opening> settings)
        {
            if (piece.Components.Values.All(component => component.Type != field.Component || !PieceSettings.HasChoice(component, field))) return null;
            if (field.Component.Type == typeof(Hides)) return piece;
            int group = GroupOf(settings);
            return group == 0 ? null : (object)group;
        }

        /// <summary>刚摆下、刚改过的这一颗，和合用一个数的对齐。改的就是这个数，或者摆下来时自己带着，别的都跟它；不然它跟别的。</summary>
        /// <param name="changed">改的是哪一项，null 是刚摆下来。</param>
        void Agree(Placed one, OpeningField changed)
        {
            foreach (var field in Shared)
                foreach (var (piece, settings) in WithInside(one.Piece, one.Settings).ToList())
                {
                    if (!(SharedBy(field, piece, settings) is object key)) continue;
                    var others = pieces.Where(other => other != one).SelectMany(other => WithInside(other.Piece, other.Settings)).Where(other => key.Equals(SharedBy(field, other.Piece, other.Settings))).ToList();
                    if (others.Count == 0) continue;
                    object own = PieceSettings.Of(settings, field), value = changed == field || changed == null && own != null ? own : PieceSettings.Of(others[0].Settings, field);
                    foreach (var each in pieces) each.Settings = Rewritten(each.Piece, each.Settings, field, key, value);
                }
        }

        /// <summary>自己和里面装着的，凡是合用 <paramref name="key"/> 这一份的，都换成这个数。</summary>
        List<Opening> Rewritten(PieceDef piece, IReadOnlyList<Opening> settings, OpeningField field, object key, object value)
        {
            var next = settings.Select(one => one.Value is PieceRef inside ? new Opening(one.Field, inside, Rewritten(all[inside.Index], one.Inner, field, key, value).ToArray()) : one).ToList();
            if (key.Equals(SharedBy(field, piece, settings))) PieceSettings.Set(next, field, value);
            return next;
        }
    }
}
