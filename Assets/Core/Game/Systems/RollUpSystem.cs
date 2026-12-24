using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>整片收起：挨打时，它连着的那一片收掉最下面一排。同一次攻击同一组只算一下，由 <see cref="AttackSystem"/> 保证，没有连着的也一样。</summary>
    sealed class RollUpSystem : IOnHurt
    {
        public void OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell)
        {
            if (state.World.Has<RollUp>(entity)) LiftLowest(state, entity);   // 分开写：下面的写法一进去就要分配，没有这个组件的不该跟着付
        }

        static void LiftLowest(GameState state, Entity entity)
        {
            var sheet = Sheet(state, entity);
            int lowest = sheet.Max(one => RowOf(state, one));
            foreach (var one in sheet.Where(one => RowOf(state, one) == lowest).ToList())
            {
                // 正在挨打的不能当场拿走，别的系统还要接着通知到它；扣光它的血，通知完就死亡。
                if (one == entity) state.World.Get<Health>(one).Current = 0;
                else if (state.World.IsAlive(one)) Lifecycle.Die(state, one);
            }
        }

        /// <summary>从它开始，一圈一圈连出去。</summary>
        static List<Entity> Sheet(GameState state, Entity entity)
        {
            var sheet = new List<Entity> { entity };
            var layer = state.World.Get<Unit>(entity).Layer;
            var rest = Groups.In(state, Groups.Of(state, entity)).Where(other => other != entity && state.World.Has<RollUp>(other) && state.World.Get<Unit>(other).Layer == layer).ToList();
            for (int i = 0; i < sheet.Count; i++)
            {
                int cell = state.World.Get<Unit>(sheet[i]).Cell;
                sheet.AddRange(rest.Where(other => state.Board.Adjacent(cell, state.World.Get<Unit>(other).Cell)));
                rest.RemoveAll(sheet.Contains);
            }
            return sheet;
        }

        static int RowOf(GameState state, Entity entity) => state.Board.Y(state.World.Get<Unit>(entity).Cell);
    }
}
