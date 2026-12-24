using System.Collections.Generic;
using Match3.Ecs;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>用图拼出来的一个数，正中间在自己的位置上。放不下就整个缩小。</summary>
    [DisallowMultipleComponent]
    public sealed class SpriteNumber : MonoBehaviour
    {
        [Tooltip("从 0 到 9")]
        [SerializeField, Label("数字")] Sprite[] digits;
        [SerializeField, Label("字高"), Min(0.01f)] float height = 0.32f;
        [SerializeField, Label("最宽"), Min(0.01f)] float width = 0.5f;
        [Tooltip("每一位都照它再做一个，画在哪一层也跟着它")]
        [SerializeField, Label("第一位")] SpriteRenderer first;

        readonly List<SpriteRenderer> made = new List<SpriteRenderer>();

        public int Value { get; private set; }

        public void Show(int value)
        {
            Value = value;
            string text = value.ToString();
            float natural = 0f, tallest = 0f;
            foreach (char digit in text)
            {
                natural += digits[digit - '0'].bounds.size.x;
                tallest = Mathf.Max(tallest, digits[digit - '0'].bounds.size.y);
            }
            float scale = Mathf.Min(height / tallest, width / natural), left = -natural * scale / 2f;
            for (int i = 0; i < Mathf.Max(text.Length, made.Count); i++)
            {
                if (i == made.Count) made.Add(i == 0 ? first : Instantiate(first, transform, false));
                var one = made[i];
                one.gameObject.SetActive(i < text.Length);
                if (i >= text.Length) continue;
                one.sprite = digits[text[i] - '0'];
                var bounds = one.sprite.bounds;
                one.transform.localScale = new Vector3(scale, scale, 1f);
                one.transform.localPosition = new Vector3(left - bounds.min.x * scale, -bounds.center.y * scale, 0f);
                left += bounds.size.x * scale;
            }
        }
    }
}
