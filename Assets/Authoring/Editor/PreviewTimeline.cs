using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 一次手势里都播了什么。本棋子的移动、动画、特效各占一行；别的棋子只作参考，每个合成一行。
    /// 试道具时没有本棋子，那几行是道具自己的，别的照它引起了什么来分，见 <see cref="AddStep"/>。
    /// </summary>
    sealed class PreviewTimeline
    {
        public sealed class Span
        {
            public string Name;
            public float Start, Seconds;
            public bool Animation;
            public float End => Start + Seconds;
        }

        public sealed class Row
        {
            public string Name;
            public bool Falls;   // 是下落的那一行，只有试道具时才分出来
            public readonly List<Span> Spans = new List<Span>();
            public float Seconds => Spans.Max(span => span.End) - Spans.Min(span => span.Start);
        }

        readonly List<Row> own = new List<Row>(), others = new List<Row>();
        readonly Dictionary<PieceView, Row> rowOf = new Dictionary<PieceView, Row>();

        /// <summary>这次手势是什么，结果怎样。</summary>
        public string Title = "";
        public IReadOnlyList<Row> Own => own;
        public IReadOnlyList<Row> Others => others;
        /// <summary>本棋子什么时候死亡，没有死就是 −1。从这时起，格子还要被占用一会儿。</summary>
        public float DiedAt = -1f;
        public float HoldSeconds;
        /// <summary>道具第几秒敲到，不是用道具就是 −1。</summary>
        public float HitAt = -1f;
        public float Length => own.Concat(others).SelectMany(row => row.Spans).Select(span => span.End).Append(DiedAt + HoldSeconds).Append(HitAt).Append(0f).Max();

        /// <summary>同样的事做了几次，还是同一行。</summary>
        public void AddOwn(string name, float start, float seconds, bool animation = false)
        {
            var row = own.Find(one => one.Name == name);
            if (row == null) own.Add(row = new Row { Name = name });
            row.Spans.Add(new Span { Name = name, Start = start, Seconds = seconds, Animation = animation });
        }

        /// <summary>同一时间只播一个动画：新的开始，上一个就停。</summary>
        public void CutOwnAnimation(float at)
        {
            foreach (var span in own.SelectMany(row => row.Spans))
                if (span.Animation) Cut(span, at);
        }

        public void AddOther(PieceView piece, string pieceName, string name, float start, float seconds)
        {
            if (!rowOf.TryGetValue(piece, out var row)) others.Add(rowOf[piece] = row = new Row { Name = pieceName });
            foreach (var span in row.Spans) Cut(span, start);
            row.Spans.Add(new Span { Name = name, Start = start, Seconds = seconds });
        }

        /// <summary>用道具看的是它引起了什么，不管是哪一颗：同一种棋子的同一件事合成一行，下落全部合成一行。挨着的画成一段。</summary>
        public void AddStep(RecordedStep step)
        {
            foreach (var clip in step.Clips.Where(clip => clip.Played && clip.Seconds > 0f && !clip.Who.Entity.IsNone).OrderBy(clip => clip.Start))
            {
                string name = clip.Falls ? "下落" : clip.Who.Piece.Name + " " + RecordedStep.NameOf(clip.Act, clip.Who);
                var row = others.Find(one => one.Name == name);
                if (row == null) others.Add(row = new Row { Name = name, Falls = clip.Falls });
                var last = row.Spans.LastOrDefault();
                if (last != null && clip.Start <= last.End) last.Seconds = Mathf.Max(last.End, clip.End) - last.Start;
                else row.Spans.Add(new Span { Name = name, Start = clip.Start, Seconds = clip.Seconds });
            }
        }

        static void Cut(Span span, float at) => span.Seconds = Mathf.Min(span.Seconds, Mathf.Max(0f, at - span.Start));
    }
}
