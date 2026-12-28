using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>读一个棋子文件。</summary>
    static class PieceReader
    {
        /// <param name="ids">全部棋子的编号，先后和以后的棋子列表一样。用到的别的棋子能不能这样用，读全了再由 <see cref="CheckReferences"/> 检查。</param>
        public static PieceDef Read(Reader file, string id, IReadOnlyList<string> ids)
        {
            string name = file.Text("名字");
            if (!FieldCodec.TryReadSize(file.Text("占格"), out int width, out int height)) file.Error("「占格」要写成 1x1 这样");
            var layer = Layer.Main;
            var layerText = file.Take("层");
            if (layerText != null)
            {
                if (FieldCodec.TryRead(layerText, typeof(Layer), out object value, out string problem)) layer = (Layer)value;
                else file.Error("「层」" + problem);
            }
            var components = ReadComponents(file.Child("组件"), ids, FindComponent, "没有「{0}」这个组件");
            file.Done();

            var piece = new PieceDef(id, name, components, layer, width, height);
            Check(file, piece);
            return piece;
        }

        static ComponentType FindComponent(string name) => GameComponents.All.Find(name) is ComponentType type && type.Type != typeof(Unit) ? type : null;

        /// <param name="find">按名字找组件，这里不能用的就是 null。</param>
        /// <param name="unknown">找不到时怎么说，名字写成 {0}。</param>
        internal static Blueprint ReadComponents(Reader list, IReadOnlyList<string> ids, Func<string, ComponentType> find, string unknown)
        {
            var values = new List<ComponentValue>();
            if (list == null) return new Blueprint(values);
            foreach (var name in list.Keys)
            {
                var type = find(name);
                if (type == null) { list.Error(string.Format(unknown, name)); continue; }
                var card = list.Child(name);
                if (card == null) continue;
                object component = type.NewBoxed();
                foreach (var field in type.Fields)
                {
                    var token = card.Take(field.Name, required: !field.Optional);
                    if (token == null) continue;
                    if (FieldCodec.TryRead(token, field.Type, out object value, out string problem, field.Min, field.Max, field.One, field.Except, ids)) field.Set(component, value);
                    else card.Error("「" + field.Name + "」" + problem);
                }
                card.Done();
                values.Add(type.ToValue(component));
            }
            return new Blueprint(values);
        }

        /// <summary>参数里能选别的棋子的组件，各写一个检查，加在这里。</summary>
        static readonly Action<PieceDef, IReadOnlyList<PieceDef>, Action<string>>[] ReferenceChecks = { CheckColorBall, CheckTogether, CheckContainer, CheckBelt, CheckProducer, CheckBecomes, CheckSeek };

        /// <summary>它的参数里选了别的棋子的，那个棋子能不能这样用。</summary>
        /// <param name="pieces">全部棋子，先后和读的时候的编号一样。</param>
        public static void CheckReferences(PieceDef piece, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            foreach (var check in ReferenceChecks) check(piece, pieces, error);
        }

        static void CheckColorBall(PieceDef piece, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            if (!piece.Components.TryGet(out ColorBall ball) || ball.Into.IsNone) return;
            var into = pieces[ball.Into.Index];
            if (!BoardRules.CanMake(piece)) error("「彩球」选了「转换为」，自己就要在棋子层上占 1x1，因为它那一格也会变出一个");
            CheckInto(into, error);
        }

        /// <summary>「彩球」能不能转换为它。</summary>
        internal static void CheckInto(PieceDef into, Action<string> error)
        {
            if (!BoardRules.CanMake(into)) error("「彩球」的「转换为」只能选棋子层上占 1x1 的棋子，" + into.Name + "不行");
            if (!into.Components.Has(GameComponents.All.Get<Health>())) error("「彩球」的「转换为」选了" + into.Name + "，它没有「血量」，转换以后触发不了");
        }

        static void CheckTogether(PieceDef piece, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            if (!piece.Components.TryGet(out ClearTogether together)) return;
            if (together.When == ClearWhen.AllEmptied && (!piece.Components.TryGet(out Health health) || health.KeepsHealth == YesNo.Yes))
                error("「同组消除」选了「全组都打空了」，就需要「血量」，而且不能勾「不扣血」，不然永远打不空");
            if (together.When != ClearWhen.KindGone)
            {
                if (!together.Kind.IsNone) error("「同组消除」只有选了「某种棋子都没了」，才要选「哪种棋子」");
                return;
            }
            if (together.Kind.IsNone) { error("「同组消除」选了「某种棋子都没了」，就要选「哪种棋子」"); return; }
            var kind = pieces[together.Kind.Index];
            if (kind.Id == piece.Id) error("「同组消除」的「哪种棋子」不能选它自己");
            else if (!kind.Components.Has(GameComponents.All.Get<PieceGroup>())) error("「同组消除」的「哪种棋子」选了" + kind.Name + "，它没有「编号」，不会和谁一组");
        }

        static void CheckContainer(PieceDef piece, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            if (!piece.Components.TryGet(out Container container)) return;
            foreach (int inside in container.Allowed.ToList())
                if (!BoardRules.CanMake(pieces[inside])) error("「内含物」的「能装哪几种」只能选棋子层上占 1x1 的棋子，" + pieces[inside].Name + "不行，它没法在原地出现");
        }

        static void CheckSeek(PieceDef piece, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            if (!piece.Components.TryGet(out Seek seek) || seek.Destroys == YesNo.Yes) return;
            foreach (int chosen in seek.Pieces.ToList())
                if (!pieces[chosen].Components.TryGet(out Health health) || (health.Takes & seek.Kind) == 0)
                    error("「寻路」的「指定棋子」选了" + pieces[chosen].Name + "，它不吃这类伤害，飞到了也打不动。要让它消失，就勾「直接消除」");
        }

        static void CheckBelt(PieceDef piece, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            if (!piece.Components.TryGet(out Belt belt) || belt.Only.IsNone) return;
            var only = pieces[belt.Only.Index];
            if (only.Layer != Layer.Cover || only.Width != 1 || only.Height != 1) error("「传送」的「只送哪种棋子」现在只能选覆盖层上占 1x1 的棋子，" + only.Name + "不行");
        }

        static void CheckProducer(PieceDef piece, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            if (!piece.Components.TryGet(out Producer producer)) return;
            piece.Components.TryGet(out PieceColor own);
            foreach (var made in producer.Pieces.ToList().Select(at => pieces[at]))
            {
                if (made.Layer != Layer.Main && (made.Width != 1 || made.Height != 1)) error("「产出」的「放出什么」，不在棋子层的只能占 1x1，" + made.Name + "不行");
                made.Components.TryGet(out PieceColor color);
                if (producer.SameColor == YesNo.Yes && (own.Options & ~color.Options) != 0) error("「产出」勾了「和自己同色」，自己有的颜色" + made.Name + "都要有");
            }
            if (Returns(piece, pieces)) error("「产出」选了「被消除时」，放出来的又会放出" + piece.Name + "，没有个完。换一种，或者从「放出什么」里去掉");
        }

        /// <summary>它被消除后放出来的，一层一层看下去，会不会又有它自己。</summary>
        static bool Returns(PieceDef piece, IReadOnlyList<PieceDef> pieces)
        {
            var seen = new List<PieceDef> { piece };
            for (int i = 0; i < seen.Count; i++)
            {
                if (!seen[i].Components.TryGet(out Producer producer) || producer.When != ProduceWhen.Cleared) continue;
                foreach (var made in producer.Pieces.ToList().Select(at => pieces[at]))
                {
                    if (made.Id == piece.Id) return true;
                    if (!seen.Contains(made)) seen.Add(made);
                }
            }
            return false;
        }

        static void CheckBecomes(PieceDef piece, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            if (!piece.Components.TryGet(out Becomes becomes)) return;
            foreach (var into in new[] { becomes.EachTurn.Into, becomes.GoalDone.Into, becomes.Spent.Into }.Where(into => !into.IsNone).Select(into => pieces[into.Index]).Distinct())
            {
                if (into.Id == piece.Id) error("「变成」不能选它自己，要一直不变就选「不变」");
                else if (into.Layer != piece.Layer || into.Width != piece.Width || into.Height != piece.Height) error("「变成」选的要和它在同一层、占一样大，" + into.Name + "不行");
                else if (piece.Width != piece.Height && Turns(piece) != Turns(into)) error("「变成」选了" + into.Name + "，两种就要都有或都没有「方向-四向」：朝左、朝右时占的格子会横过来，只有一种转，变了以后就对不上");
            }
        }

        /// <summary>棋子和道具的「爆炸」都要守的。</summary>
        /// <param name="center">以什么为中心，占 <paramref name="width"/>x<paramref name="height"/>。</param>
        internal static void CheckExplosion(in Explosion explosion, int width, int height, Action<string> error, string center)
        {
            if (!explosion.Area.CanCenterOn(width, height)) error("「爆炸」的范围 " + explosion.Area + " 没法以" + center + "为中心，两边差一格");
            if (explosion.UntilEmpty == YesNo.Yes && explosion.Count != 1) error("「爆炸」勾了「打到空」，「次数」就写 1：每一格本来就会一直打到没有变化为止");
        }

        static bool Turns(PieceDef piece) => piece.Components.Has(GameComponents.All.Get<PieceDirection>());

        static void Check(Reader file, PieceDef piece)
        {
            foreach (var (component, missing) in piece.Components.MissingRequirements())
                file.Error("「" + component.Name + "」需要「" + missing.Name + "」");

            bool simple = piece.Layer == Layer.Main && piece.Width == 1 && piece.Height == 1;
            if (!simple && piece.Components.Has(GameComponents.All.Get<Swappable>())) file.Error("「可交换」现在只支持棋子层上占 1x1 的棋子");
            if (!simple && piece.Components.Has(GameComponents.All.Get<Spread>())) file.Error("「蔓延」只支持棋子层上占 1x1 的棋子，因为它要换掉旁边那一颗");
            if ((piece.Layer != Layer.Main || piece.Width * piece.Height > 2) && piece.Components.Has(GameComponents.All.Get<Fallable>()))
                file.Error("「可下落」现在只支持棋子层上占 1x1、1x2、2x1 的棋子");

            if (piece.Components.TryGet(out LooseCover loose))
            {
                if (piece.Layer != Layer.Cover) file.Error("「盖着也能落」只能给覆盖层的棋子加");
                else if (loose.Itself == CoverMove.Follows && (piece.Width != 1 || piece.Height != 1)) file.Error("「盖着也能落」选了「跟着走」，就只能占 1x1，因为它只跟着一颗走；要占多格，就选「留在原格」");
            }

            if (piece.Components.Has(GameComponents.All.Get<Passage>()))
            {
                if (piece.Layer != Layer.Main) file.Error("「下落通道」只能给棋子层的棋子加");
                if (piece.Components.Has(GameComponents.All.Get<Fallable>())) file.Error("「下落通道」和「可下落」不能一起加：它要留在原格，让别的棋子穿过去");
            }

            if (piece.Components.Has(GameComponents.All.Get<Belt>()) && (piece.Layer != Layer.Ground || piece.Width != 1 || piece.Height != 1)) file.Error("「传送」只能给地面层上占 1x1 的棋子加");

            if (piece.Components.TryGet(out Climb climb) && (climb.When == ClimbTime.EachCleared) == climb.Cleared.IsNone)
                file.Error(climb.Cleared.IsNone ? "「往上走」选了「消除指定棋子时」，就要选「指定棋子」" : "「往上走」选了「每回合一次」，就不能再选「指定棋子」");

            if (piece.Components.TryGet(out PieceColor color) && color.Matchable == YesNo.Yes && piece.Components.TryGet(out Health health))
            {
                if ((health.Takes & DamageKinds.Match) == 0) file.Error("「颜色」勾了「可匹配」，「血量」的「吃哪类伤害」就要选「匹配」，不然它不会参与匹配");
                if (health.KeepsHealth == YesNo.Yes) file.Error("「颜色」勾了「可匹配」，「血量」就不能勾「不扣血」，不然连成形状以后消不掉，会一直匹配下去");
            }

            if (piece.Components.TryGet(out Shield shield) && piece.Components.TryGet(out health))
            {
                if ((shield.Takes & ~health.Takes) != 0) file.Error("「护盾」的「前几点血吃哪类伤害」，要都在「血量」的「吃哪类伤害」里，不然那一类还是打不动它");
                if (shield.Count >= health.Max) file.Error("「护盾」的「前几点血」要比「血量」的「最大值」小，不然护盾一直都在。想让它从头到尾只吃这几类，直接改「血量」");
                if (health.KeepsHealth == YesNo.Yes) file.Error("加了「护盾」，「血量」就不能勾「不扣血」，不然护盾永远打不掉");
            }

            if (piece.Components.TryGet(out ColorHit hit) && piece.Components.TryGet(out health))
            {
                bool colored = piece.Components.Has(GameComponents.All.Get<PieceColor>());
                if (hit.Kind == ColorHitKind.Fixed && colored) file.Error("「颜色受击」选了「固定颜色」，就不要再加「颜色」：它的颜色在关卡里每颗单独写");
                if (hit.Kind == ColorHitKind.Changing && !colored) file.Error("「颜色受击」选了「回合结束时变换」，就需要「颜色」，现在是哪一种存在那里");
                if ((health.Takes & (DamageKinds.Match | DamageKinds.Splash)) == 0) file.Error("「颜色受击」只管匹配和溅射，「血量」的「吃哪类伤害」至少要选其中一个");
            }

            if (piece.Components.TryGet(out Container container))
            {
                if (!simple) file.Error("「内含物」现在只支持棋子层上占 1x1 的棋子，里面的要在它那一格出现");
                if (container.Matches == YesNo.Yes)
                {
                    if (color.Matchable == YesNo.Yes) file.Error("「内含物」勾了「里面的参与匹配」，自己的「颜色」就不能勾「可匹配」，不然分不清是谁在匹配");
                    if (piece.Components.TryGet(out health) && health.KeepsHealth == YesNo.Yes && (health.Takes & DamageKinds.Match) != 0)
                        file.Error("「内含物」勾了「里面的参与匹配」，「血量」勾了「不扣血」就不能再吃「匹配」，不然会一直匹配下去");
                }
            }

            if (piece.Layer == Layer.Ground)
            {
                if (color.Matchable == YesNo.Yes) file.Error("地面层的棋子不参与匹配，「颜色」不能勾「可匹配」");
                if (piece.Components.Has(GameComponents.All.Get<Trigger>())) file.Error("地面层的棋子点不到、也换不动，不能加「触发」");
                if (piece.Components.Has(GameComponents.All.Get<BlastStop>())) file.Error("地面层的棋子铺在最下面，挡不住爆炸，不能加「阻挡爆炸」");
            }

            if (piece.Components.TryGet(out Trigger trigger))
            {
                if (trigger.OnClick == YesNo.No && trigger.OnSwap == YesNo.No) file.Error("「触发」的「点击时」和「交换时」至少要勾一个");
                if (trigger.OnSwap == YesNo.Yes && !piece.Components.Has(GameComponents.All.Get<Swappable>())) file.Error("「触发」勾了「交换时」，就需要「可交换」");
            }
            if (piece.Components.TryGet(out Explosion explosion)) CheckExplosion(explosion, piece.Width, piece.Height, file.Error, "占 " + piece.Width + "x" + piece.Height + " 的棋子");
            if (piece.Components.TryGet(out Seek seek) && !seek.Area.CanCenterOn(1, 1))
                file.Error("「寻路」的伤害范围 " + seek.Area + " 没法以一格为中心，大小要是单数");
            if (explosion.Area.NeedsDirection && !piece.Components.Has(GameComponents.All.Get<PieceDirection>())) file.Error("「爆炸」的范围选了「" + explosion.Area + "」，就需要「方向-四向」");
            if (seek.Area.NeedsDirection) file.Error("「寻路」的伤害范围不能选「" + seek.Area + "」：它是落在一格上再打的，分不出前面");
            if (piece.Components.TryGet(out Chain chain))
            {
                if (!piece.Components.TryGet(out Health hits) || hits.KeepsHealth == YesNo.No) file.Error("「链条」挨打变的是长短，「血量」要勾「不扣血」");
                if (chain.Kind == ChainKind.TailRetracts && !piece.Components.Has(GameComponents.All.Get<PieceDirection>())) file.Error("「链条」选了「从尾巴往回收」，就需要「方向-四向」，每一节都朝着下一节");
            }
            if (piece.Components.Has(GameComponents.All.Get<RollUp>()))
            {
                if (!piece.Components.TryGet(out Health hits) || hits.KeepsHealth == YesNo.No) file.Error("「整片收起」挨打收掉的是一整排，「血量」要勾「不扣血」");
                if (piece.Width != 1 || piece.Height != 1) file.Error("「整片收起」只能给占 1x1 的棋子加");
            }
            if (piece.Components.TryGet(out Producer producer))
            {
                if (producer.When == ProduceWhen.Emptied && piece.Components.TryGet(out health) && health.KeepsHealth == YesNo.Yes) file.Error("「产出」选了「打空时」，「血量」就不能勾「不扣血」，不然永远打不空");
                if (producer.SameColor == YesNo.Yes && !piece.Components.Has(GameComponents.All.Get<PieceColor>())) file.Error("「产出」勾了「和自己同色」，就需要「颜色」");
                if (producer.Waters == YesNo.No && producer.Pieces.ToList().Count == 0) file.Error("「产出」要选「放出什么」，或者勾「铺上草地」，不然它没有用");
                if (producer.Waters == YesNo.Yes)
                {
                    if (producer.Pieces.ToList().Count > 0) file.Error("「产出」勾了「铺上草地」，就不要再选「放出什么」");
                    if (producer.Where != ProduceWhere.Around || producer.Count > 0 || producer.SameColor == YesNo.Yes) file.Error("「产出」勾了「铺上草地」，「放在哪」就要选「周围一片」，「几个」和「和自己同色」都不要写，整片都铺");
                }
                if (producer.Where != ProduceWhere.Around) producer.Area = default;   // 用不到
                if (producer.Area.NeedsDirection) file.Error("「产出」的范围不能选「" + producer.Area + "」，它是放在自己周围的");
                if (!producer.Area.CanCenterOn(piece.Width, piece.Height)) file.Error("「产出」的范围 " + producer.Area + " 没法以占 " + piece.Width + "x" + piece.Height + " 的棋子为中心，两边差一格");
            }
            if (piece.Components.TryGet(out Becomes becomes))
            {
                if (becomes.EachTurn.IsStay && becomes.GoalDone.IsStay && becomes.Spent.IsStay) file.Error("「变成」的「每回合结束时」「目标完成后」「不用再放时」至少要选一个，不然它没有用");
                if (!becomes.Spent.IsStay && (producer.When != ProduceWhen.Emptied)) file.Error("「变成」选了「不用再放时」，就需要「产出」，而且要选「打空时」");
            }
            if (piece.Components.TryGet(out Hides hides) && hides.Next == HideNext.Runs && (piece.Width != 1 || piece.Height != 1))
                file.Error("「藏着东西」选了「跑到相连的」，就只能占 1x1");
            foreach (var (component, area) in new[] { ("爆炸", explosion.Area), ("寻路", seek.Area), ("产出", producer.Area) })
                if (area.NeedsAxis && !piece.Components.Has(GameComponents.All.Get<PieceAxis>())) file.Error("「" + component + "」的范围选了「" + area + "」，就需要「方向-横竖」");
        }
    }
}
