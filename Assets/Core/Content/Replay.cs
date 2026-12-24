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
    /// <summary>一局的录像：用哪份内容、哪个种子、带着哪些 key 开的局，玩家每一步做了什么。</summary>
    public sealed class Replay
    {
        public int RulesVersion;
        public string ContentVersion;
        public string Level;
        public ulong Seed;
        /// <summary>开局带着的 key，排好了先后，没有重复。</summary>
        public IReadOnlyList<string> Keys = new string[0];
        public readonly List<ReplayStep> Steps = new List<ReplayStep>();

        public static Replay Start(GameConfig config, ulong seed, IEnumerable<string> keys = null) => new Replay
        {
            RulesVersion = BoardRunner.RulesVersion,
            ContentVersion = config.Version,
            Level = config.Level.Id,
            Seed = seed,
            Keys = Sorted(keys ?? new string[0]),
        };

        /// <summary>带的是不是这几个 key，先后和重复都不算。</summary>
        public bool HasKeys(IEnumerable<string> keys) => Keys.SequenceEqual(Sorted(keys));

        static string[] Sorted(IEnumerable<string> keys) => keys.Distinct().OrderBy(key => key, StringComparer.Ordinal).ToArray();

        public void Add(PlayerInput input, ulong checksum) => Steps.Add(new ReplayStep(input, checksum));

        /// <summary>每一步写成一行：<c>swap 从 到 校验码</c> 或 <c>click 格 校验码</c>。</summary>
        public string ToJson()
        {
            var steps = new JArray();
            foreach (var step in Steps)
                steps.Add((step.Input.Kind == InputKind.Swap ? "swap " + step.Input.From + " " + step.Input.To : "click " + step.Input.From)
                          + " " + Checksum.Format(step.Checksum));
            return new JObject
            {
                ["rules"] = RulesVersion,
                ["content"] = ContentVersion,
                ["level"] = Level,
                ["seed"] = Seed.ToString(CultureInfo.InvariantCulture),
                ["keys"] = new JArray(Keys),
                ["steps"] = steps,
            }.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";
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
                    Keys = Sorted(((JArray)root["keys"]).Select(ParseKey)),
                };
                foreach (var step in (JArray)root["steps"]) replay.Steps.Add(ParseStep((string)step));
                return replay;
            }
            catch (Exception e) when (!(e is FormatException))
            {
                throw new FormatException("录像读不了：" + e.Message, e);
            }
        }

        static string ParseKey(JToken key) => key.Type == JTokenType.String ? (string)key : throw new FormatException("看不懂这个 key：" + key);

        static ReplayStep ParseStep(string text)
        {
            var parts = text.Split(' ');
            int Cell(int i) => int.Parse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture);
            ulong Sum(int i) => ulong.Parse(parts[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            if (parts.Length == 4 && parts[0] == "swap") return new ReplayStep(PlayerInput.Swap(Cell(1), Cell(2)), Sum(3));
            if (parts.Length == 3 && parts[0] == "click") return new ReplayStep(PlayerInput.Click(Cell(1)), Sum(2));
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
