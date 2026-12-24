using Match3.Ecs;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>传送把上面的东西送走时，自己怎么动，例如奖杯架的平台跟着滑一格。</summary>
    [DisallowMultipleComponent, Label("送走时")]
    public sealed class CarryView : PieceViewPart
    {
        [Tooltip("往哪边送。在本体上播，播完回到平常")]
        [SerializeField, Label("播什么")] BySide<AnimationClip> clips;

        /// <param name="direction">往哪边，y 向上。</param>
        internal void Carry(Vector3 direction)
        {
            if (clips[direction] != null && View.Look != null) View.Look.Act(clips[direction]);
        }
    }
}
