using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>在某些时刻作出反应的系统。关心哪个时刻，就实现下面哪个接口，再登记到 <see cref="GameSystems"/>。</summary>
    public interface IReaction { }

    /// <summary>棋子刚上场，组件都已就位。</summary>
    public interface IOnSpawned : IReaction { void OnSpawned(GameState state, Entity entity); }

    /// <summary>玩家点了这个棋子。只能发起攻击，不能直接改局面：没有任何攻击就算点了没反应。</summary>
    public interface IOnClicked : IReaction { void OnClicked(GameState state, Entity entity); }

    /// <summary>玩家把这个棋子换到了新位置。两个棋子各通知一次；组合成了新棋子就不通知。只能发起攻击，不能直接改局面：换了没有效果时要原样退回。</summary>
    public interface IOnSwapped : IReaction { void OnSwapped(GameState state, Entity entity, Entity other); }

    /// <summary>棋子死亡，还没有从棋盘上拿走。离场不算死亡，不会通知。</summary>
    public interface IOnDied : IReaction { void OnDied(GameState state, Entity entity); }

    /// <summary>把每个时刻分给关心它的系统，先后就是登记的先后。</summary>
    sealed class Reactions
    {
        readonly IOnSpawned[] spawned;
        readonly IOnClicked[] clicked;
        readonly IOnSwapped[] swapped;
        readonly IOnDied[] died;

        public Reactions(IReadOnlyList<IReaction> systems)
        {
            spawned = systems.OfType<IOnSpawned>().ToArray();
            clicked = systems.OfType<IOnClicked>().ToArray();
            swapped = systems.OfType<IOnSwapped>().ToArray();
            died = systems.OfType<IOnDied>().ToArray();
        }

        public void Spawned(GameState state, Entity entity) { foreach (var system in spawned) system.OnSpawned(state, entity); }
        public void Clicked(GameState state, Entity entity) { foreach (var system in clicked) system.OnClicked(state, entity); }
        public void Swapped(GameState state, Entity entity, Entity other) { foreach (var system in swapped) system.OnSwapped(state, entity, other); }
        public void Died(GameState state, Entity entity) { foreach (var system in died) system.OnDied(state, entity); }
    }
}
