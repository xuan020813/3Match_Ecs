using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 开局摆棋子。先摆好、落稳、补满，再看玩家真正会看到的盘面：颜色没有指定的反复换色，直到没有连成形状的，而且至少有一步能走。
    /// 关卡指定的颜色一律不动，所以指定的几个自己连成了形状，开局照样会消掉。
    /// </summary>
    sealed class OpeningSystem
    {
        /// <summary>换色最多看几遍，走不了时最多重抽几次。平常一两遍就好，只有颜色太少、地方太小的关才会用完，那就随它去。</summary>
        const int MaxPasses = 50, MaxDraws = 20;

        readonly FallSystem fall;
        readonly RefillSystem refill;
        readonly ActionSystem action;
        readonly HashSet<Entity> chosen = new HashSet<Entity>();   // 关卡指定了颜色的
        readonly List<(Entity Entity, Entity Shell)> loose = new List<(Entity, Entity)>();   // 颜色可以换的；装在壳里的，看壳在哪一格，不然就是它自己

        public OpeningSystem(FallSystem fall, RefillSystem refill, ActionSystem action)
        {
            this.fall = fall;
            this.refill = refill;
            this.action = action;
        }

        public void Run(GameState state)
        {
            Lay(state);
            foreach (int cell in state.Config.Level.RandomCells) Lifecycle.Spawn(state, RefillSystem.PickPiece(state), cell);
            fall.Run(state);
            refill.Run(state);

            FindLoose(state);
            for (int draw = 1; AvoidMatches(state) && loose.Count > 0 && draw < MaxDraws && !action.AnyMove(state); draw++)
                foreach (var (entity, _) in loose) ColorSystem.Draw(state, entity);
        }

        /// <summary>只放关卡指定的。</summary>
        public void Lay(GameState state)
        {
            chosen.Clear();
            foreach (var placement in state.Config.Level.Placements)
            {
                var components = state.Config.Pieces[placement.Piece].Components.With(placement.Openings);
                var entity = Lifecycle.Spawn(state, placement.Piece, placement.Cell, components: components);
                Arrange(state, entity, components, placement.Openings);
            }
        }

        /// <summary>记下它的颜色是不是指定的，再把里面的照关卡写的装进去，里面的里面也一样。</summary>
        void Arrange(GameState state, Entity entity, Blueprint components, IReadOnlyList<Opening> openings)
        {
            if (components.TryGet(out PieceColor color) && color.Value != Colors.None) chosen.Add(entity);
            foreach (var opening in openings)
            {
                if (opening.Field.Component.Type != typeof(Container) || !state.World.Has<Container>(entity)) continue;
                int piece = ((PieceRef)opening.Value).Index;
                var inside = state.Config.Pieces[piece].Components.With(opening.Inner);
                Arrange(state, ContainerSystem.Fill(state, entity, piece, inside), inside, opening.Inner);
            }
        }

        /// <summary>颜色没有指定，这一关里又不止一种可选。</summary>
        void FindLoose(GameState state)
        {
            loose.Clear();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                if (!unit.OnBoard || unit.Layer != Layer.Main) continue;
                if (IsLoose(state, entity)) loose.Add((entity, entity));
                var held = ContainerSystem.Matching(state.World, entity);
                if (!held.IsNone && IsLoose(state, held)) loose.Add((held, entity));
            }
        }

        bool IsLoose(GameState state, Entity entity)
        {
            if (chosen.Contains(entity) || !state.World.TryGet(entity, out PieceColor color)) return false;
            if (state.World.Has<ColorHit>(entity)) return false;   // 它的颜色要和次数对得上，已经定好了
            return (ColorSystem.Allowed(state, color) & ~color.Value) != Colors.None;
        }

        /// <summary>连成形状的都换一种颜色，换完从头再看，因为后换的可能又和前面的连上。全都不连了返回 true。</summary>
        bool AvoidMatches(GameState state)
        {
            for (int pass = 0; pass < MaxPasses; pass++)
            {
                bool clean = true;
                foreach (var (entity, shell) in loose)
                {
                    int cell = state.World.Get<Unit>(shell).Cell;
                    if (!MatchSystem.MatchesAt(state, cell)) continue;
                    clean = false;
                    Recolor(state, entity, cell);
                }
                if (clean) return true;
            }
            return false;
        }

        /// <summary>先找换了就不再连的；怎么换都连，才随便换一种，留给下一遍。</summary>
        static void Recolor(GameState state, Entity entity, int cell)
        {
            ref var color = ref state.World.Get<PieceColor>(entity);
            var others = ColorSystem.Allowed(state, color) & ~color.Value;
            for (var left = others; left != Colors.None; left &= ~color.Value)
            {
                color.Value = (Colors)state.Rng.PickBit((int)left);
                if (!MatchSystem.MatchesAt(state, cell)) return;
            }
            color.Value = (Colors)state.Rng.PickBit((int)others);
        }
    }
}
