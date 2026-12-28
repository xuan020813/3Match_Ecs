using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>时间轴上的一段。时间从这一步开始算起。</summary>
    sealed class Clip
    {
        public Actor Who;
        public PieceAct? Act;
        /// <summary>排好的那一件。落地没有另外排，是 null。</summary>
        public PlannedAct Plan;
        public int Round;
        public float Start, Seconds;
        public bool Played;
        public float End => Start + Seconds;
        /// <summary>下落，和落下来以后的落地。</summary>
        public bool Falls;
        /// <summary>用了道具。它不是哪一颗棋子做的。</summary>
        public bool IsUse => Act == PieceAct.Use;
    }

    /// <summary>对局里的一步：开播前是排好的样子，演到哪里，哪里就换成真的时长。</summary>
    sealed class RecordedStep
    {
        static readonly Dictionary<int, string> ActNames = Labels.Of(typeof(PieceAct)).ToDictionary(label => label.Value, label => label.Name);
        static readonly Dictionary<int, string> ColorNames = Labels.Of(typeof(Colors)).ToDictionary(label => label.Value, label => label.Name);
        static readonly Dictionary<int, string> WaitNames = Labels.Of(typeof(WaitKind)).ToDictionary(label => label.Value, label => label.Name);

        readonly List<Clip> clips;
        readonly Dictionary<PlannedAct, Clip> clipOf;
        readonly Dictionary<Entity, int> homes = new Dictionary<Entity, int>();   // 每一颗在这一步里第一次出场时在哪一格

        public RecordedStep(PlannedStep plan)
        {
            Plan = plan;
            // 长草和用道具没有哪一颗棋子在演，不会有人来说演到了，一排好就算。
            clips = plan.Acts.Select(act => new Clip { Who = act.Who, Act = act.Act, Plan = act, Round = act.Round, Start = act.At - plan.Began, Seconds = act.Seconds, Played = act.Who.Entity.IsNone, Falls = act.Act == PieceAct.Drop }).ToList();
            clipOf = clips.ToDictionary(clip => clip.Plan);
            foreach (var who in plan.Moved.Concat(plan.Acts.Select(act => act.Who))) homes.TryAdd(who.Entity, who.Cell);
            Title = TitleOf(plan);
        }

        public PlannedStep Plan { get; }
        public string Title { get; }
        public IReadOnlyList<Clip> Clips => clips;
        /// <summary>已经播完。还没有演过的，就是轮到它时棋子已经不在了。</summary>
        public bool Finished { get; set; }
        public float Length => clips.Select(clip => clip.End).DefaultIfEmpty(0f).Max();
        public string Name => (Plan.Legal ? "第 " : "没走成，在第 ") + Plan.Number + " 步" + (Plan.Legal ? "" : "以后");

        public Clip ClipOf(PlannedAct act) => clipOf[act];

        /// <summary>演到了。没有排过的也记下来，新上场的除外：它是跟着别的一件一起出现的。</summary>
        /// <param name="seconds">真的要演多久。</param>
        public void Play(Entity entity, PieceAct act, float at, float seconds)
        {
            var clip = clips.Find(one => !one.Played && one.Act == act && one.Who.Entity == entity);
            if (clip == null)
            {
                var before = clips.Where(one => one.Played && one.Who.Entity == entity).OrderBy(one => one.Start).LastOrDefault();
                if (act == PieceAct.Appear || before == null) return;
                clips.Add(clip = new Clip { Who = before.Who, Act = act, Round = before.Round, Start = at, Falls = before.Falls });
            }
            clip.Played = true;
            clip.Seconds = Mathf.Max(seconds, act == PieceAct.Fly ? clip.Seconds : 0f);
        }

        // ---- 谁引起了谁 ----

        /// <summary>一路往前，是谁拖住了它：从最早的一件，到它自己。</summary>
        public static List<PlannedAct> Before(PlannedAct act)
        {
            var path = new List<PlannedAct> { act };
            while (path[0].Held is Wait held) path.Insert(0, held.By);
            return path;
        }

        /// <summary>它拖住的，和它们再拖住的。只是等前面全部演完的不算，不然后面的每一轮都算进来了。</summary>
        public HashSet<PlannedAct> After(PlannedAct act)
        {
            var found = new HashSet<PlannedAct> { act };
            for (int before = 0; before != found.Count;)   // 找到不再变多为止
            {
                before = found.Count;
                foreach (var one in Plan.Acts)
                    if (one.Held is Wait held && held.Kind != WaitKind.Rest && found.Contains(held.By)) found.Add(one);
            }
            return found;
        }

        // ---- 称呼 ----

        /// <summary>例如「红水果（3,4）」，第 3 列第 4 行，从左上角数。写的是它在这一步里最早在哪里，后来去了别处也不改，免得一颗有几个名字。</summary>
        public string NameOf(Actor who) => KindOf(who) + PlaceOf(who.Entity.IsNone ? who.Cell : homes[who.Entity]);   // 草地没有编号，长在哪里就写哪里

        /// <summary>这件事是谁做的。用道具不是哪一颗做的，写道具的名字。</summary>
        public string DoerOf(PieceAct? act, Actor who) => act == PieceAct.Use ? Plan.Used.Name : NameOf(who);

        /// <summary>第几列第几行；洗牌这样不用选的，没有位置可写。</summary>
        string PlaceOf(int cell) => cell < 0 ? "" : "（" + (Plan.State.Board.X(cell) + 1) + "," + (Plan.State.Board.Y(cell) + 1) + "）";

        public static string KindOf(Actor who) => who.Piece == null ? "草地" : (ColorNames.TryGetValue((int)who.Color, out var color) ? color : "") + who.Piece.Name;

        /// <summary>爆炸的死亡就叫爆炸。</summary>
        public static string NameOf(PieceAct? act, Actor who)
            => act == null ? "长草" : act == PieceAct.Die && who.Piece.Components.TryGet(out Explosion _) ? "爆炸" : ActNames[(int)act.Value];

        public static string NameOf(WaitKind kind) => WaitNames[(int)kind];

        string TitleOf(PlannedStep plan)
        {
            if (plan.Used != null) return TitleOfUse(plan);
            if (plan.Bought > 0) return "买 " + plan.Bought + " 步";
            var moved = plan.Moved.Select(NameOf).ToList();
            if (moved.Count == 0) return "";
            if (moved.Count == 1) return plan.Legal ? "点 " + moved[0] : moved[0] + "换不动";
            if (!plan.Legal) return "交换 " + moved[0] + " ↔ " + moved[1] + "，没有效果，换回来";
            bool swapped = plan.Acts.Count(act => act.Act == PieceAct.Swap && act.At == plan.Began) == 2;
            return swapped ? "交换 " + moved[0] + " ↔ " + moved[1] : "组合 " + moved[0] + " ＋ " + moved[1];
        }

        /// <summary>例如「锤子 → （3,4）」「洗牌」「自由交换（3,4）↔（4,4）」。</summary>
        string TitleOfUse(PlannedStep plan)
        {
            if (plan.Used.Pick != BoosterPick.Pair)
            {
                string place = PlaceOf(plan.Acts.First(act => act.Act == PieceAct.Use).Who.Cell);
                return plan.Used.Name + (place == "" ? "" : " → " + place);
            }
            return plan.Used.Name + string.Join("↔", plan.Acts.Where(act => act.Act == PieceAct.Swap).Take(2).Select(act => PlaceOf(act.Who.Cell)));
        }
    }
}
