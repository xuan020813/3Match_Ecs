using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>一个道具文件怎么写、怎么读。和棋子一样都由编辑器生成，不手写。</summary>
    public static class BoosterFile
    {
        /// <param name="pieces">「转换为」选的棋子，指的是它在这里排第几个。没有选就不用给。</param>
        public static string Write(BoosterDef booster, IReadOnlyList<PieceDef> pieces = null)
        {
            var text = new StringBuilder("{\n");
            text.Append("  \"名字\": ").Append(FieldCodec.Quote(booster.Name)).Append(",\n");
            text.Append("  \"怎么选\": ").Append(FieldCodec.Write(booster.Pick, typeof(BoosterPick))).Append(",\n");
            if (booster.Pick == BoosterPick.Cell) text.Append("  \"能选哪些\": ").Append(FieldCodec.Write(booster.Targets, typeof(BoosterTargets))).Append(",\n");
            text.Append("  \"算一个回合\": ").Append(booster.EndsTurn ? "true" : "false").Append(",\n");
            return text.Append("  \"效果\": ").Append(PieceFile.WriteComponents(booster.Effects, PieceFile.IdsOf(pieces))).Append("}\n").ToString();
        }

        /// <summary>这份文件有什么问题；没有问题就是空的。</summary>
        /// <param name="pieces">它用到的棋子至少要在里面。</param>
        public static IReadOnlyList<string> Check(string text, string id, IReadOnlyList<PieceDef> pieces = null)
        {
            var errors = new List<string>();
            var reader = Reader.Open(text, id, errors);
            if (reader != null) Read(reader, id, pieces ?? Array.Empty<PieceDef>());
            return errors;
        }

        internal static BoosterDef Read(Reader file, string id, IReadOnlyList<PieceDef> pieces)
        {
            string name = file.Text("名字");
            var pick = file.Choice<BoosterPick>("怎么选");
            var targets = pick == BoosterPick.Cell ? file.Choice<BoosterTargets>("能选哪些") : BoosterTargets.Any;
            bool endsTurn = file.Flag("算一个回合", true);
            var effects = PieceReader.ReadComponents(file.Child("效果"), PieceFile.IdsOf(pieces), BoosterEffects.Find, "道具没有「{0}」这种效果，能写的有：" + string.Join("、", BoosterEffects.All.Select(type => type.Name)));
            file.Done();
            if (id.Any(char.IsWhiteSpace)) file.Error("编号里不能有空格，录像里要写它");   // 录像每一步用空格隔开
            if (effects.Values.Count == 0) file.Error("至少要有一种效果，不然用了什么也不会发生");
            foreach (var effect in effects.Values)
                if (BoosterEffects.PickOf(effect.Type) != pick) file.Error("「" + effect.Type.Name + "」要配「怎么选」的「" + NameOf(BoosterEffects.PickOf(effect.Type)) + "」，现在是「" + NameOf(pick) + "」");
            if (effects.TryGet(out Explosion explosion)) CheckExplosion(file, explosion);
            if (effects.TryGet(out ColorBall ball) && !ball.Into.IsNone) PieceReader.CheckInto(pieces[ball.Into.Index], file.Error);
            return new BoosterDef(id, name, pick, effects, targets, endsTurn);
        }

        static void CheckExplosion(Reader file, in Explosion explosion)
        {
            if (explosion.Area.NeedsAxis || explosion.Area.NeedsDirection) file.Error("「爆炸」的范围不能选「" + explosion.Area + "」：道具没有方向。要打一整行加一整列，选「行列十字」");
            PieceReader.CheckExplosion(explosion, 1, 1, file.Error, "一格");
        }

        static string NameOf(BoosterPick pick) => Labels.Of(typeof(BoosterPick)).Find(label => label.Value == (int)pick).Name;
    }
}
