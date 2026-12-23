using UnityEngine;

namespace Match3.Client
{
    /// <summary>挂在特效预制体上：放多久（秒，按原速算）收回池里。</summary>
    public sealed class FxDuration : MonoBehaviour
    {
        [Min(0.1f)] public float duration = 1f;
    }
}
