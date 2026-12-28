using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 时间轴上的一行。平常是一颗棋子；一起下落的，和同一种、被同一件事引起的，合成一行，点开才一颗一行。
    /// </summary>
    sealed class StepRow
    {
        /// <summary>画出来的一段。合在一行的，每颗的同一件事叠成一段。</summary>
        public sealed class Bar
        {
            public List<Clip> Clips;
            public float Start, End;
            public string Name;
        }

        public string Name;
        public List<Clip> Clips;
        /// <summary>合在这一行里的每一颗，没有合就是空的。</summary>
        public List<StepRow> Members = new List<StepRow>();
        public List<Bar> Bars;
        /// <summary>同一步里认得出是哪一行。</summary>
        public Clip Key => Clips[0];
        public bool Falls => Clips[0].Falls;

        /// <param name="shows">哪些要画，别的当作没有。</param>
        public static List<StepRow> Of(RecordedStep step, Func<Clip, bool> shows)
        {
            var clips = step.Clips.Where(shows).ToList();
            var rows = new List<StepRow>();
            foreach (var round in clips.Where(clip => clip.Falls).GroupBy(clip => clip.Round))
                rows.Add(Merge(PiecesIn(step, round), members => "下落 " + members + " 颗"));
            foreach (var alike in PiecesIn(step, clips.Where(clip => !clip.Falls)).GroupBy(LikenessOf))
                rows.Add(Merge(alike.ToList(), members => NameOf(alike) + " " + members + " 颗"));
            return rows.OrderBy(row => row.Clips[0].Start).ThenBy(row => row.Falls).ToList();
        }

        static List<StepRow> PiecesIn(RecordedStep step, IEnumerable<Clip> clips)
            => clips.GroupBy(clip => (clip.Who.Entity, clip.IsUse)).Select(own =>   // 草地和道具都没有编号，不能算成同一颗
            {
                var sorted = own.OrderBy(clip => clip.Start).ToList();
                return new StepRow { Name = step.DoerOf(sorted[0].Act, sorted[0].Who), Clips = sorted, Bars = BarsOf(sorted, sorted.Select(clip => new List<Clip> { clip })) };
            }).OrderBy(row => row.Clips[0].Start).ToList();

        static StepRow Merge(List<StepRow> members, Func<int, string> name)
        {
            if (members.Count == 1) return members[0];
            var clips = members.SelectMany(member => member.Clips).OrderBy(clip => clip.Start).ToList();
            var parts = members[0].Falls ? new[] { clips.Where(clip => clip.Act == PieceAct.Drop).ToList() }.Where(part => part.Count > 0)
                : Enumerable.Range(0, members[0].Clips.Count).Select(i => members.Select(member => member.Clips[i]).ToList());
            return new StepRow { Name = name(members.Count), Clips = clips, Members = members, Bars = BarsOf(clips, parts) };
        }

        /// <summary>同一种棋子，做的事一样多，每一件又都是被同一件拖住的，就是一起的。</summary>
        static string LikenessOf(StepRow row)
            => row.Clips[0].Who.Piece?.Id + string.Concat(row.Clips.Select(clip => "|" + clip.Act + "," + clip.Round + "," + (clip.Plan?.Held is Wait held ? held.By.GetHashCode() + "" : clip.Start.ToString("0.000"))));

        /// <summary>颜色都一样，才写颜色。</summary>
        static string NameOf(IEnumerable<StepRow> alike)
        {
            var names = alike.Select(row => RecordedStep.KindOf(row.Clips[0].Who)).Distinct().ToList();
            return names.Count == 1 ? names[0] : alike.First().Clips[0].Who.Piece.Name;
        }

        /// <summary>同一行里，下一段开始了，上一段就画到那里为止。</summary>
        static List<Bar> BarsOf(List<Clip> clips, IEnumerable<List<Clip>> parts)
        {
            var bars = parts.Select(part => new Bar { Clips = part, Start = part.Min(clip => clip.Start), End = part.Max(clip => clip.End), Name = RecordedStep.NameOf(part[0].Act, part[0].Who) }).OrderBy(bar => bar.Start).ToList();
            for (int i = 0; i + 1 < bars.Count; i++)
                if (bars[i + 1].Start > bars[i].Start) bars[i].End = Mathf.Min(bars[i].End, bars[i + 1].Start);
            return bars;
        }
    }
}
