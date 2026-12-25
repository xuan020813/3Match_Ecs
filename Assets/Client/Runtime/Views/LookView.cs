using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>里面有没有藏着东西，见 <see cref="Hides"/>。</summary>
    public enum Filled
    {
        [Label("有东西")] Full = 1,
        [Label("空的")] Empty = 2,
    }

    /// <summary>搬动过没有。</summary>
    public enum Walked
    {
        [Label("走过了")] Yes = 1,
        [Label("还没走")] No = 2,
    }

    /// <summary>
    /// 这种棋子长什么样：一张表，左边是什么时候，右边用哪个外观预制体。每个棋子都有。
    /// <para>几行都合适时用条件最多的那一行；一行都不合适就用「默认」；连「默认」也空着，就显示边框和名字。</para>
    /// </summary>
    [DisallowMultipleComponent, Label("外观")]
    public sealed class LookView : PieceViewPart
    {
        /// <summary>什么时候用哪个外观。没有写的条件不看。</summary>
        [Serializable]
        sealed class Row
        {
            [Tooltip("自己没有颜色、要收集东西的，看它要收集什么颜色")]
            [SerializeField] Colors color;
            [SerializeField] Axes axis;
            [SerializeField] Directions direction;
            [Tooltip("还剩这么多血，或者更少；−1 是一点也不剩")]
            [SerializeField] int health;
            [SerializeField] Filled filled;
            [SerializeField] ChainPart part;
            [SerializeField] Walked walked;
            [SerializeField] PieceLook look;

            public PieceLook Look => look;
            public bool ByPart => part != 0;
            int Conditions => (color != Colors.None ? 1 : 0) + (axis != Axes.None ? 1 : 0) + (direction != Directions.None ? 1 : 0) + (health != 0 ? 1 : 0) + (filled != 0 ? 1 : 0) + (part != 0 ? 1 : 0) + (walked != 0 ? 1 : 0);

            public bool Suits(Traits traits, int left, bool full, bool hasWalked, in Joined joined)
                => (color == Colors.None || color == traits.Color) && (axis == Axes.None || axis == traits.Axis)
                    && (direction == Directions.None || direction == (traits.Direction != Directions.None ? traits.Direction : joined.All.Sides)) && (part == 0 || part == joined.Part)
                    && (health == 0 || left <= Mathf.Max(0, health)) && (filled == 0 || (filled == Filled.Full) == full) && (walked == 0 || (walked == Walked.Yes) == hasWalked);

            /// <summary>两行都合适时，它比 <paramref name="other"/> 说得更具体。</summary>
            public bool Beats(Row other)
                => Conditions != other.Conditions ? Conditions > other.Conditions : health != 0 && other.health != 0 && health < other.health;
        }

        [SerializeField, Label("默认")] PieceLook common;
        [SerializeField] List<Row> rows = new List<Row>();
#if UNITY_EDITOR
        // 只有关卡编辑器会画没定颜色的，所以游戏里没有这一格。预制体和图也别打进包：放在名叫 Editor 的文件夹里。
        [SerializeField, Label("随机颜色"), CanBeEmpty] PieceLook random;
#endif

        readonly Dictionary<PieceLook, PieceLook> made = new Dictionary<PieceLook, PieceLook>();   // 预制体 → 用到时才创建的那一个，以后留着
        PieceLook now;
        Traits traits;
        Colors wanted;   // 自己没有颜色，要收集的有颜色，就照着它选
        int health;
        bool full, walked;
        Joined joined;
        List<Colors> colors;   // 本体里每一格是什么颜色，用掉了就没有颜色；null 是不知道

        /// <summary>现在是什么颜色、什么方向。</summary>
        internal Traits Traits => traits;
        /// <summary>现在还有几点血，没有血量的是 0；里面有没有东西。</summary>
        public (int Health, bool Full) State => (health == int.MaxValue ? 0 : health, full);
        /// <summary>现在朝着哪边。自己没有朝向的，看接着谁。</summary>
        public Directions Facing => traits.Direction != Directions.None ? traits.Direction : joined.All.Sides;
        /// <summary>现在用的是哪个外观预制体，没有就是 null。</summary>
        public PieceLook Shown { get; private set; }

        public override void OnShow(PieceDef piece, Traits newTraits, int newHealth)
        {
            (traits, health, full) = (newTraits, piece.Components.TryGet(out Health _) ? newHealth : int.MaxValue, false);   // 没有血量的，不算「剩 0 点」
            colors = null;
            wanted = Colors.None;
            walked = false;
            joined = default;
            foreach (var one in made.Values) if (one.Leaving) one.Hide();
            Use(Pick());
            if (now != null) now.Rest();
        }

        /// <summary>先换成这么多血的样子，再从它演挨打，演完就停在它平常的样子。</summary>
        public override void OnHurt(int left, FxPool fx)
        {
            Change(traits, left, full, quietly: true);
            if (now != null) now.Hurt();
        }

        public override void OnMove(Vector3 direction, float skipped, FxPool fx)
        {
            walked = true;
            Change(traits, health, full, quietly: true);
        }

        public override void OnHealed(int newHealth) => Change(traits, newHealth, full);
        public override void OnRecolored(Traits newTraits) => Change(newTraits, health, full, leaves: true);
        public override void OnFilled(bool newFull, bool opening) => Change(traits, health, newFull, quietly: opening);

        public override void OnGoal(IReadOnlyList<Collect> collects, IReadOnlyList<int> left, GoalPlace? place)
        {
            wanted = collects.Count > 0 ? collects[0].Color : Colors.None;
            Change(traits, health, full, quietly: true);
        }

        /// <summary>自己没有朝向的，例如链条的头，接着谁就算朝着谁。</summary>
        public override void OnJoined(Joined newJoined)
        {
            joined = newJoined;
            Change(traits, health, full, quietly: true);
            if (now != null) now.Join(joined);
        }

        /// <summary>同一种颜色的挨着排。</summary>
        public override void OnColorsLeft(ColorCounts? left)
        {
            colors = left == null ? null : Labels.Of(typeof(Colors)).SelectMany(color => Enumerable.Repeat((Colors)color.Value, left.Value[(Colors)color.Value])).ToList();
            if (now != null) now.Paint(colors);
        }

        public override void OnColorSpent(Colors color, int left)
        {
            for (int over = colors == null ? 0 : colors.Count(one => one == color) - left; over > 0; over--)
            {
                int slot = colors.IndexOf(color);
                colors[slot] = Colors.None;
                if (now != null) now.Spend(slot);
            }
        }

        /// <summary>要用的还是同一个，就不打断它正在播的。</summary>
        /// <param name="quietly">直接就是新的样子，不演怎么变过去。</param>
        /// <param name="leaves">旧的先退场，不是立刻不见。</param>
        void Change(Traits newTraits, int newHealth, bool newFull, bool quietly = false, bool leaves = false)
        {
            (traits, health, full) = (newTraits, newHealth, newFull);
            var next = Pick();
            if (next == Shown) return;
            Use(next, leaves);
            if (now != null && (quietly || !now.Turned())) now.Rest();
        }

        public override void OnMade() { if (now != null) now.Made(); }
        public override void OnLand() { if (now != null) now.Land(); }

        internal void Perform(AnimationClip clip) { if (now != null) now.Perform(clip); }
        internal void Act(AnimationClip clip, float from = 0f) { if (now != null) now.Act(clip, from); }
        /// <summary>有哪个样子要看旁边几格来画，或者按链条里的哪一节来选。在预制体上问。</summary>
        internal bool Joins
        {
            get
            {
                return Has(common) || rows.Exists(row => row.ByPart || Has(row.Look));
                static bool Has(PieceLook look) => look != null && look.GetComponentInChildren<JoinedPicture>(true) != null;
            }
        }
        internal void Highlight(bool on) { if (now != null) now.Highlight(on); }

        PieceLook Pick()
        {
            Row best = null;
            var seen = traits.Color == Colors.None ? new Traits(wanted, traits.Axis, traits.Direction) : traits;
            foreach (var row in rows)
                if (row.Look != null && row.Suits(seen, health, full, walked, joined) && (best == null || row.Beats(best))) best = row;
            return best != null ? best.Look : common;
        }

        void Use(PieceLook look, bool leaves = false)
        {
            if (now != null && look != Shown)
            {
                if (leaves) now.Leave();
                else now.Hide();
            }
            Shown = look;
            now = null;
            if (look == null) return;
            if (!made.TryGetValue(look, out now)) made.Add(look, now = Instantiate(look, View.Stand, false));
            now.Show();
            now.Paint(colors);
            now.Join(joined);
        }

#if UNITY_EDITOR
        /// <summary>用到的全部外观预制体，空着的不算。同一个可能有几次。</summary>
        public IEnumerable<PieceLook> All => rows.Select(row => row.Look).Prepend(common).Append(random).Where(look => look != null);

        /// <summary>颜色还没定时用的外观，没有配就是 null。</summary>
        public PieceLook Random => random;

        /// <summary>上场以后，换成颜色还没定的样子，直到下次上场。没有配就不换。</summary>
        public void ShowRandom()
        {
            if (random == null) return;
            Use(random);
            now.Rest();
        }
#endif
    }
}
