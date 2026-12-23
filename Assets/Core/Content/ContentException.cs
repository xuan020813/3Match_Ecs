using System;
using System.Collections.Generic;

namespace Match3.Content
{
    /// <summary>内容文件有问题。一次列出全部，每条都写明在哪个文件。</summary>
    public sealed class ContentException : Exception
    {
        public ContentException(IReadOnlyList<string> errors) : base("内容文件有 " + errors.Count + " 处问题：\n" + string.Join("\n", errors))
        {
            Errors = errors;
        }

        public IReadOnlyList<string> Errors { get; }
    }
}
