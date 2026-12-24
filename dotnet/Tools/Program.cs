using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Tools
{
    /// <summary>开发用的小工具：自动玩一局存成录像，或测每一步的耗时和内存。</summary>
    static class Program
    {
        static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (args.Length >= 5 && args[0] == "record") return Record(args[1], args[2], ulong.Parse(args[3]), args[4], args[5..]);
            if (args.Length == 4 && args[0] == "bench") return Bench(args[1], args[2], int.Parse(args[3]));
            Console.Error.WriteLine("用法：");
            Console.Error.WriteLine("  record <内容目录> <关卡> <种子> <录像文件> [key …]   随机走到结束，存成录像；后面写开局带着哪些 key");
            Console.Error.WriteLine("  bench  <内容目录> <关卡> <局数>                      测每一步的耗时和内存分配");
            return 1;
        }

        static int Record(string root, string level, ulong seed, string path, string[] keys)
        {
            var replay = Play(new ContentPack(ContentFiles.FromDirectory(root)).Level(level), seed, keys);
            File.WriteAllText(path, replay.ToJson());
            Console.WriteLine("走了 " + replay.Steps.Count + " 步，存到 " + path);
            return 0;
        }

        /// <summary>随机走到这一局结束，或没有能走的为止。</summary>
        static Replay Play(GameConfig config, ulong seed, string[] keys = null)
        {
            var runner = new BoardRunner();
            var state = runner.NewGame(config, seed, keys);
            var replay = Replay.Start(config, seed, keys);
            var picker = new Rng(seed);
            while (state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out var input, out var result))
                replay.Add(input, result.Checksum);
            return replay;
        }

        static int Bench(string root, string level, int games)
        {
            const int WarmUp = 200;
            var config = new ContentPack(ContentFiles.FromDirectory(root)).Level(level);
            var runner = new BoardRunner();
            var micros = new List<double>();
            long bytes = 0;
            for (int game = 0; game < WarmUp + games; game++)
            {
                // 先走一遍找出能走的操作，再重放一遍，这样测到的只有成立的操作。
                var replay = Play(config, (ulong)game);
                var state = runner.NewGame(config, replay.Seed);
                foreach (var step in replay.Steps)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                    runner.Step(state, step.Input);
                    long end = Stopwatch.GetTimestamp(), after = GC.GetAllocatedBytesForCurrentThread();
                    if (game < WarmUp) continue;
                    micros.Add((end - start) * 1e6 / Stopwatch.Frequency);
                    bytes += after - before;
                }
            }
            micros.Sort();
            Console.WriteLine(micros.Count + " 步：中位数 " + micros[micros.Count / 2].ToString("F1") + " 微秒，99% 在 "
                              + micros[micros.Count * 99 / 100].ToString("F1") + " 微秒以内，最慢 " + micros[micros.Count - 1].ToString("F1")
                              + " 微秒，平均每步分配 " + bytes / micros.Count + " 字节");
            return 0;
        }
    }
}
