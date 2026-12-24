using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>左上角步数下面的「目标」：一条一行，点一行就地展开来改。</summary>
    public sealed partial class LevelEditorController
    {
        /// <summary>不能写「全部」时，先填这么多。</summary>
        const int UsualGoal = 20;

        GoalLooks looks;
        VisualElement goalRows;
        DropdownField addGoal;
        List<(string Name, int Piece)> goalChoices;
        int openGoal = -1;   // 展开的是第几条，−1 是都收着

        void BindGoals()
        {
            looks = new GoalLooks(files, icons);
            goalRows = root.Q<ScrollView>("goal-rows").contentContainer;
            // 能单独摆的在前；别的也列，被放出来的棋子也可以当目标。
            var pieces = files.Pieces.OrderBy(piece => brushes.Any(brush => brush.Piece == piece) ? 0 : 1).ToList();
            goalChoices = pieces.Select(piece => (pieces.Count(other => other.Name == piece.Name) > 1 ? piece.Name + "（" + piece.Id + "）" : piece.Name, files.IndexOf(piece)))
                .Prepend((looks.NameOf(Goal.AllWatered), Goal.NoPiece)).ToList();   // 棋子有一百多种，放在最后就找不着了
            addGoal = root.Q<DropdownField>("add-goal");
            addGoal.RegisterValueChangedCallback(e =>
            {
                int at = goalChoices.FindIndex(one => one.Name == e.newValue);
                if (at < 0) return;
                int piece = goalChoices[at].Piece;
                openGoal = Draft.Goals.Count;
                Edit("加目标", draft => draft.Goals.Add(NewGoal(piece, draft)));
            });
        }

        /// <summary>能写「全部」就写全部。同一种已经有一条不限颜色的，就先给一种还没有用过的颜色，免得重复。</summary>
        Goal NewGoal(int piece, LevelDraft draft)
            => piece == Goal.NoPiece ? Goal.AllWatered
                : files.Fit(new Goal(piece, CountKind.Cleared, Goal.All, FreeColor(piece, draft.Goals.Where(goal => goal.Piece == piece && goal.Kind == CountKind.Cleared).Select(goal => goal.Colors).ToList())), draft, UsualGoal);

        /// <summary>不限颜色的还没有就是 None，不然是第一种没有用过的，都用过了也是 None。</summary>
        Colors FreeColor(int piece, List<Colors> used)
            => used.Contains(Colors.None) ? ColorsOf(piece).Select(color => color.Color).FirstOrDefault(color => !used.Contains(color)) : Colors.None;

        List<(string Name, Colors Color)> ColorsOf(int piece)
        {
            files.Pieces[piece].Components.TryGet(out PieceColor color);
            return LevelDraft.AllColors.Where(one => (color.Options & (Colors)one.Value) != 0).Select(one => (one.Name, (Colors)one.Value)).ToList();
        }

        void RenderGoals()
        {
            if (openGoal >= Draft.Goals.Count) openGoal = -1;
            goalRows.Clear();
            for (int i = 0; i < Draft.Goals.Count; i++) goalRows.Add(GoalEntry(i));
            addGoal.choices = goalChoices.Where(one => one.Piece != Goal.NoPiece || !Draft.Goals.Any(goal => goal.OfCells)).Select(one => one.Name).ToList();
            addGoal.SetValueWithoutNotify("");
        }

        VisualElement GoalEntry(int at)
        {
            var goal = Draft.Goals[at];
            var entry = Entry(looks.Icon(goal, 20), looks.NameOf(goal), goal.OfCells ? "" : GoalLooks.KindOf(goal.Kind), at == openGoal, () => { openGoal = openGoal == at ? -1 : at; RenderGoals(); }, out var row);
            row.Add(goal.IsAll ? (VisualElement)Small("全部", "small-name", "entry-all") : Number(goal.Count, 1, "要几个", count => ChangeGoal(at, now => new Goal(now.Piece, now.Kind, count, now.Colors))));
            row.Add(RowIcon(Glyphs.Cross(14, Plain), true, "去掉这一条", () => { openGoal = -1; Edit("去掉目标", draft => draft.Goals.RemoveAt(at)); }));
            if (at == openGoal) FillGoal(entry, at, goal);
            return entry;
        }

        void ChangeGoal(int at, Func<Goal, Goal> change) => Edit("改目标", draft => draft.Goals[at] = files.Fit(change(draft.Goals[at]), draft, UsualGoal));

        void FillGoal(VisualElement entry, int at, Goal goal)
        {
            var names = goalChoices.Where(one => one.Piece != Goal.NoPiece || goal.OfCells || !Draft.Goals.Any(other => other.OfCells)).Select(one => one.Name).ToList();
            var pick = new DropdownField(names, names.IndexOf(goalChoices.Find(one => one.Piece == goal.Piece).Name));
            pick.AddToClassList("entry-pick");
            pick.RegisterValueChangedCallback(e =>
            {
                int piece = goalChoices.Find(one => one.Name == e.newValue).Piece;
                ChangeGoal(at, now => piece == Goal.NoPiece ? Goal.AllWatered : now.OfCells ? NewGoal(piece, Draft) : new Goal(piece, now.Kind, now.Count, now.Colors));
            });
            var icon = looks.Icon(goal, 18);
            icon.AddToClassList("entry-pick-icon");
            pick.Q(className: "unity-base-popup-field__input").Insert(0, icon);
            Detail(entry, "棋子").Add(pick);

            if (!goal.OfCells)
            {
                var colors = ColorsOf(goal.Piece);
                if (colors.Count > 1)
                {
                    var row = Detail(entry, "颜色");
                    row.Add(Choice("不限", goal.Colors == Colors.None, () => ChangeGoal(at, now => new Goal(now.Piece, now.Kind, now.Count)), "什么颜色都算"));
                    foreach (var (name, color) in colors) row.Add(Choice(name, (goal.Colors & color) != 0, () => ChangeGoal(at, now => new Goal(now.Piece, now.Kind, now.Count, now.Colors ^ color)), "只算选中的颜色，可以多选"));
                }

                var kinds = Detail(entry, "怎么计");
                foreach (var (kind, name) in files.CountKindsOf(goal.Piece, Draft)) kinds.Add(Choice(name, goal.Kind == kind, () => ChangeGoal(at, now => new Goal(now.Piece, kind, now.Count, now.Colors))));

                var amount = Detail(entry, "数量");
                string why = files.WhyNot(new Goal(goal.Piece, goal.Kind, Goal.All, goal.Colors), Draft);
                var all = Choice("全部", goal.IsAll, () => ChangeGoal(at, now => new Goal(now.Piece, now.Kind, Goal.All, now.Colors)), why ?? "场上一个不剩才算完成，中途多放出来的也要清掉");
                all.SetEnabled(why == null);
                amount.Add(all);
                amount.Add(Number(goal.IsAll ? 0 : goal.Count, 1, "数够这么多就完成", count => ChangeGoal(at, now => new Goal(now.Piece, now.Kind, count, now.Colors))));
            }
            Movers(Detail(entry, "先后"), at, Draft.Goals.Count, "试玩时照这个先后显示", by => { openGoal += by; Edit("目标的先后", draft => LevelDraft.Move(draft.Goals, at, by)); });
        }

        // ---- 目标和收集共用的 ----

        /// <summary>一条：图、名字、怎么计，点一下展开、收起。数量和叉由外面接着往 <paramref name="row"/> 里加。</summary>
        static VisualElement Entry(VisualElement icon, string name, string note, bool open, Action toggle, out VisualElement row)
        {
            var entry = new VisualElement();
            entry.AddToClassList("entry");
            entry.EnableInClassList("entry--open", open);
            row = new VisualElement { tooltip = open ? "点一下收起来" : "点一下展开来改" };
            row.AddToClassList("entry-row");
            row.Add(icon);
            row.Add(Small(name, "small-name", "entry-name"));
            row.Add(Small(note, "small-name", "entry-note"));
            row.RegisterCallback<ClickEvent>(_ => toggle());
            entry.Add(row);
            return entry;
        }

        /// <summary>展开以后的一行，返回放控件的地方。</summary>
        static VisualElement Detail(VisualElement entry, string name)
        {
            var line = new VisualElement();
            line.AddToClassList("entry-detail");
            line.Add(Small(name, "small-name", "entry-label"));
            var controls = new VisualElement();
            controls.AddToClassList("choices");
            controls.AddToClassList("entry-controls");
            line.Add(controls);
            entry.Add(line);
            return controls;
        }

        /// <summary>填一个数，填得太小、太大就用最近的那个。</summary>
        static IntegerField Number(int value, int least, string tooltip, Action<int> change, int most = int.MaxValue)
        {
            var field = new IntegerField { value = value, isDelayed = true, tooltip = tooltip };
            field.AddToClassList("number");
            field.RegisterValueChangedCallback(e => change(Mathf.Clamp(e.newValue, least, most)));
            field.RegisterCallback<ClickEvent>(e => e.StopPropagation());   // 点在里面是要填数，不是收起这一行
            return field;
        }

        static void Movers(VisualElement row, int at, int count, string tooltip, Action<int> move)
        {
            foreach (var (name, by) in new[] { ("上移", -1), ("下移", 1) })
            {
                var button = Choice(name, false, () => move(by), tooltip);
                button.SetEnabled(at + by >= 0 && at + by < count);
                row.Add(button);
            }
        }
    }
}
