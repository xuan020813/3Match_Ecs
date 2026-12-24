using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「内含物」：能装哪几种，里面的参不参与匹配，关卡里没设时随不随机。</summary>
    [Serializable]
    public sealed class ContainerCard : ComponentCard<Container>
    {
        [SerializeField] List<PieceAsset> allowed = new List<PieceAsset>();

        public override IEnumerable<PieceAsset> References => allowed;

        protected override Container Resolve(Container value, Func<PieceAsset, PieceRef> find)
        {
            value.Allowed = PieceSet.Of(allowed.Select(find));
            return value;
        }
    }
}
