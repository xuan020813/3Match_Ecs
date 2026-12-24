using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>一组里有谁。只看「编号」的组号，不看是哪种棋子。要找同组的都来问这里。</summary>
    static class Groups
    {
        /// <summary>它的组号。没有「编号」，或者不和谁一组，就是 0。</summary>
        public static int Of(GameState state, Entity entity) => state.World.TryGet(entity, out PieceGroup group) ? group.Number : 0;

        /// <summary>这一组还在棋盘上的，按实体编号从小到大。正在通知死亡的、还装在壳里的不算。组号 0 不是一组，一颗也没有。</summary>
        public static List<Entity> In(GameState state, int number)
        {
            var members = new List<Entity>();
            for (int i = 0; number != 0 && i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (Of(state, entity) != number) continue;
                var unit = state.World.Get<Unit>(entity);
                if (unit.OnBoard && state.Board.At(unit.Layer, unit.Cell) == entity) members.Add(entity);
            }
            return members;
        }
    }
}
