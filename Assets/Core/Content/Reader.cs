using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>读一个 JSON 对象，把问题记进列表而不是立刻停下。没有认出来的项也算问题，免得写错字却没人发现。</summary>
    sealed class Reader
    {
        readonly JObject json;
        readonly string where;
        readonly List<string> errors;
        readonly HashSet<string> known = new HashSet<string>();

        Reader(JObject json, string where, List<string> errors)
        {
            this.json = json;
            this.where = where;
            this.errors = errors;
        }

        /// <summary>解析一个文件；不是合法的 JSON 对象时记下问题，返回 null。</summary>
        public static Reader Open(string text, string file, List<string> errors)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None })
                    return new Reader(JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }), file, errors);
            }
            catch (JsonException e)
            {
                errors.Add(file + "：读不了，" + e.Message);
                return null;
            }
        }

        public IEnumerable<string> Keys => json.Properties().Select(p => p.Name);

        public void Error(string message) => errors.Add(where + "：" + message);

        public JToken Take(string key, bool required = true)
        {
            known.Add(key);
            var token = json[key];
            if (token == null && required) Error("缺少「" + key + "」");
            return token;
        }

        /// <summary>只看一眼，还不算认出来了。没有就是 null。</summary>
        public JToken Peek(string key) => json[key];

        public string Text(string key)
        {
            var token = Take(key);
            if (token == null || token.Type == JTokenType.String) return (string)token;
            Error("「" + key + "」要写文字");
            return null;
        }

        public int Int(string key, int min)
        {
            var token = Take(key);
            if (token == null) return min;
            if (FieldCodec.TryReadInt(token, min, int.MaxValue, out int value)) return value;
            Error("「" + key + "」要写不小于 " + min + " 的整数");
            return min;
        }

        public bool Flag(string key, bool otherwise)
        {
            var token = Take(key, required: false);
            if (token == null) return otherwise;
            if (token.Type == JTokenType.Boolean) return (bool)token;
            Error("「" + key + "」要写 true 或 false");
            return otherwise;
        }

        /// <summary>从枚举里标了名字的里面选一个。没有写、写错了都记下，返回头一个。</summary>
        public T Choice<T>(string key) where T : Enum
        {
            var token = Take(key);
            if (token == null) return default;
            if (FieldCodec.TryReadOne(token, out T value, out string problem)) return value;
            Error("「" + key + "」" + problem);
            return default;
        }

        public string[] Lines(string key, bool required = true)
        {
            var token = Take(key, required);
            if (token == null) return null;
            if (token is JArray array && array.Count > 0 && array.All(item => item.Type == JTokenType.String))
                return array.Select(item => (string)item).ToArray();
            Error("「" + key + "」要写成一行一行的文字");
            return null;
        }

        public Reader Child(string key, bool required = true)
        {
            var token = Take(key, required);
            if (token == null) return null;
            if (token is JObject child) return new Reader(child, where + " 的「" + key + "」", errors);
            Error("「" + key + "」要写成 { … }");
            return null;
        }

        public List<Reader> Children(string key, bool required = true)
        {
            var result = new List<Reader>();
            var token = Take(key, required);
            if (token == null) return result;
            if (token is JArray array && array.All(item => item is JObject))
            {
                for (int i = 0; i < array.Count; i++)
                    result.Add(new Reader((JObject)array[i], where + " 的「" + key + "」第 " + (i + 1) + " 个", errors));
                return result;
            }
            Error("「" + key + "」要写成 [ { … }, … ]");
            return result;
        }

        /// <summary>读完了：剩下没认出来的都报出来。</summary>
        public void Done()
        {
            foreach (var key in Keys) if (!known.Contains(key)) Error("不认识「" + key + "」，能写的有：" + string.Join("、", known));
        }
    }
}
