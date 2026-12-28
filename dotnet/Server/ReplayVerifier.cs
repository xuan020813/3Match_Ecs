using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Game;

namespace Match3.Server
{
    public enum Verdict
    {
        /// <summary>每一步都合法，结果以这里算出来的为准。</summary>
        Valid,
        UnknownLevel,
        /// <summary>规则或内容的版本和后端不同，没法校验。</summary>
        WrongVersion,
        /// <summary>录像里开局带的 key，和后端认为该带的不同。</summary>
        WrongKeys,
        /// <summary>录像里开局送的，和后端认为该送的不同，或者是不能送的。</summary>
        WrongGifts,
        IllegalStep,
    }

    public sealed class Verification
    {
        public Verdict Verdict { get; init; }
        /// <summary>出问题的是第几步，从 1 数起；0 是还没开始走。</summary>
        public int Step { get; init; }
        public string Detail { get; init; } = "";
        /// <summary>从第几步开始，客户端的盘面校验码和这里不同；没有不同就是 null。</summary>
        public int? DifferentFrom { get; init; }
        public Outcome Outcome { get; init; }
        public int MovesLeft { get; init; }
        public ulong Checksum { get; init; }
        /// <summary>收集活动的每种目标收集到了几个，重算出来的。只有叫它数的才有；录像有效、而且过关了才能用。</summary>
        public IReadOnlyDictionary<ActivityTarget, int> Activity { get; init; } = new Dictionary<ActivityTarget, int>();
    }

    /// <summary>用同一份核心把一局重算一遍。</summary>
    public sealed class ReplayVerifier
    {
        readonly ContentPack content;
        public ReplayVerifier(ContentPack content) { this.content = content; }

        /// <summary>
        /// 正式接入时，关卡和种子要用后端开局时记下的，不能信客户端传来的；录像里的只适合离线核对。
        /// </summary>
        /// <param name="keys">后端自己判断这一局该带哪些 key，例如查它存的连胜。不给就信录像里的，只适合离线核对。</param>
        /// <param name="streak">后端自己判断这一局该送哪些连胜奖励，写棋子的编号；没有该送的要给空的，不能不给。不给就信录像里的，也只适合离线核对。先后不算。</param>
        /// <param name="preBoosts">玩家这一局用掉了哪些备战道具，同上。</param>
        /// <param name="activity">玩家进关时参加的收集活动，各要收集什么。没有就不给。</param>
        public Verification Verify(Replay replay, IReadOnlyCollection<string> keys = null, IReadOnlyCollection<string> streak = null, IReadOnlyCollection<string> preBoosts = null,
            IReadOnlyCollection<ActivityTarget> activity = null)
        {
            if (!content.TryGetLevel(replay.Level, out var config))
                return new Verification { Verdict = Verdict.UnknownLevel, Detail = "没有关卡 " + replay.Level };
            if (replay.RulesVersion != BoardRunner.RulesVersion)
                return new Verification { Verdict = Verdict.WrongVersion, Detail = "规则版本是 " + replay.RulesVersion + "，后端是 " + BoardRunner.RulesVersion };
            if (replay.ContentVersion != config.Version)
                return new Verification { Verdict = Verdict.WrongVersion, Detail = "内容版本是 " + replay.ContentVersion + "，后端是 " + config.Version };

            if (keys != null && !replay.HasKeys(keys))
                return new Verification { Verdict = Verdict.WrongKeys, Detail = "开局带的 key 是 [" + string.Join("、", replay.Keys) + "]，后端是 [" + string.Join("、", keys) + "]" };

            if (WrongGifts(config, "连胜奖励", replay.Streak, streak) is string wrongStreak) return new Verification { Verdict = Verdict.WrongGifts, Detail = wrongStreak };
            if (WrongGifts(config, "备战道具", replay.PreBoosts, preBoosts) is string wrongBoosts) return new Verification { Verdict = Verdict.WrongGifts, Detail = wrongBoosts };

            var runner = new BoardRunner();
            var state = runner.NewGame(config.WithGifts(replay.Streak, replay.PreBoosts).WithActivity(activity?.ToArray() ?? Array.Empty<ActivityTarget>()), replay.Seed, replay.Keys);
            int? differentFrom = null;
            for (int i = 0; i < replay.Steps.Count; i++)
            {
                var result = runner.Step(state, replay.Steps[i].Input);
                if (!result.Legal)
                    return Finish(state, Verdict.IllegalStep, i + 1, differentFrom, replay.Steps[i].Input + "：" + result.Reject);
                if (differentFrom == null && result.Checksum != replay.Steps[i].Checksum) differentFrom = i + 1;
            }
            return Finish(state, Verdict.Valid, replay.Steps.Count, differentFrom);
        }

        /// <summary>送得不对的，说清楚哪里不对；对的就是 null。</summary>
        static string WrongGifts(GameConfig config, string name, IReadOnlyList<string> gifts, IReadOnlyCollection<string> expected)
        {
            if (expected != null && !Sorted(gifts).SequenceEqual(Sorted(expected)))
                return name + "是 [" + string.Join("、", gifts) + "]，后端是 [" + string.Join("、", expected) + "]";
            var refused = gifts.FirstOrDefault(id => !config.CanGive(id));
            return refused == null ? null : name + "里有不能送的 " + refused;

            static IEnumerable<string> Sorted(IEnumerable<string> ids) => ids.OrderBy(id => id, StringComparer.Ordinal);
        }

        static Verification Finish(GameState state, Verdict verdict, int step, int? differentFrom, string detail = "") => new Verification
        {
            Verdict = verdict,
            Step = step,
            Detail = detail,
            DifferentFrom = differentFrom,
            Outcome = state.Outcome,
            MovesLeft = state.MovesLeft,
            Checksum = state.Checksum(),
            Activity = state.Activity(),
        };
    }
}
