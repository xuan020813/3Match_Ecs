using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>一组棋子还差几个：开局时挂上牌子，收集到一个就改一次。</summary>
    public sealed partial class BoardPlayer
    {
        /// <summary>有收集要求的一组。这一组总是一起死亡，所以开局以后不会少。</summary>
        sealed class Collectors
        {
            public IReadOnlyList<Collect> Collects;
            public int[] Left;   // 排到哪一件事就算到哪一件，画面上还没到的也算
            public List<Entity> Members;
        }

        readonly Dictionary<int, Collectors> goals = new Dictionary<int, Collectors>();   // 组里编号最小的那颗 → 这一组

        void ShowGoals()
        {
            foreach (var goal in state.Config.Level.Groups)
            {
                var members = new List<Entity>();
                for (int i = 0; i < state.World.Count; i++)
                {
                    var entity = state.World.At(i);
                    if (pieces.ContainsKey(entity.Id) && state.World.Get<Unit>(entity).OnBoard && state.World.Has<PieceGoal>(entity) && state.World.Get<PieceGroup>(entity).Number == goal.Group) members.Add(entity);
                }
                if (members.Count == 0) continue;
                var left = state.World.Get<PieceGoal>(members[0]).Left;
                var group = new Collectors { Collects = goal.Collects, Left = Enumerable.Range(0, goal.Collects.Count).Select(line => left[line]).ToArray(), Members = members };
                goals.Add(members[0].Id, group);
                var places = PlacesOf(members);
                foreach (var member in members) pieces[member.Id].PlayGoal(group.Collects, group.Left, places.TryGetValue(member.Id, out var place) ? place : (GoalPlace?)null);
            }
        }

        /// <summary>上下左右连着的是一片，每一片由里面的第一颗挂牌子，挂在这一片的正中。</summary>
        Dictionary<int, GoalPlace> PlacesOf(List<Entity> members)
        {
            var owners = new Dictionary<int, Entity>();   // 还没分到哪一片的格子 → 占着它的
            foreach (var member in members) foreach (int cell in CellsOf(member, state.World.Get<Unit>(member).Cell)) owners[cell] = member;
            var places = new Dictionary<int, GoalPlace>();
            foreach (var member in members)
            {
                int start = state.World.Get<Unit>(member).Cell;
                if (!owners.ContainsKey(start)) continue;
                var patch = new List<int> { start };
                owners.Remove(start);
                for (int i = 0; i < patch.Count; i++)
                    foreach (int next in owners.Keys.Where(cell => state.Board.Adjacent(cell, patch[i])).ToList())
                    {
                        owners.Remove(next);
                        patch.Add(next);
                    }
                var center = patch.Aggregate(Vector3.zero, (sum, cell) => sum + PositionOf(cell)) / patch.Count;
                int height = patch.Max(cell => cell / state.Board.Width) - patch.Min(cell => cell / state.Board.Width) + 1;
                places.Add(member.Id, new GoalPlace(center - pieces[member.Id].transform.localPosition, height));
            }
            return places;
        }

        /// <summary>收集到的那一颗没了，牌子上就少一个。这一组要是够了，全部等这时再一起死亡。</summary>
        void PlanCollected(GameEvent e)
        {
            if (!goals.TryGetValue(e.Entity.Id, out var group)) return;   // 这一步里才出现的一组
            int line = 0;
            while (group.Collects[line].Piece != e.Piece || group.Collects[line].Color != e.Traits.Color || group.Left[line] != e.Value + 1) line++;
            group.Left[line] = e.Value;
            float at = CausedAt(e.Other);
            agenda.Add(at, _ =>
            {
                foreach (var member in group.Members) if (pieces.TryGetValue(member.Id, out var piece)) piece.PlayCollected(line, e.Value, Fx);
            });
            foreach (var member in group.Members) ready[member.Id] = Mathf.Max(ReadyOf(member), at);
            last = Mathf.Max(last, at);
        }
    }
}
