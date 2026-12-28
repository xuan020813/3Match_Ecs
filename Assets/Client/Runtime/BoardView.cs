using System;
using System.Collections.Generic;
using Match3.Authoring;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>场景里的棋盘画面：存着外观和快慢的参数，每帧推着 <see cref="BoardPlayer"/> 往前走。</summary>
    public sealed class BoardView : MonoBehaviour
    {
        [SerializeField] SpriteRenderer cellPrefab;
        [SerializeField] Color cellColor = BoardPlayer.CellColor;
        [SerializeField] Color cellColorAlternate = BoardPlayer.CellColorAlternate;
        [SerializeField] BoardTiming timing = new BoardTiming();

        /// <summary>每种死亡特效先备几份：最小的连线是三个。</summary>
        const int PreparedFx = 3;

        BoardPlayer player;
        IReadOnlyList<PieceView> prefabs;

        /// <summary>草地、出口这些的预制体，和棋子的一样从资源包里来，第一次 <see cref="Show"/> 以前给。</summary>
        public BoardGround Ground { private get; set; }
        public BoardTiming Timing => timing;
        /// <summary>第一次 <see cref="Show"/> 以后才有。换了一套棋子，会换成新的。</summary>
        public BoardPlayer Player => player;
        public bool Busy => player != null && player.Busy;

        /// <summary>有棋子开始做一件事。</summary>
        public event Action<PieceAct> Acted;

        /// <summary>开始洗牌了，参数是滑过去要多久。</summary>
        public event Action<float> Shuffling;

        /// <summary>胜利秀里，演到还剩几步没有用了，见 <see cref="BoardPlayer.ShowCounted"/>。</summary>
        public event Action<int> ShowCounted;

        /// <summary>道具的特效从这些资产里找，第一次 <see cref="Show"/> 以前给。</summary>
        public IReadOnlyList<BoosterAsset> Boosters { private get; set; } = Array.Empty<BoosterAsset>();

        void Update() => player?.Advance(Time.deltaTime);

        /// <summary>换成新的一局。</summary>
        /// <param name="views">每种棋子的预制体，和内容里的棋子一一对应。</param>
        public void Show(GameState state, IReadOnlyList<PieceView> views)
        {
            if (views != prefabs)
            {
                if (player != null) foreach (Transform child in transform) Destroy(child.gameObject);
                prefabs = views;
                player = new BoardPlayer(transform, cellPrefab, Ground, cellColor, cellColorAlternate, timing, views, PreparedFx);
                player.Boosters = Boosters;
                player.Acted += (piece, act, seconds) => Acted?.Invoke(act);
                player.Shuffling += seconds => Shuffling?.Invoke(seconds);
                player.ShowCounted += left => ShowCounted?.Invoke(left);
            }
            player.Show(state);
        }

        public bool TryGetView(Entity entity, out PieceView view) => player.TryGetView(entity, out view);
        public int CellAt(Vector3 world) => player.CellAt(world);
        public void Play(IReadOnlyList<GameEvent> events) => player.Play(events);
        public void PlaySwapBack(int from, int to) => player.PlaySwapBack(from, to);
        public void PlayBlocked(int from, int to) => player.PlayBlocked(from, to);
    }
}
