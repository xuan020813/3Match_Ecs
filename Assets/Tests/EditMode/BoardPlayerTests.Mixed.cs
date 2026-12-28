using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Match3.Tests.EditMode
{
    public partial class BoardPlayerTests
    {
        /// <summary>
        /// 每一种组件都在的盘面随便玩，隔几步用一次道具，步数用完了买，有几局赢得了，有几局带着开局放不下的连胜奖励：每一步播完，和照局面重新摆一遍比，谁在哪里、多大、哪一层、什么样子都一样，草地也一样。
        /// 要跑十几秒，所以每玩完一局让 Unity 喘口气，不然整个编辑器都停着。
        /// </summary>
        [UnityTest]
        public IEnumerator Every_kind_of_piece_ends_up_like_the_board([Values(Frame, 0.35f)] float frame)
        {
            views = views.Select((view, i) => i < content.Pieces.Count ? view : Dressed(pieces[i])).ToList();
            player = new BoardPlayer(root, Cell, Ground, Color.white, Color.white, new BoardTiming(), views, preparedFx: 0);
            Observe(player);
            runner = new BoardRunner();
            var seen = new HashSet<EventKind>();
            for (ulong seed = 1; seed <= 25; seed++)
            {
                var picker = new Rng(seed);
                var config = Mixture(ref picker, easy: seed % 3 == 0).WithActivity(ActivityTarget.RedFruit, ActivityTarget.Drone);
                var state = runner.NewGame(config, seed);
                if (seed % 5 == 1)
                {
                    // 比能放的多一颗，所以开局放不下，走几步才放得下。能放几颗：送一大堆备战道具，看放掉了几颗。
                    int room = 81 - runner.NewGame(config.WithGifts(preBoosts: Enumerable.Repeat("rocket", 81)), seed).GiftsWaiting;
                    state = runner.NewGame(config.WithGifts(Enumerable.Range(0, room + 1).Select(i => i % 2 == 0 ? "rocket" : "drone")), seed);
                    Assert.AreEqual(room + 1, state.GiftsWaiting);
                }
                player.Show(state);
                while (TryStep(state, ref picker, out var result))
                {
                    foreach (var e in result.Events) seen.Add(e.Kind);
                    string text = "第 " + seed + " 局第 " + state.StepCount + " 步\n" + string.Join("\n", result.Events);
                    try { player.Play(result.Events); for (float left = 60f; player.Busy && left > 0f; left -= frame) player.Advance(frame); }
                    catch (Exception e) { throw new Exception(text, e); }
                    Assert.IsFalse(player.Busy, text);
                    CheckPlan(frame, text);
                    var played = Looks(state).Concat(GroundShown()).ToList();
                    player.Show(state);
                    CollectionAssert.AreEqual(Looks(state).Concat(GroundShown()), played, text);
                }
                yield return null;
            }
            CollectionAssert.IsSubsetOf(Enum.GetValues(typeof(EventKind)).Cast<EventKind>(), seen);
        }

        /// <summary>五步里有一步是用道具，用哪个、用在哪里都随便；用不了就照常走一步。步数用完了买两步，买到够多了为止。</summary>
        bool TryStep(GameState state, ref Rng picker, out StepResult result)
        {
            result = default;
            if (state.Outcome == Outcome.OutOfMoves && state.StepCount < 24)
            {
                result = runner.Step(state, PlayerInput.Buy(2, "rocket", "bomb"));
                Assert.IsTrue(result.Legal);
                return true;
            }
            if (state.Outcome == Outcome.Playing && picker.Range(5) == 0)
            {
                var booster = state.Config.Boosters[picker.Range(state.Config.Boosters.Count)];
                int cell = picker.Range(state.Board.CellCount);
                var input = booster.Pick == BoosterPick.None ? PlayerInput.Use(booster.Id) : PlayerInput.Use(booster.Id, cell, booster.Pick == BoosterPick.Pair ? cell + 1 : -1);
                var look = runner.Look(state, input);
                result = runner.Step(state, input);
                Assert.AreEqual(look, result.Reject, "看着能不能用，和真的用不一样：" + input);
                if (result.Legal) return true;
            }
            return RandomPlayer.TryStep(runner, state, ref picker, out _, out result);
        }

        /// <summary>9×9，棋子、朝向、组号随便摆，补充水果。</summary>
        /// <param name="easy">消掉一些水果就赢；不然目标多得完不成。</param>
        GameConfig Mixture(ref Rng rng, bool easy = false)
        {
            var free = Enumerable.Range(0, 81).ToList();
            var placements = new List<Placement>();
            int Take(ref Rng picker, Func<int, bool> fits = null)
            {
                var some = free.Where(fits ?? (_ => true)).ToList();
                int cell = some[picker.Range(some.Count)];
                free.Remove(cell);
                return cell;
            }
            void Put(string id, int cell, params Opening[] openings) => placements.Add(new Placement(KindOf(id), cell, openings));
            int number = 0;
            // 几节连成一条的，横着放。
            foreach (var parts in new[] { new[] { "harvester", "wheat", "wheat" }, new[] { "book", "wheat", "wheat", "book" }, new[] { "cutter", "cutter", "cutter" } })
            {
                number++;
                int first = Take(ref rng, cell => cell % 9 + parts.Length <= 9 && Enumerable.Range(cell, parts.Length).All(free.Contains));
                for (int i = 0; i < parts.Length; i++)
                {
                    free.Remove(first + i);
                    Put(parts[i], first + i, parts[i] == "cutter" ? new[] { With("组号", number), With("开局朝向", Directions.Right) } : new[] { With("组号", number) });
                }
            }
            foreach (var id in new[] { "target", "target", "rack" }) Put(id, Take(ref rng), With("组号", number + 1));
            foreach (var id in new[] { "collector", "collector" }) Put(id, Take(ref rng), With("组号", number + 2));
            foreach (var id in new[] { "chest", "cage", "cart", "cart", "shut", "open", "guest", "hive", "hive", "flowerbed", "den", "painter", "armor", "palette", "chameleon", "turtle", "frog", "bird", "bamboo", "bomb", "rocket", "rocket", "drone", "rainbow", "acorn", "acorn", "magic-key" }) Put(id, Take(ref rng));
            foreach (var facing in new[] { Directions.Left, Directions.Down }) Put("anchor-launcher", Take(ref rng), With("开局朝向", facing));
            Put("machine", Take(ref rng), With("一共能放几个", 3));
            for (int i = 0; i < 4; i++) Put("shrub", Take(ref rng), With("开局血量", 1), With("里面有东西", i == 0 ? YesNo.Yes : YesNo.No));
            Put("cage", Take(ref rng), Holding("chest", Holding("box")));

            // 一条直的传送，一圈转的，一条只送霜的。
            for (int i = 0; i < 4; i++) Put("belt", 27 + i, With("开局朝向", Directions.Right));
            foreach (var (cell, facing) in new[] { (60, Directions.Right), (61, Directions.Down), (70, Directions.Left), (69, Directions.Up) }) Put("belt", cell, With("开局朝向", facing));
            var covered = new[] { 7, 16, 25 };
            foreach (int cell in covered) Put("frost-belt", cell, With("开局朝向", Directions.Down));
            Put("frost", covered[0]);
            foreach (int cell in new[] { 40, 41 }) Put("curtain", cell, With("组号", number + 3));
            foreach (int cell in new[] { 45, 46, 54, 55 }) Put("roller-blind", cell, With("组号", number + 4));
            foreach (int cell in new[] { 78, 79 }) Put("magic-chain", cell);
            foreach (int cell in new[] { 44, 53, 62 }) Put("snow", cell);
            placements.RemoveAll(one => pieces[one.Piece].Layer == Layer.Main && covered.Contains(one.Cell));   // 只送指定棋子的那几格，棋子层的进不去
            free.RemoveAll(covered.Contains);

            var shown = new[] { new ShowRule(KindOf("rocket"), 1, Axes.Horizontal), new ShowRule(KindOf("rocket"), 1, Axes.Vertical), new ShowRule(KindOf("bomb"), 1) };
            return new GameConfig(pieces, new BoardRules(rules.Matches, rules.Combines, rules.Replaces, show: shown), new LevelDef
            {
                Id = "test", Width = 9, Height = 9, Moves = 15, Colors = Colors.Red | Colors.Green | Colors.Blue | Colors.Yellow,
                Exists = Enumerable.Repeat(true, 81).ToArray(), Placements = placements, RandomCells = free, Spawns = new[] { new SpawnWeight(KindOf("fruit"), 1) },
                ExitCells = new[] { 74, 77, 2, 5 }, BirthCells = new[] { 73, 76 }, WaterCells = Enumerable.Range(0, 81).Where(cell => cell % 7 == 3 && placements.All(one => one.Cell != cell || pieces[one.Piece].Layer != Layer.Ground)).ToArray(),
                Goals = easy ? new[] { new Goal(KindOf("fruit"), CountKind.Cleared, 40) } : new[] { new Goal(KindOf("turtle"), CountKind.Exited, 50), new Goal(KindOf("bird"), CountKind.Exited, 50), new Goal(KindOf("shrub"), CountKind.Found, 50), Goal.AllWatered },
                Groups = new[] { new GroupGoal(number + 2, new[] { new Collect(KindOf("fruit"), 20), new Collect(KindOf("fruit"), 6, Colors.Red) }) },
            }, boosters: content.Boosters);
        }

        /// <summary>给没有图的棋子临时配一张外观表：每个朝向、每点血、有没有东西，各一个样子。</summary>
        PieceView Dressed(PieceDef piece)
        {
            var view = Object.Instantiate(views[KindOf("box")], Wardrobe);
            var look = views[KindOf("fruit")].GetComponent<LookView>().All.First();
            var data = new SerializedObject(view.GetComponent<LookView>());
            PieceLook Look(string name)
            {
                var made = Object.Instantiate(look, Wardrobe);
                made.name = piece.Id + " " + name;
                return made;
            }
            data.FindProperty("common").objectReferenceValue = Look("平常");
            var rows = data.FindProperty("rows");
            rows.arraySize = 0;
            void Add(string field, int value)
            {
                rows.arraySize++;
                var row = rows.GetArrayElementAtIndex(rows.arraySize - 1);
                foreach (var one in new[] { "color", "axis", "direction", "health", "filled", "part", "walked" }) row.FindPropertyRelative(one).intValue = one == field ? value : 0;
                row.FindPropertyRelative("look").objectReferenceValue = Look(field + value);
            }
            if (piece.Components.TryGet(out PieceDirection _)) for (int facing = 1; facing <= 8; facing *= 2) Add("direction", facing);
            if (piece.Components.TryGet(out PieceColor color)) foreach (var label in Labels.Of(typeof(Colors))) if ((label.Value & (int)color.Options) != 0) Add("color", label.Value);
            if (piece.Components.TryGet(out Chain _) || ChainOrder.Feeds(piece, pieces)) for (int part = 1; part <= 3; part++) Add("part", part);
            if (piece.Components.TryGet(out Hides _)) Add("filled", (int)Filled.Full);
            else if (piece.Components.TryGet(out Health health)) for (int left = -1; left < health.Max; left++) if (left != 0) Add("health", left);
            data.ApplyModifiedPropertiesWithoutUndo();
            if (piece.Layer != Layer.Main) foreach (var one in view.GetComponent<LookView>().All.Distinct()) AddJoins(one);
            if (piece.Components.TryGet(out RollUp _)) Configure<RollView>(view, ("seconds", 0.3f));
            if (piece.Components.TryGet(out Chain _))
            {
                var chain = new SerializedObject(Configure<ChainView>(view, ("seconds", 0.3f)));
                chain.FindProperty("slides").boolValue = true;
                chain.ApplyModifiedPropertiesWithoutUndo();
            }
            if (piece.Id == "fruit") Configure<CallView>(view, ("wait", 0.2f));
            if (piece.Components.TryGet(out Becomes _)) Configure<TurnView>(view, ("seconds", 0.2f));
            if (piece.Components.TryGet(out Producer _)) Configure<EmitView>(view, ("wait", 0.1f), ("spreadSeconds", piece.Id == "painter" ? 0.25f : 0f));
            if (piece.Components.TryGet(out Climb _) || piece.Id == "harvester") Configure<MoveView>(view, ("wait", 0.2f), ("seconds", 0.5f), ("height", 0.3f));
            if (piece.Id == "book")
            {
                var move = new SerializedObject(Configure<MoveView>(view, ("seconds", 0.4f)));
                move.FindProperty("turnsLate").boolValue = true;
                move.ApplyModifiedPropertiesWithoutUndo();
            }
            if (piece.Id == "shrub" || piece.Id == "chest") Configure<DeathView>(view, ("before", 0.15f));
            return view;
        }

        static T Configure<T>(PieceView view, params (string Field, float Value)[] some) where T : PieceViewPart
        {
            if (!view.TryGetComponent(out T part)) part = view.gameObject.AddComponent<T>();
            var data = new SerializedObject(part);
            foreach (var (field, value) in some) data.FindProperty(field).floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
            return part;
        }

        /// <summary>本体里加上四边和四个内角，哪几个开着就看得出和旁边怎么连着。</summary>
        static JoinedPicture AddJoins(PieceLook look)
        {
            var joins = look.gameObject.AddComponent<JoinedPicture>();
            var data = new SerializedObject(joins);
            foreach (var field in new[] { "links", "corners", "middles", "diagonals" })
            {
                var list = data.FindProperty(field);
                list.arraySize = 4;
                for (int i = 0; i < 4; i++)
                {
                    var one = new GameObject("join " + field[0] + i);
                    one.transform.SetParent(look.transform, false);
                    list.GetArrayElementAtIndex(i).objectReferenceValue = one;
                }
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            return joins;
        }

        static string JoinsOf(PieceView view) => string.Join("", view.Look.GetComponentsInChildren<Transform>().Where(one => one.name.StartsWith("join ")).Select(one => one.name.Substring(5)));

        /// <summary>关着的，下面的东西都看不见。</summary>
        Transform Wardrobe
        {
            get
            {
                var found = root.Find("Wardrobe");
                if (found != null) return found;
                found = new GameObject("Wardrobe").transform;
                found.SetParent(root, false);
                found.gameObject.SetActive(false);
                return found;
            }
        }
    }
}
