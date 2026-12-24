using UnityEngine;
using UnityEngine.Rendering;

namespace Match3.Client
{
    /// <summary>动画片段改不了 SortingGroup 的先后，只能改这里的数字，再由这里照着设。</summary>
    [RequireComponent(typeof(SortingGroup)), DisallowMultipleComponent]
    public sealed class FxSortingOrder : MonoBehaviour
    {
        /// <summary>片段按这个名字找它，不能改名。</summary>
        public int orderInLayer;

        SortingGroup group;

        void LateUpdate() => Apply();

        /// <summary>编辑器没有在运行，由预览来调用。</summary>
        public void Apply()
        {
            if (group == null) group = GetComponent<SortingGroup>();
            group.sortingOrder = orderInLayer;
        }
    }
}
