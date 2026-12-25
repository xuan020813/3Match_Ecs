using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>棋子刚开始做一件事时，看它放出了什么：自己的动画多长，新放的特效各多长。棋子编辑器的预览和动画监视都用它。</summary>
    sealed class ActTimer
    {
        readonly HashSet<GameObject> knownFx = new HashSet<GameObject>();
        readonly HashSet<FxClipPlayer> knownBodies = new HashSet<FxClipPlayer>();   // 这一帧刚开始播、已经记过的

        public void Clear()
        {
            knownFx.Clear();
            knownBodies.Clear();
        }

        /// <summary>每往前走一帧之前叫一次：已经在放的，不算新放的。</summary>
        public void NextFrame(BoardPlayer player)
        {
            RememberFx(player);
            knownBodies.Clear();
        }

        /// <summary>在 <see cref="BoardPlayer.Acted"/> 里叫。没有动画就是 0。</summary>
        public (float Animation, List<float> Effects) Read(BoardPlayer player, PieceView piece)
        {
            var playing = Playing(piece);
            float animation = playing != null && playing.time == 0f ? playing.length / playing.speed : 0f;
            foreach (var body in piece.GetComponentsInChildren<FxClipPlayer>())
                if (body.Clip != null && body.Time == 0f && knownBodies.Add(body)) animation = Mathf.Max(animation, body.Clip.length / body.Speed);
            var effects = player.Fx.Active.Where(fx => !knownFx.Contains(fx.Instance)).Select(fx => fx.Left).ToList();
            RememberFx(player);
            return (animation, effects);
        }

        public static AnimationState Playing(PieceView piece)
        {
            var player = piece.GetComponentInChildren<Animation>();
            return player == null ? null : player.Cast<AnimationState>().FirstOrDefault(state => state.enabled);
        }

        void RememberFx(BoardPlayer player)
        {
            knownFx.Clear();
            foreach (var (instance, _) in player.Fx.Active) knownFx.Add(instance);
        }
    }
}
