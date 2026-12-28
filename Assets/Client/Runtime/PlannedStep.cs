using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>开演之前等的是哪一样。同时等到好几样时，写在前面的算拖住它的那一样。</summary>
    public enum WaitKind
    {
        /// <summary>还没有归类。记到一件事上时，是它自己的就算 <see cref="Own"/>，别的都算 <see cref="Cause"/>。</summary>
        None,
        [Label("引起它的")] Cause,
        [Label("它自己上一件事")] Own,
        [Label("格子空出来")] Cell,
        [Label("和它一起演的")] Together,
        [Label("前面的都演完")] Rest,
    }

    /// <summary>等过的一件事。</summary>
    public readonly struct Wait
    {
        internal Wait(WaitKind kind, PlannedAct by, float until) { Kind = kind; By = by; Until = until; }

        public readonly WaitKind Kind;
        public readonly PlannedAct By;
        /// <summary>等到什么时候，包括等到以后还要隔的那一会儿，例如爆炸传过来。</summary>
        public readonly float Until;
    }

    /// <summary>这一步里的一颗棋子。没有编号的不是棋子，例如草地。</summary>
    public readonly struct Actor
    {
        internal Actor(Entity entity, PieceDef piece, Colors color, int cell) { Entity = entity; Piece = piece; Color = color; Cell = cell; }

        public readonly Entity Entity;
        public readonly PieceDef Piece;
        public readonly Colors Color;
        /// <summary>这件事发生在哪一格。要移动的，是从哪一格动身；从棋盘外面进来的，是到哪一格。</summary>
        public readonly int Cell;
    }

    /// <summary>排好了的一件事：谁，什么时候，演什么，之前等过什么。时间都是 <see cref="BoardPlayer.Time"/>。</summary>
    public sealed class PlannedAct
    {
        internal PlannedAct(Actor who, PieceAct? act, float at, float seconds, int round, IReadOnlyList<Wait> waits)
        {
            Who = who;
            Act = act;
            At = at;
            Seconds = seconds;
            Round = round;
            Waits = waits;
        }

        public Actor Who { get; }
        /// <summary>草长出来没有对应的 <see cref="PieceAct"/>，是 null。</summary>
        public PieceAct? Act { get; }
        public float At { get; }
        /// <summary>排的时候就知道的时长。它自己的动画和特效多长，要等演到才知道。</summary>
        public float Seconds { get; }
        /// <summary>第几轮，从 1 数。一轮是打完，再加上接着的下落。</summary>
        public int Round { get; }
        /// <summary>一样也没有，就是这一步一开始就能演。</summary>
        public IReadOnlyList<Wait> Waits { get; }

        /// <summary>最后等到的，也就是拖住它的那一样；没有等过就是 null。</summary>
        public Wait? Held
        {
            get
            {
                Wait? held = null;
                foreach (var wait in Waits)
                    if (held == null || wait.Until > held.Value.Until + Due.Same || (wait.Until > held.Value.Until - Due.Same && wait.Kind < held.Value.Kind)) held = wait;
                return held;
            }
        }
    }

    /// <summary>一步的全部安排，开播以前就排好了。</summary>
    public sealed class PlannedStep
    {
        internal readonly List<PlannedAct> Planned = new List<PlannedAct>();
        internal readonly IReadOnlyList<GameEvent> Events;

        internal PlannedStep(GameState state, float began, IReadOnlyList<GameEvent> events)
        {
            State = state;
            Number = state.StepCount;
            Began = began;
            Events = events;
        }

        /// <summary>是哪一局的。局面会接着往下走，不是这一步时的。</summary>
        public GameState State { get; }
        /// <summary>这一局的第几步。没走成的，是它前面那一步的。</summary>
        public int Number { get; }
        public float Began { get; }
        public IReadOnlyList<PlannedAct> Acts => Planned;
        /// <summary>玩家动的是哪几颗：点的一颗，换的两颗。</summary>
        public IReadOnlyList<Actor> Moved { get; internal set; } = new Actor[0];
        /// <summary>用的是哪个道具，不是用道具就是 null。</summary>
        public BoosterDef Used { get; internal set; }
        /// <summary>这一步是买了几步，不是买步就是 0。</summary>
        public int Bought { get; internal set; }
        /// <summary>走成了没有。换了没有效果、换不动的没有走成。</summary>
        public bool Legal { get; internal set; } = true;
    }

    /// <summary>
    /// 一个时刻，和为什么这么晚。排时间时用它代替数字，所以原因和算出来的时间是同一回事，不会对不上。
    /// 没有人看的时候不记原因（见 <see cref="BoardPlayer.Planned"/>），就只是一个数字。
    /// </summary>
    public readonly struct Due
    {
        /// <summary>差得比这还少，就是同时。</summary>
        internal const float Same = 0.0001f;
        static readonly Wait[] Nothing = new Wait[0];

        readonly Wait[] waits;   // 没有就是 null

        public Due(float at) : this(at, null) { }

        Due(float at, Wait[] waits) { At = at; this.waits = waits; }

        public readonly float At;
        internal IReadOnlyList<Wait> Waits => waits ?? Nothing;

        public static implicit operator float(Due due) => due.At;

        /// <summary><paramref name="act"/> 演到的那一刻。</summary>
        internal static Due Of(PlannedAct act) => new Due(act.At, new[] { new Wait(WaitKind.None, act, act.At) });

        /// <summary>再过这么久。</summary>
        public static Due operator +(Due due, float seconds) => due.Until(due.At + seconds);

        /// <summary>同样的原因，但是要等到 <paramref name="at"/>。</summary>
        internal Due Until(float at)
        {
            if (waits == null) return new Due(at);
            float more = at - At;
            return new Due(at, System.Array.ConvertAll(waits, wait => new Wait(wait.Kind, wait.By, wait.Until + more)));
        }

        /// <summary>同样的原因，时间是另外算好的。</summary>
        internal Due Exactly(float at) => new Due(at, waits);

        /// <summary>还没有归类的原因，都算这一样。</summary>
        internal Due As(WaitKind kind)
            => waits == null ? this : new Due(At, System.Array.ConvertAll(waits, wait => wait.Kind == WaitKind.None ? new Wait(kind, wait.By, wait.Until) : wait));

        /// <summary>两样都要等到。</summary>
        internal static Due Both(Due a, Due b)
        {
            float at = Mathf.Max(a.At, b.At);
            if (b.waits == null) return new Due(at, a.waits);
            if (a.waits == null) return new Due(at, b.waits);
            var all = new List<Wait>(a.waits);
            foreach (var wait in b.waits)
            {
                int same = all.FindIndex(one => one.By == wait.By);
                if (same < 0) all.Add(wait);
                else if (wait.Until > all[same].Until + Same) all[same] = wait;
            }
            return new Due(at, all.ToArray());
        }

        /// <summary>一直排到了什么时候：晚的那一个。同时的算后来的，<paramref name="next"/> 是后来的；后来的说不出原因，就还算前面的。</summary>
        internal static Due Last(Due before, Due next) => next.At > before.At || (next.At == before.At && next.waits != null) ? next : before;
    }
}
