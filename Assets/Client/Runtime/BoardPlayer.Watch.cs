using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Client
{
    /// <summary>让外面看得见每一步是怎么排的：谁在什么时候演什么，在等谁。只是多记一笔，不影响怎么播。</summary>
    public sealed partial class BoardPlayer
    {
        readonly Dictionary<PieceView, Entity> owners = new Dictionary<PieceView, Entity>();   // 画面 → 现在是哪一颗的，不见了也还留着
        PlannedStep planning;   // 正在排的这一步，没有人看就是 null
        int round;

        /// <summary>一步排好了，马上开播。有人听的时候才记，没有人听就不花这个功夫。</summary>
        public event Action<PlannedStep> Planned;

        /// <summary>播到了什么时候，换一局从 0 重新开始。</summary>
        public float Time => now;

        /// <summary>正在播的是哪一局。</summary>
        public GameState State => state;

        /// <summary>这个画面是哪一颗的，或者最后一次是哪一颗的。</summary>
        public Entity OwnerOf(PieceView piece) => owners[piece];

        void StartPlan(IReadOnlyList<GameEvent> events)
        {
            round = 1;
            planning = Planned == null ? null : new PlannedStep(state, now, events);
        }

        void EndPlan()
        {
            if (planning == null) return;
            var step = planning;
            planning = null;
            Planned(step);
        }

        /// <summary>到 <paramref name="at"/> 时演这一件。</summary>
        /// <param name="seconds">要多久，不知道就是 0。</param>
        /// <returns>还是这一刻，但是从它往后算的，等的就是这一件了。</returns>
        Due Plan(Due at, Entity entity, int cell, PieceAct act, Action<float> play, float seconds = 0f)
        {
            agenda.Add(at, play);
            return Note(at, entity, cell, act, seconds);
        }

        /// <summary>已经和别的排在一起了，只记一笔。</summary>
        Due Note(Due at, Entity entity, int cell, PieceAct? act, float seconds = 0f)
        {
            if (planning == null) return at;
            var one = new PlannedAct(ActorOf(entity, cell), act, at, seconds, round, Sort(at.Waits, entity));
            planning.Planned.Add(one);
            return Due.Of(one);
        }

        /// <summary>各归各类。两颗互换的，各等各的，不算在等对面。</summary>
        static IReadOnlyList<Wait> Sort(IReadOnlyList<Wait> waits, Entity entity)
        {
            var sorted = waits.Select(wait => new Wait(!entity.IsNone && wait.By.Who.Entity == entity ? WaitKind.Own : wait.Kind == WaitKind.None ? WaitKind.Cause : wait.Kind, wait.By, wait.Until)).ToList();
            var swap = sorted.Find(wait => wait.Kind == WaitKind.Own && wait.By.Act == PieceAct.Swap);
            if (swap.By != null) sorted.RemoveAll(wait => wait.By != swap.By && wait.By.Act == PieceAct.Swap && wait.By.At == swap.By.At);
            return sorted;
        }

        /// <summary>死亡时才拿出来的：它已经不在了，看不见拿出来这一下。</summary>
        static bool HasDied(IReadOnlyList<GameEvent> events, int found)
        {
            for (int i = 0; i < found; i++) if (events[i].Kind == EventKind.Died && events[i].Entity == events[found].Entity) return true;
            return false;
        }

        Actor ActorOf(Entity entity, int cell)
        {
            if (entity.IsNone) return new Actor(entity, null, Colors.None, cell);
            Traits traits = default;
            if (pieces.TryGetValue(entity.Id, out var piece)) traits = piece.Look == null ? default : piece.Look.Traits;
            else
                foreach (var e in planning.Events)
                    if (e.Entity == entity && (e.Kind == EventKind.Spawned || e.Kind == EventKind.Released)) traits = e.Traits;
            return new Actor(entity, state.Config.Pieces[KindOf(entity)], traits.Color, cell);
        }

        /// <summary>没有走成的：换了没有效果，或者换不动。</summary>
        void NoteFailed(params (Entity Entity, int Cell)[] moved)
        {
            if (planning == null) return;
            planning.Legal = false;
            planning.Moved = moved.Select(one => ActorOf(one.Entity, one.Cell)).ToArray();
        }

        /// <summary>玩家动的是哪几颗。组合的没有交换这一条，看是哪两颗合到了一起。</summary>
        void NoteMoved(IReadOnlyList<GameEvent> events)
        {
            if (planning == null || events.Count == 0) return;
            var first = events[0];
            planning.Used = used;
            if (first.Kind == EventKind.Bought) planning.Bought = first.Value;
            planning.Moved = first.Kind == EventKind.Swapped ? new[] { ActorOf(first.Entity, first.From), ActorOf(first.Other, first.To) }
                : first.Kind == EventKind.Used || first.Kind == EventKind.Bought ? new Actor[0]
                : first.Kind == EventKind.Clicked ? new[] { ActorOf(first.Entity, first.To) }
                : first.Kind != EventKind.Merged ? new Actor[0] : events.Take(2).Select(e => ActorOf(e.Entity, e.From)).ToArray();
        }
    }
}
