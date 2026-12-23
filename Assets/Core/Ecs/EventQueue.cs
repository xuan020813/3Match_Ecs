using System;

namespace Match3.Ecs
{
    /// <summary>
    /// 先进先出的事件队列，每个事件可以带一串编号。处理一个事件时可以继续往队尾加。
    /// </summary>
    public sealed class EventQueue<T> where T : struct
    {
        T[] items = new T[16];
        int[] ends = new int[16];      // 第 i 个事件的编号串在 numbers 里到哪里为止
        int[] numbers = new int[256];
        int head, tail;

        public int Count => tail - head;

        public void Enqueue(in T item, ReadOnlySpan<int> attached)
        {
            int start = tail == 0 ? 0 : ends[tail - 1];
            int end = start + attached.Length;
            if (tail == items.Length)
            {
                Array.Resize(ref items, tail * 2);
                Array.Resize(ref ends, tail * 2);
            }
            // 扩容会换一个新数组，正在处理的那个事件手里还是旧的，内容不变。
            if (end > numbers.Length) Array.Resize(ref numbers, Math.Max(end, numbers.Length * 2));
            attached.CopyTo(new Span<int>(numbers, start, attached.Length));
            items[tail] = item;
            ends[tail] = end;
            tail++;
        }

        /// <summary>取出最早的一个。取空时返回 false，这时才腾出地方，所以上一个事件的编号串在处理期间一直有效。</summary>
        public bool TryDequeue(out T item, out ReadOnlySpan<int> attached)
        {
            if (head == tail)
            {
                head = tail = 0;
                item = default;
                attached = default;
                return false;
            }
            int start = head == 0 ? 0 : ends[head - 1];
            item = items[head];
            attached = new ReadOnlySpan<int>(numbers, start, ends[head] - start);
            head++;
            return true;
        }

        public void Clear() => head = tail = 0;
    }
}
