namespace Match3.Ecs
{
    /// <summary>组件上的开关。组件里不能用 bool：它只占一个字节，内存里会留下空隙，校验码就不能直接按内容算。</summary>
    public enum YesNo
    {
        [Label("否")] No = 0,
        [Label("是")] Yes = 1,
    }
}
