using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Match3.Content;

namespace Match3.LevelEditor
{
    /// <summary>工程外面的一个关卡文件，打开成还没有存过的一关：我们自己的，或者 Legacy 的。只读它，从来不写。</summary>
    sealed class OutsideLevel
    {
        /// <summary>现有的关卡最大也就 0.1 MB，比这还大的不用去读。</summary>
        const int MostMegabytes = 4;

        OutsideLevel(string name) { Name = name; }

        /// <summary>文件名，不带扩展名。</summary>
        public string Name { get; }
        /// <summary>打不开就是 null。</summary>
        public LevelSession Session { get; private set; }
        /// <summary>为什么打不开，打开了就是 null。</summary>
        public string Why { get; private set; }
        /// <summary>是从 Legacy 转过来的。</summary>
        public bool Converted { get; private set; }
        /// <summary>转的时候没有带过来的。</summary>
        public List<LostPart> Lost { get; } = new List<LostPart>();
        /// <summary>我们自己的文件里，读不出来的地方。</summary>
        public List<string> Problems { get; } = new List<string>();

        public static OutsideLevel Open(LevelFiles files, string path)
        {
            var level = new OutsideLevel(Path.GetFileNameWithoutExtension(path));
            string text = level.ReadText(path);
            if (text == null) return level;
            if (Has(text, "棋盘")) level.Import(files, text);
            else if (LegacyLevel.Is(text)) level.Convert(files, text);
            else level.Why = Has(text, "cells") && Has(text, "spawners") ? "这是 Next 的关卡，它的正式关都是从 Legacy 转过去的，请打开 Legacy 的那一份。" : "这不是关卡文件。能打开的有：这个编辑器存的，和 Legacy 的。";
            return level;
        }

        /// <summary>写着这一项。文件坏了、解析不了的也看得出来，这样能说清楚坏在哪里。</summary>
        static bool Has(string text, string key) => Regex.IsMatch(text, "\"" + key + "\"\\s*:");

        /// <returns>读不了就是 null，原因写进 <see cref="Why"/>。</returns>
        string ReadText(string path)
        {
            try
            {
                long size = new FileInfo(path).Length;
                if (size > MostMegabytes << 20) { Why = "这个文件有 " + (size >> 20) + " MB，太大了，不是关卡文件。"; return null; }
                string text = File.ReadAllText(path, new UTF8Encoding(false, throwOnInvalidBytes: true));
                if (text.IndexOf('\0') < 0) return text;
                Why = "这个文件里不是文字，不是关卡文件。";
            }
            catch (DecoderFallbackException) { Why = "这个文件里不是文字，或者不是 UTF-8 编码，读不了。"; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Why = "读不了这个文件：" + e.Message; }
            return null;
        }

        void Import(LevelFiles files, string text)
        {
            Session = LevelSession.Import(files, text, Name, Problems);
            if (Session == null) Why = Lines(Problems);
        }

        void Convert(LevelFiles files, string text)
        {
            var level = LegacyLevel.Read(text, Name, files.Pieces, Lost);
            if (level == null) { Why = Lines(Lost.Select(LineOf)); return; }
            Import(files, LevelFile.Write(level, files.Pieces));   // 和打开存好的一样，读得进的才留下
            if (Session == null) return;
            Converted = true;
            // 留下来的毛病「检查」里会说；这一读丢掉的，那里看不到。
            var kept = new List<string>();
            LevelFile.Read(Session.Text, Name, files.Pieces, kept);
            Lost.AddRange(Problems.Except(kept).Select(problem => new LostPart("读不进来的", problem)));
        }

        /// <summary>没有带过来的，一处一行，拿去贴给别人看。</summary>
        public string LostText => Name + " 没有带过来的：\n" + Lines(Lost.Select(LineOf));

        static string LineOf(LostPart part) => part.Title + "：" + part.Detail;
        static string Lines(IEnumerable<string> all) => string.Join("\n", all.Select(one => "· " + one));
    }
}
