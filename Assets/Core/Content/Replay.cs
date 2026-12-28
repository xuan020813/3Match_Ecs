using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>一局的录像：用哪份内容、哪个种子、带着哪些 key、送了哪些棋子开的局，玩家每一步做了什么。</summary>
    public sealed class Replay
    {
        public int RulesVersion;
        public string ContentVersion;
        public string Level;
        public ulong Seed;
        /// <summary>开局带着的 key，排好了先后，没有重复。</summary>
        public IReadOnlyList<string> Keys = new string[0];
        /// <summary>连胜奖励和备战道具各送了哪几颗，写的是棋子的编号，先后就是放的先后。见 <see cref="GameConfig.WithGifts"/>。</summary>
        public IReadOnlyList<string> Streak = new string[0], PreBoosts = new string[0];
        public readonly List<ReplayStep> Steps = new List<ReplayStep>();

        /// <summary>送了什么，从 <paramref name="config"/> 的关卡数据里看。</summary>
        public static Replay Start(GameConfig config, ulong seed, IEnumerable<string> keys = null) => new Replay
        {
            RulesVersion = BoardRunner.RulesVersion,
            ContentVersion = config.Version,
            Level = config.Level.Id,
            Seed = seed,
            Keys = Sorted(keys ?? new string[0]),
            Streak = config.Level.StreakGifts.Select(piece => config.Pieces[piece].Id).ToArray(),
            PreBoosts = config.Level.PreBoosts.Select(piece => config.Pieces[piece].Id).ToArray(),
        };

        /// <summary>带的是不是这几个 key，先后和重复都不算。</summary>
        public bool HasKeys(IEnumerable<string> keys) => Keys.SequenceEqual(Sorted(keys));

        static string[] Sorted(IEnumerable<string> keys) => keys.Distinct().OrderBy(key => key, StringComparer.Ordinal).ToArray();

        public void Add(PlayerInput input, ulong checksum) => Steps.Add(new ReplayStep(input, checksum));

        /// <summary>开局没有送的就不写那一行。每一步写成一行：<c>swap 从 到 校验码</c>，<c>click 格 校验码</c>，用道具是 <c>use 编号 校验码</c>，选了一格、两格的写在编号后面；买步是 <c>buy 步数 校验码</c>，送的棋子写在步数后面。</summary>
        public string ToJson()
        {
            var steps = new JArray();
            foreach (var step in Steps)
                steps.Add(Write(step.Input) + " " + Checksum.Format(step.Checksum));
            var root = new JObject
            {
                ["rules"] = RulesVersion,
                ["content"] = ContentVersion,
                ["level"] = Level,
                ["seed"] = Seed.ToString(CultureInfo.InvariantCulture),
                ["keys"] = new JArray(Keys),
            };
            if (Streak.Count > 0) root["streak"] = new JArray(Streak);
            if (PreBoosts.Count > 0) root["preBoosts"] = new JArray(PreBoosts);
            root["steps"] = steps;
            return root.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";
        }

        static string Write(PlayerInput input)
        {
            switch (input.Kind)
            {
                case InputKind.Swap: return "swap " + input.From + " " + input.To;
                case InputKind.Click: return "click " + input.From;
                case InputKind.Buy: return string.Join(" ", input.Gifts.Prepend("buy " + input.Moves));
                default: return "use " + input.Booster + (input.From < 0 ? "" : " " + input.From) + (input.To == input.From ? "" : " " + input.To);
            }
        }

        /// <summary>内容不可信，格式不对一律抛 <see cref="FormatException"/>。</summary>
        public static Replay Parse(string json)
        {
            try
            {
                var root = JObject.Parse(json);
                var replay = new Replay
                {
                    RulesVersion = (int)root["rules"],
                    ContentVersion = (string)root["content"],
                    Level = (string)root["level"] ?? throw new FormatException("没有写关卡"),
                    Seed = ulong.Parse((string)root["seed"], NumberStyles.None, CultureInfo.InvariantCulture),
                    Keys = Sorted(((JArray)root["keys"]).Select(ParseText)),
                    Streak = Gifts("streak"),
                    PreBoosts = Gifts("preBoosts"),
                };
                foreach (var step in (JArray)root["steps"]) replay.Steps.Add(ParseStep((string)step));
                return replay;

                string[] Gifts(string name) => root.TryGetValue(name, out var gifts) ? ((JArray)gifts).Select(ParseText).ToArray() : new string[0];
            }
            catch (Exception e) when (!(e is FormatException))
            {
                throw new FormatException("录像读不了：" + e.Message, e);
            }
        }

        static string ParseText(JToken text) => text.Type == JTokenType.String ? (string)text : throw new FormatException("这里要写文字：" + text);

        static ReplayStep ParseStep(string text)
        {
            var parts = text.Split(' ');
            int Cell(int i) => int.Parse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture);
            ulong Sum(int i) => ulong.Parse(parts[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            if (parts.Length == 4 && parts[0] == "swap") return new ReplayStep(PlayerInput.Swap(Cell(1), Cell(2)), Sum(3));
            if (parts.Length == 3 && parts[0] == "click") return new ReplayStep(PlayerInput.Click(Cell(1)), Sum(2));
            if (parts.Length >= 3 && parts.Length <= 5 && parts[0] == "use")
                return new ReplayStep(PlayerInput.Use(parts[1], parts.Length > 3 ? Cell(2) : -1, parts.Length > 4 ? Cell(3) : -1), Sum(parts.Length - 1));
            if (parts.Length >= 3 && parts[0] == "buy") return new ReplayStep(PlayerInput.Buy(Cell(1), parts.Skip(2).Take(parts.Length - 3).ToArray()), Sum(parts.Length - 1));
            throw new FormatException("看不懂这一步：" + text);
        }
    }

    public readonly struct ReplayStep
    {
        public ReplayStep(PlayerInput input, ulong checksum) { Input = input; Checksum = checksum; }
        public readonly PlayerInput Input;
        /// <summary>客户端走完这一步后的盘面校验码。只用来找两边从哪一步开始不同，不作为结果。</summary>
        public readonly ulong Checksum;
    }
}
