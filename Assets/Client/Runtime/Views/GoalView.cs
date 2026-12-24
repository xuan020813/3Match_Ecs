using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>一组棋子还差什么、差几个。每一片只有一颗挂牌子，一条要求一块，够了的那一块先收掉。</summary>
    [ViewOf(typeof(PieceGoal)), DisallowMultipleComponent, Label("还差几个")]
    public sealed class GoalView : PieceViewPart
    {
        [Tooltip("挂在整片正中。空着就不显示")]
        [SerializeField, Label("牌子"), CanBeEmpty] GoalTag sign;
        [Tooltip("一组要收集好几样时，牌子并排放")]
        [SerializeField, Label("牌子间隔"), Min(0f)] float apart = 0.75f;
        [Tooltip("收集够了，牌子拉下来以后多久才死亡")]
        [SerializeField, Label("拉下来多久"), Min(0f)] float pullSeconds = 0.4f;

        [Tooltip("放在牌子上；没有牌子的，放在整片正中")]
        [SerializeField, Label("收集到一个的特效"), CanBeEmpty] GameObject collectFx;

        [Tooltip("整片每一颗的本体都播，播完回到平常")]
        [SerializeField, Label("收集到一个时播"), CanBeEmpty] AnimationClip collectClip;

        Vector3? center;   // 整片的正中，不归自己挂牌子的没有
        readonly List<GoalTag> tags = new List<GoalTag>();
        readonly List<int> left = new List<int>();   // 每一条还差几个；没有要求的是空的

        public override void OnShow(PieceDef piece, Traits traits, int health) => OnGoal(System.Array.Empty<Collect>(), null, null);

        public override void OnGoal(IReadOnlyList<Collect> collects, IReadOnlyList<int> newLeft, GoalPlace? place)
        {
            left.Clear();
            center = place?.Center;
            for (int line = 0; line < collects.Count; line++) left.Add(newLeft[line]);
            int count = sign != null && place != null ? collects.Count : 0;
            for (int line = 0; line < Mathf.Max(count, tags.Count); line++)
            {
                if (line == tags.Count) tags.Add(Instantiate(sign, transform, false));
                if (line >= count) { tags[line].gameObject.SetActive(false); continue; }
                tags[line].transform.localPosition = place.Value.Center + new Vector3(apart * (line - (count - 1) / 2f), 0f, 0f);
                tags[line].Show(collects[line].Color, left[line], place.Value.Height);
            }
        }

        public override void OnCollected(int line, int newLeft, FxPool fx)
        {
            if (newLeft >= left[line]) return;   // 同时收集到几个时，画面上不一定照先后到
            left[line] = newLeft;
            if (collectClip != null && View.Look != null) View.Look.Act(collectClip);
            bool tagged = line < tags.Count && tags[line].gameObject.activeSelf;
            if (collectFx != null && center != null) fx.Play(collectFx, 1f, transform.localPosition + (tagged ? tags[line].transform.localPosition : center.Value));
            if (!tagged) return;
            if (newLeft > 0 || left.TrueForAll(one => one <= 0)) tags[line].Count(newLeft);   // 最后一块留着，等一起收
            else tags[line].gameObject.SetActive(false);
        }

        public override float SecondsBeforeDying(FxPool fx) => sign != null && left.Count > 0 ? pullSeconds : 0f;

        public override void OnDying(FxPool fx)
        {
            foreach (var one in tags) if (one.gameObject.activeSelf) one.Pull();
        }

        public override void PrepareFx(FxPool fx, int each) { if (collectFx != null) fx.Prepare(collectFx, 1f, 1); }
    }
}
