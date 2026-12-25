using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>「内含物」：上场时没设就随机装的抽一种，壳死亡时把里面的放出来。关卡里设了装什么的，由 <see cref="Lifecycle.SpawnAs"/> 照那一颗自己的设置装。</summary>
    sealed class ContainerSystem : IOnSpawned, IOnDied
    {
        /// <summary>随机的只抽自己不带「内含物」的，不然抽到的又要随机装，可能没有个完。</summary>
        public void OnSpawned(GameState state, Entity entity)
        {
            if (!state.World.TryGet(entity, out Container container) || container.Random == YesNo.No || !container.Piece.IsNone) return;
            var pieces = container.Allowed.ToList().Select(state.Config.Replaced).Where(piece => !state.Config.Pieces[piece].Components.TryGet(out Container _)).ToList();
            if (pieces.Count > 0) Fill(state, entity, pieces[state.Rng.Range(pieces.Count)]);
        }

        public void OnDied(GameState state, Entity entity)
        {
            if (state.World.TryGet(entity, out Container container) && !container.Held.IsNone)
                BoardActions.Reveal(state, entity, container.Held);
        }

        /// <summary>造一颗装进去。</summary>
        /// <param name="components">照这张清单来，里面那一颗单独设过的用它；不给就是平常的样子。</param>
        public static Entity Fill(GameState state, Entity shell, int piece, Blueprint components = null)
        {
            var held = Lifecycle.Create(state, piece, Unit.Nowhere, default, components);
            ref var container = ref state.World.Get<Container>(shell);
            container.Piece = PieceRef.To(piece);
            container.Held = held;
            return held;
        }

        /// <summary>壳里参与匹配的那一颗。没有壳、没有勾、是空的，都是 None。</summary>
        public static Entity Matching(World world, Entity shell)
            => world.TryGet(shell, out Container container) && container.Matches == YesNo.Yes ? container.Held : Entity.None;

        /// <summary>壳离场了，里面的跟着没有，一层一层都是。它没有上过棋盘，不用记事件。</summary>
        public static void Discard(GameState state, Entity shell)
        {
            if (!state.World.TryGet(shell, out Container container) || container.Held.IsNone) return;
            Discard(state, container.Held);
            state.World.Destroy(container.Held);
        }
    }
}
