using System;
using System.IO;
using System.Text;
using Match3.Content;
using Match3.Ecs;

namespace Match3.Server
{
    static class Program
    {
        const int Same = 0, Invalid = 1, Different = 2, BadUsage = 3;

        static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (args.Length != 2)
            {
                Console.Error.WriteLine("用法：Match3.Server <内容目录> <录像文件>");
                Console.Error.WriteLine("返回值：0 有效且每一步都一致，1 无效，2 有效但客户端的盘面不同，3 用法或文件有问题");
                return BadUsage;
            }

            Verification result;
            try
            {
                var content = new ContentPack(ContentFiles.FromDirectory(args[0]));
                result = new ReplayVerifier(content).Verify(Replay.Parse(File.ReadAllText(args[1])));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ContentException || e is FormatException)
            {
                Console.Error.WriteLine(e.Message);
                return BadUsage;
            }

            if (result.Verdict != Verdict.Valid)
            {
                Console.WriteLine("无效：" + result.Verdict + (result.Step > 0 ? "，第 " + result.Step + " 步" : "") + "，" + result.Detail);
                return Invalid;
            }
            Console.WriteLine("有效：走了 " + result.Step + " 步，剩 " + result.MovesLeft + " 步，结局 " + result.Outcome
                              + "，盘面校验码 " + Checksum.Format(result.Checksum));
            if (result.DifferentFrom == null)
            {
                Console.WriteLine("和客户端每一步都一致。");
                return Same;
            }
            Console.WriteLine("客户端从第 " + result.DifferentFrom + " 步开始和后端不同，以后端的为准。");
            return Different;
        }
    }
}
