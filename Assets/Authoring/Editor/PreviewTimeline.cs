using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 一次手势里都播了什么。本棋子的移动、动画、特效各占一行；别的棋子只作参考，每个合成一行。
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
        public float Length => own.Concat(others).SelectMany(row => row.Spans).Select(span => span.End).Append(DiedAt + HoldSeconds).Append(0f).Max();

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

        static void Cut(Span span, float at) => span.Seconds = Mathf.Min(span.Seconds, Mathf.Max(0f, at - span.Start));
    }
}
