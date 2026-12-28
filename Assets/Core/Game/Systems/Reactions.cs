using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>在某些时刻作出反应的系统。关心哪个时刻，就实现下面哪个接口，再登记到 <see cref="GameSystems"/>。</summary>
    public interface IReaction { }

    /// <summary>棋子刚上场，组件都已就位。装在别的棋子里的，造好时就通知，这时还不在棋盘上；露出来时不再通知。</summary>
    public interface IOnSpawned : IReaction { void OnSpawned(GameState state, Entity entity); }

    /// <summary>玩家点了这个棋子。只能发起攻击，不能直接改局面：没有任何攻击就算点了没反应。</summary>
    public interface IOnClicked : IReaction { void OnClicked(GameState state, Entity entity); }

    /// <summary>玩家把这个棋子换到了新位置。两个棋子各通知一次；组合成了新棋子就不通知。只能发起攻击，不能直接改局面：换了没有效果时要原样退回。</summary>
    public interface IOnSwapped : IReaction { void OnSwapped(GameState state, Entity entity, Entity other); }

    /// <summary>
    /// 挨打前：这一下打不打得动它。匹配、攻击、寻路选终点都来问，所以只能看，不能改局面。有一个说打不动，就打不动。
    /// 自己触发的那一下不问。
    /// </summary>
    public interface IGuard : IReaction { bool CanHurt(GameState state, Entity entity, DamageKinds kind, Colors color); }

    /// <summary>
    /// 挨打后：已经扣了血，还没有看是不是打空了，所以打死它的那一下也算。
    /// 同一次攻击对同一个棋子只通知一次；带「按格受伤」的，每格一次。
    /// </summary>
    public interface IOnHurt : IReaction { void OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell); }

    /// <summary>打空时：血量到 0，还没有死亡。返回 true 就留下：血量还是 0 的不再挨打，直到有人给它回血，或者让它死亡。</summary>
    public interface IOnEmptied : IReaction { bool OnEmptied(GameState state, Entity entity); }

    /// <summary>
    /// 棋子死亡：已经从棋盘上拿走，格子空出来了，组件都还在。离场不算死亡，不会通知。
    /// 这时能发起攻击，也能在它自己那一格放出别的；往别处放出的，等「一轮打完」再放，免得打到一半换掉正要挨打的。
    /// </summary>
    public interface IOnDied : IReaction { void OnDied(GameState state, Entity entity); }

    /// <summary>
    /// 报数：有棋子被消除、扣了血、挨了打、到了出口、拿出了藏着的东西、被吃掉，每次报一笔。关卡目标、收集都听它，不各数各的。开局里发生的不报。
    /// <para>这时多半正结算到一半：同一次攻击还要接着打别的棋子，这一颗后面也还有挨打后、打空时、死亡要通知。
    /// 所以只能看，把数记到自己的数据里，或者发起攻击，它排在队尾。不能放出、变成、搬动、回血、换色，也不能让谁死亡或离场。</para>
    /// <para>数够了要改棋盘，就先记下来，等「一轮打完」再做。「一轮打完」「每次下落结束」「第一次下落结束」「回合结束」里又报了数，都会再来一次「一轮打完」，不会漏掉。</para>
    /// <para>先报数，再通知挨打后、死亡，所以在那些时刻看到的数已经算上了这一下。同一次玩家操作里报的，<see cref="GameState.StepCount"/> 都一样，下一次操作就不同。</para>
    /// </summary>
    public interface IOnCounted : IReaction { void OnCounted(GameState state, in Counted counted); }

    /// <summary>匹配合成出了一颗，已经放在棋盘上。只能看，不能改局面。两颗组合成的、彩球变出来的、送的都不通知。</summary>
    public interface IOnMerged : IReaction { void OnMerged(GameState state, Entity made); }

    /// <summary>一轮打完：匹配、爆炸、寻路都结算完了，还没有下落。又发起了攻击，或者又报了数，就再来一次。</summary>
    public interface IOnAttacksDone : IReaction { void OnAttacksDone(GameState state); }

    /// <summary>
    /// 每次下落结束：已经补充完，还没有看有没有新的匹配。什么都没掉也来，所以一次操作里会来好几次，开局没有。
    /// 动了棋盘就返回 true，会接着算，落完再来一次；没动一定要返回 false，不然停不下来。
    /// <para>第一次下落时先来这里，全都做完才轮到「第一次下落结束」；那里动过棋盘又落了一次，就再来这里。最后一次在「回合结束」前面，回合结束引起的下落也来。</para>
    /// </summary>
    public interface IOnFallen : IReaction { bool OnFallen(GameState state); }

    /// <summary>玩家这次操作的第一次下落结束：已经补充完，还没有看有没有新的匹配。每次操作只有一次，开局没有。</summary>
    public interface IOnFirstFall : IReaction { void OnFirstFall(GameState state); }

    /// <summary>回合结束：玩家这次操作引起的全都停下来了。做完又有东西要打、要落，就接着算到停。每次操作只有一次，开局没有。</summary>
    public interface IOnTurnEnd : IReaction { void OnTurnEnd(GameState state); }

    /// <summary>
    /// 目标完成时：一条关卡目标刚满足。这一轮都打完了，听「一轮打完」的也都做完了，还没有下落；落下来以后才满足的，等棋盘停下来就通知，在「回合结束」前面。
    /// <para>这时能放出、变成、搬动，能让谁死亡或离场，也能发起攻击，都会接着算到停。这一步还没有算完，所以不等于赢了。</para>
    /// <para>几条同时满足，照关卡里写的先后，每条通知一次。写了数量的，整局只有一次；「清除全部」的又多出来就不算完成，再清完会再通知一次。
    /// 开局就满足的，玩家第一次操作时通知。通知以后才上场的，自己看 <see cref="GameState.Goals"/>。</para>
    /// </summary>
    public interface IOnGoalDone : IReaction { void OnGoalDone(GameState state, in Goal goal); }

    /// <summary>
    /// 还会放出几颗：这一颗以后会放出几颗 <c>piece</c>，只算 <c>colors</c> 里的颜色，None 是都算。放出来的还会再放出别的，要一直算到底。没有系统答就是 0。只能看，不能改局面。
    /// <para>「清除全部」的目标把它们先算进去，放出来时总数就不变；开局算不准的不要算，放出来以后总数自己会变多。寻路也靠它知道，打这一颗能推进目标。</para>
    /// <para>里面装着的那一颗，如果本来就是一个活着的实体，已经数过了，不要再算。</para>
    /// </summary>
    public interface IYields : IReaction { int YieldOf(GameState state, Entity entity, int piece, Colors colors); }

    /// <summary>把每个时刻分给关心它的系统，先后就是登记的先后。</summary>
    sealed class Reactions
    {
        readonly IOnSpawned[] spawned;
        readonly IOnClicked[] clicked;
        readonly IOnSwapped[] swapped;
        readonly IOnDied[] died;
        readonly IGuard[] guards;
        readonly IOnHurt[] hurt;
        readonly IOnEmptied[] emptied;
        readonly IOnCounted[] counted;
        readonly IOnMerged[] merged;
        readonly IOnAttacksDone[] attacksDone;
        readonly IOnFallen[] fallen;
        readonly IOnFirstFall[] firstFall;
        readonly IOnTurnEnd[] turnEnd;
        readonly IOnGoalDone[] goalDone;
        readonly IYields[] yields;

        public Reactions(IReadOnlyList<IReaction> systems)
        {
            spawned = systems.OfType<IOnSpawned>().ToArray();
            clicked = systems.OfType<IOnClicked>().ToArray();
            swapped = systems.OfType<IOnSwapped>().ToArray();
            died = systems.OfType<IOnDied>().ToArray();
            guards = systems.OfType<IGuard>().ToArray();
            hurt = systems.OfType<IOnHurt>().ToArray();
            emptied = systems.OfType<IOnEmptied>().ToArray();
            counted = systems.OfType<IOnCounted>().ToArray();
            merged = systems.OfType<IOnMerged>().ToArray();
            attacksDone = systems.OfType<IOnAttacksDone>().ToArray();
            fallen = systems.OfType<IOnFallen>().ToArray();
            firstFall = systems.OfType<IOnFirstFall>().ToArray();
            turnEnd = systems.OfType<IOnTurnEnd>().ToArray();
            goalDone = systems.OfType<IOnGoalDone>().ToArray();
            yields = systems.OfType<IYields>().ToArray();
        }

        public void Spawned(GameState state, Entity entity) { foreach (var system in spawned) system.OnSpawned(state, entity); }
        public void Clicked(GameState state, Entity entity) { foreach (var system in clicked) system.OnClicked(state, entity); }
        public void Swapped(GameState state, Entity entity, Entity other) { foreach (var system in swapped) system.OnSwapped(state, entity, other); }
        public void Died(GameState state, Entity entity) { foreach (var system in died) system.OnDied(state, entity); }
        public void Hurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell) { foreach (var system in hurt) system.OnHurt(state, entity, attack, kind, cell); }
        public void Counted(GameState state, in Counted count) { foreach (var system in counted) system.OnCounted(state, count); }
        public void Merged(GameState state, Entity made) { foreach (var system in merged) system.OnMerged(state, made); }
        public void AttacksDone(GameState state) { foreach (var system in attacksDone) system.OnAttacksDone(state); }

        public bool CanHurt(GameState state, Entity entity, DamageKinds kind, Colors color)
        {
            foreach (var guard in guards) if (!guard.CanHurt(state, entity, kind, color)) return false;
            return true;
        }

        /// <summary>有没有系统要它留下。每个都通知到。</summary>
        public bool Emptied(GameState state, Entity entity)
        {
            bool stays = false;
            foreach (var system in emptied) stays |= system.OnEmptied(state, entity);
            return stays;
        }

        /// <summary>有没有系统动了棋盘。每个都通知到。</summary>
        public bool Fallen(GameState state)
        {
            bool changed = false;
            foreach (var system in fallen) changed |= system.OnFallen(state);
            return changed;
        }

        /// <summary>没有系统关心就返回 false，局面一定没有变。</summary>
        public bool FirstFall(GameState state)
        {
            foreach (var system in firstFall) system.OnFirstFall(state);
            return firstFall.Length > 0;
        }

        /// <summary>没有系统关心就返回 false，局面一定没有变。</summary>
        public bool TurnEnd(GameState state)
        {
            foreach (var system in turnEnd) system.OnTurnEnd(state);
            return turnEnd.Length > 0;
        }

        /// <summary>没有系统关心就返回 false，局面一定没有变。</summary>
        public bool GoalDone(GameState state, in Goal goal)
        {
            foreach (var system in goalDone) system.OnGoalDone(state, goal);
            return goalDone.Length > 0;
        }

        /// <summary>几个系统都会放的，加在一起。</summary>
        public int YieldOf(GameState state, Entity entity, int piece, Colors colors)
        {
            int count = 0;
            foreach (var system in yields) count += system.YieldOf(state, entity, piece, colors);
            return count;
        }
    }
}
