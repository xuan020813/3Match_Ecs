using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Match3.Ecs;
using Match3.Game;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>参数在文件里怎么写、怎么读：整数、true 或 false、选项的名字、可以多选的一串名字，「十字 3」这样的范围，排好先后的「终点规则」，每种颜色各几次，棋子的编号，没有选就是 null，还有一串棋子的编号，和「不变」「离场」或者变成哪种棋子。</summary>
    static class FieldCodec
    {
        /// <summary>读不出来时返回 false，<paramref name="problem"/> 说明应该怎么写。</summary>
        /// <param name="one">可以多选的枚举，在这里只能选一个。</param>
        /// <param name="except">枚举里不能选的那一项。</param>
        /// <param name="ids">全部棋子的编号，<see cref="PieceRef"/> 和 <see cref="PieceSet"/> 照它找。</param>
        public static bool TryRead(JToken token, Type type, out object value, out string problem, int min = int.MinValue, int max = int.MaxValue, bool one = false, int except = Labels.All, IReadOnlyList<string> ids = null)
        {
            value = null;
            problem = null;
            if (type == typeof(int))
            {
                if (TryReadInt(token, min, max, out int number)) { value = number; return true; }
                problem = "要写整数" + (min > int.MinValue ? "，不小于 " + min : "") + (max < int.MaxValue ? "，不大于 " + max : "");
                return false;
            }
            if (type == typeof(YesNo))
            {
                if (token.Type == JTokenType.Boolean) { value = (bool)token ? YesNo.Yes : YesNo.No; return true; }
                problem = "要写 true 或 false";
                return false;
            }
            if (type == typeof(Area))
            {
                if (token.Type == JTokenType.String && TryReadArea((string)token, out var area)) { value = area; return true; }
                problem = "要写成 " + string.Join("、", Labels.Of(typeof(AreaShape)).Select(l => new Area((AreaShape)l.Value, 3).ToString())) + " 这样";
                return false;
            }
            if (type == typeof(SeekOrder))
            {
                if (token is JArray list && TryReadOrder(list, out var order)) { value = order; return true; }
                problem = "要写成一串，排在前面的先比，每项最多写一次，能选的有：" + string.Join("、", Labels.Of(typeof(SeekRule)).Select(l => l.Name));
                return false;
            }
            if (type == typeof(PieceRef))
            {
                int at = IndexOf(token, ids);
                if (at >= 0 || token.Type == JTokenType.Null) { value = PieceRef.To(at); return true; }
                problem = "没有「" + token + "」这个棋子。不选就写 null，能选的有：" + string.Join("、", ids);
                return false;
            }
            if (type == typeof(Fate))
            {
                string text = token.Type == JTokenType.String ? (string)token : null;
                int at = IndexOf(token, ids);
                value = text == Fate.LeavesName ? Fate.Leaves : Fate.Turns(PieceRef.To(at));
                if (at >= 0 || text == Fate.LeavesName || text == Fate.StaysName) return true;
                problem = "要写「" + Fate.StaysName + "」「" + Fate.LeavesName + "」，或者变成哪种棋子，能选的有：" + string.Join("、", ids);
                return false;
            }
            if (type == typeof(PieceSet))
            {
                var chosen = (token as JArray)?.Select(id => IndexOf(id, ids)).ToList();
                if (chosen != null && chosen.Count > 0 && !chosen.Contains(-1) && chosen.Distinct().Count() == chosen.Count) { value = PieceSet.Of(chosen.Select(PieceRef.To)); return true; }
                problem = "要写成一串棋子的编号，至少一个，每个最多写一次，能选的有：" + string.Join("、", ids);
                return false;
            }
            if (type == typeof(ColorCounts))
            {
                if (token is JObject counts && TryReadCounts(counts, out var read)) { value = read; return true; }
                problem = "要写成 { \"红\": 2, \"蓝\": 1 } 这样，至少一种，次数不小于 1，能选的有：" + string.Join("、", Labels.Of(typeof(Colors)).Select(l => l.Name));
                return false;
            }
            if (type.IsEnum)
            {
                var labels = Labels.Of(type, except);
                bool many = !one && type.GetCustomAttribute<FlagsAttribute>() != null;
                var names = !many ? new[] { token } : token is JArray array ? array.ToArray() : null;
                if (names != null && names.Length > 0 && TryReadNames(names, labels, out int bits)) { value = Enum.ToObject(type, bits); return true; }
                problem = (!many ? "能选的有：" : names?.Length == 0 ? "至少要选一个：" : "要写成一串，能选的有：") + string.Join("、", labels.Select(l => l.Name));
                return false;
            }
            throw new NotSupportedException("还没有写 " + type.Name + " 类型的参数怎么读。");
        }

        /// <summary>可以多选的枚举，在这里只写一种。</summary>
        public static bool TryReadOne<T>(JToken token, out T value, out string problem) where T : Enum
        {
            bool read = TryRead(token, typeof(T), out object boxed, out problem, one: true);
            value = read ? (T)boxed : default;
            return read;
        }

        /// <summary>只认整数：带小数点的、超出范围的都不算。</summary>
        public static bool TryReadInt(JToken token, int min, int max, out int value)
        {
            value = min;
            if (!(token is JValue json && json.Value is long number) || number < min || number > max) return false;
            value = (int)number;
            return true;
        }

        /// <summary>宽 x 高，两个都是正整数。</summary>
        public static bool TryReadSize(string text, out int width, out int height)
        {
            width = height = 0;
            var parts = (text ?? "").Split('x');
            return parts.Length == 2 && TryReadPositive(parts[0], out width) && TryReadPositive(parts[1], out height);
        }

        /// <summary>形状的名字，有大小的后面再空一格写大小。</summary>
        static bool TryReadArea(string text, out Area area)
        {
            var parts = text.Split(' ');
            int at = Labels.Of(typeof(AreaShape)).FindIndex(l => l.Name == parts[0]);
            area = new Area((AreaShape)Math.Max(at, 0));
            return at >= 0 && (area.HasSize ? parts.Length == 2 && TryReadPositive(parts[1], out area.Size) : parts.Length == 1);
        }

        static bool TryReadOrder(JArray names, out SeekOrder order)
        {
            var rules = new List<SeekRule>();
            order = default;
            foreach (var name in names)
            {
                if (!TryReadNames(new[] { name }, Labels.Of(typeof(SeekRule)), out int rule) || rules.Contains((SeekRule)rule)) return false;
                rules.Add((SeekRule)rule);
            }
            order = new SeekOrder(rules);
            return true;
        }

        static bool TryReadCounts(JObject json, out ColorCounts counts)
        {
            counts = default;
            foreach (var one in json.Properties())
            {
                if (!TryReadNames(new JToken[] { one.Name }, Labels.Of(typeof(Colors)), out int color) || !TryReadInt(one.Value, 1, int.MaxValue, out int count)) return false;
                counts[(Colors)color] = count;
            }
            return json.Count > 0;
        }

        static int IndexOf(JToken id, IReadOnlyList<string> ids) => id.Type == JTokenType.String ? ids.ToList().IndexOf((string)id) : -1;

        static bool TryReadPositive(string text, out int value)
            => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

        static bool TryReadNames(JToken[] names, List<(string Name, int Value)> labels, out int bits)
        {
            bits = 0;
            foreach (var name in names)
            {
                int at = name.Type == JTokenType.String ? labels.FindIndex(l => l.Name == (string)name) : -1;
                if (at < 0) return false;
                bits |= labels[at].Value;
            }
            return true;
        }

        /// <summary>写成文件里的样子，和 <see cref="TryRead"/> 反过来。</summary>
        public static string Write(object value, Type type, bool one = false, IReadOnlyList<string> ids = null)
        {
            if (type == typeof(int)) return ((int)value).ToString(CultureInfo.InvariantCulture);
            if (type == typeof(YesNo)) return (YesNo)value == YesNo.Yes ? "true" : "false";
            if (type == typeof(Area)) return Quote(value.ToString());
            if (type == typeof(SeekOrder)) return "[" + string.Join(", ", ((SeekOrder)value).ToList().Select(rule => Write(rule, typeof(SeekRule)))) + "]";
            if (type == typeof(PieceRef)) return ((PieceRef)value).IsNone ? "null" : Quote(ids[((PieceRef)value).Index]);
            if (type == typeof(Fate))
            {
                var fate = (Fate)value;
                return Quote(fate.IsLeave ? Fate.LeavesName : fate.IsStay ? Fate.StaysName : ids[fate.Into.Index]);
            }
            // 照编号排，不照第几个：给的棋子列表不一样时，写出来的也一样。
            if (type == typeof(PieceSet)) return "[" + string.Join(", ", ((PieceSet)value).ToList().Select(at => ids[at]).OrderBy(id => id, StringComparer.Ordinal).Select(Quote)) + "]";
            if (type == typeof(ColorCounts))
            {
                var counts = (ColorCounts)value;
                return "{ " + string.Join(", ", Labels.Of(typeof(Colors)).Where(l => counts[(Colors)l.Value] > 0).Select(l => Quote(l.Name) + ": " + Write(counts[(Colors)l.Value], typeof(int)))) + " }";
            }
            if (type.IsEnum)
            {
                int bits = (int)value;
                if (one || type.GetCustomAttribute<FlagsAttribute>() == null) return Quote(Labels.Of(type).Find(l => l.Value == bits).Name ?? "");
                return "[" + string.Join(", ", Labels.Of(type).Where(l => (bits & l.Value) != 0).Select(l => Quote(l.Name))) + "]";
            }
            throw new NotSupportedException("还没有写 " + type.Name + " 类型的参数怎么存。");
        }

        public static string Quote(string text) => JsonConvert.ToString(text ?? "");
    }
}
