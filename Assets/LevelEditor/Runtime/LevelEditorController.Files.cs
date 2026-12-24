using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>左上角：新建、打开、保存、恢复、撤销、步数，和要问一句的那些对话框。</summary>
    public sealed partial class LevelEditorController
    {
        Button saveButton, undoButton, redoButton, pathButton;
        Label fileName, dirtyLabel;
        TextField seedField;
        IntegerField movesField;
        bool showPath;

        void BindFiles()
        {
            root.Q<Button>("open-button").clicked += () => Leave(ShowOpen);
            root.Q<Button>("new-button").clicked += () => Leave(ShowNew);
            saveButton = root.Q<Button>("save-button");
            saveButton.clicked += () => Save(null);
            root.Q<Button>("save-as-button").clicked += () => SaveAs(null);
            root.Q<Button>("revert-button").clicked += Revert;
            undoButton = root.Q<Button>("undo-button");
            undoButton.clicked += Undo;
            redoButton = root.Q<Button>("redo-button");
            redoButton.clicked += Redo;
            root.Q<Button>("play-button").clicked += Play;
            seedField = root.Q<TextField>("seed-field");
            seedField.RegisterValueChangedCallback(e =>
            {
                if (e.newValue.Length == 0 || ulong.TryParse(e.newValue, out ulong seed) && seed > 0) return;
                Say("种子要填大于 0 的整数，空着就是随机");
                seedField.SetValueWithoutNotify("");
            });
            fileName = root.Q<Label>("file-name");
            fileName.RegisterCallback<ClickEvent>(_ => GUIUtility.systemCopyBuffer = fileName.text);
            pathButton = root.Q<Button>("path-button");
            pathButton.clicked += () => { showPath = !showPath; RenderFile(); };
            dirtyLabel = root.Q<Label>("dirty-label");
            movesField = root.Q<IntegerField>("moves-field");
            movesField.RegisterValueChangedCallback(e => Edit("步数", draft => draft.Moves = Mathf.Max(1, e.newValue)));
        }

        void RenderFile()
        {
            saveButton.text = session.Dirty || !session.HasFile ? "保存 *" : "保存";
            undoButton.SetEnabled(session.UndoName != null);
            undoButton.tooltip = "Ctrl+Z" + (session.UndoName != null ? "：" + session.UndoName : "");
            redoButton.SetEnabled(session.RedoName != null);
            redoButton.tooltip = "Ctrl+Y" + (session.RedoName != null ? "：" + session.RedoName : "");
            fileName.text = showPath && session.Id.Length > 0 ? Path.GetFullPath(files.PathOf(session.Id)).Replace('\\', '/') : TitleOf(session);
            fileName.tooltip = "点一下复制";
            fileName.EnableInClassList("file-name--path", showPath);
            pathButton.text = showPath ? "显示编号" : "显示路径";
            pathButton.EnableInClassList("on", showPath);
            dirtyLabel.text = session.Dirty || !session.HasFile ? "*未保存" : "";
            movesField.SetValueWithoutNotify(Draft.Moves);
            RenderGoals();
        }

        // ---- 打开 ----

        /// <summary>一进来先打开哪个：上次没存的草稿，上次那一关，都没有就是一个新的。</summary>
        void OpenSomething()
        {
            var problems = new List<string>();
            var kept = LevelSession.Restore(files, EditorMemory.DraftPath, problems);
            if (kept != null)
            {
                Attach(kept);
                Debug.Log("关卡编辑器：接着上次没保存的" + TitleOf(kept) + "。不要的话点「恢复」，或者打开别的关卡时选「不保存」。");
                if (problems.Count > 0) ShowUnreadable("上次没保存的草稿", problems);
            }
            else if (memory.Last.Length > 0 && files.TextOf(memory.Last) != null && Open(memory.Last)) return;
            else Attach(LevelSession.New(files, "", NewDraft(9, 9, 4)));
        }

        bool Open(string id)
        {
            var problems = new List<string>();
            var opened = LevelSession.Open(files, id, problems);
            if (opened != null) Attach(opened);
            if (problems.Count > 0) ShowUnreadable(id, problems);
            return opened != null;
        }

        void ShowUnreadable(string what, List<string> problems)
            => modal.Alert(what + "有读不出来的地方", "读得出来的都在，这些没有读进来：\n" + string.Join("\n", problems.Take(8).Select(one => "· " + one)) + (problems.Count > 8 ? "\n……一共 " + problems.Count + " 条" : ""));

        void ShowOpen()
        {
            var all = files.Ids().Select(id => (Id: id, Text: id + "    " + files.NameOf(id))).ToList();
            var shown = all.ToList();
            var content = new VisualElement();
            var filter = new TextField("筛选");
            var list = new ListView(shown, 22, () => { var item = new Label(); item.AddToClassList("picker-item"); return item; }, (item, i) => ((Label)item).text = shown[i].Text);
            list.AddToClassList("picker-list");
            filter.RegisterValueChangedCallback(e =>
            {
                shown.Clear();
                shown.AddRange(all.Where(one => one.Text.IndexOf(e.newValue.Trim(), StringComparison.OrdinalIgnoreCase) >= 0));
                list.Rebuild();
            });
            content.Add(filter);
            content.Add(list);
            content.Add(Small("双击，或者选中以后点「打开」", "small"));
            bool OpenChosen()
            {
                if (list.selectedIndex < 0 || list.selectedIndex >= shown.Count) return false;
                string id = shown[list.selectedIndex].Id;
                modal.Close();
                Open(id);
                return false;   // 已经关了；打开时可能又弹出别的
            }
            list.itemsChosen += _ => OpenChosen();
            modal.Open("打开关卡", content, null, ("打开", OpenChosen));
            int now = shown.FindIndex(one => one.Id == session.Id);
            if (now >= 0) list.SetSelection(now);
            list.schedule.Execute(() => { if (now >= 0) list.ScrollToItem(now); filter.Focus(); });
        }

        // ---- 新建 ----

        /// <summary>补充照搬正在编辑的这一关，没有的话就是普通的、能连线的那种（羽毛、叠层宝石这样不会被换掉的不算）。</summary>
        LevelDraft NewDraft(int width, int height, int colors, bool random = true)
        {
            var draft = new LevelDraft(files.Pieces);
            draft.Resize(width, height, random ? Ground.Random : Ground.Empty);
            draft.Colors = LevelDraft.AllColors.Take(colors).Aggregate(Colors.None, (sum, color) => sum | (Colors)color.Value);
            draft.Spawns = session != null ? Draft.Spawns.ToList()
                : files.Pieces.Where(piece => piece.Components.TryGet(out PieceColor color) && color.Matchable == YesNo.Yes && color.Irreplaceable != YesNo.Yes).Take(1).Select(piece => new Spawn { Piece = piece, Weight = 1 }).ToList();
            return draft;
        }

        void ShowNew()
        {
            var content = new VisualElement();
            var id = new TextField("编号") { tooltip = "也是文件名，只能用英文字母、数字、下划线和减号" };
            var name = new TextField("名字");
            var width = new IntegerField("宽") { value = 9 };
            var height = new IntegerField("高") { value = 9 };
            var colors = new SliderInt("颜色数", 1, LevelDraft.AllColors.Count) { value = 4, showInputField = true };
            var moves = new IntegerField("步数") { value = 25 };
            var random = new Toggle("随机铺满") { value = true };
            var error = Small("", "form-error");
            foreach (var field in new VisualElement[] { id, name, width, height, colors, moves, random, error }) content.Add(field);
            modal.Open("新建关卡", content, null, ("新建", () =>
            {
                error.text = files.ProblemWithId(id.value.Trim())
                             ?? (width.value < 1 || width.value > LevelDraft.MostWidth || height.value < 1 || height.value > LevelDraft.MostHeight ? "最大 " + LevelDraft.MostWidth + " 列、" + LevelDraft.MostHeight + " 行" : null)
                             ?? (moves.value < 1 ? "步数至少是 1" : "");
                if (error.text.Length > 0) return false;
                var draft = NewDraft(width.value, height.value, colors.value, random.value);
                draft.Moves = moves.value;
                draft.Name = name.value.Trim();
                Attach(LevelSession.New(files, id.value.Trim(), draft));
                return true;
            }));
            id.schedule.Execute(() => id.Focus());
        }

        // ---- 保存 ----

        /// <summary>要换成别的关卡了，没存的先问一句。</summary>
        void Leave(Action then)
        {
            Commit();
            if (!session.Dirty) { then(); return; }
            modal.Ask("有改动没有保存", TitleOf(session) + "改过，还没有保存。", null, ("保存", () => Save(then)), ("不保存", then));
        }

        /// <param name="then">存好以后接着做什么。</param>
        void Save(Action then)
        {
            Commit();
            if (session.Id.Length == 0) { SaveAs(then); return; }
            if (Stopped("保存")) return;
            void Do()
            {
                session.Save();
                Saved(then);
            }
            if (session.ChangedOutside) modal.Ask("文件在别处改过", files.PathOf(session.Id) + "\n打开以后又被别的地方改过，现在保存会盖掉那些改动。", null, ("盖掉", Do));
            else Do();
        }

        void Saved(Action then)
        {
            LevelSession.Forget(EditorMemory.DraftPath);
            memory.Last = session.Id;
            memory.Save();
            Render();
            then?.Invoke();
        }

        void SaveAs(Action then)
        {
            Commit();
            if (Stopped("保存")) return;
            var content = new VisualElement();
            var id = new TextField("编号") { value = session.HasFile ? "" : session.Id, tooltip = "也是文件名，只能用英文字母、数字、下划线和减号" };
            var name = new TextField("名字") { value = Draft.Name };
            var error = Small("", "form-error");
            content.Add(id);
            content.Add(name);
            content.Add(error);
            if (session.HasFile) content.Add(Small(session.Id + " 留在原处，不会变", "small"));
            modal.Open("另存为", content, null, ("保存", () =>
            {
                error.text = files.ProblemWithId(id.value.Trim()) ?? "";
                if (error.text.Length > 0) return false;
                session.SaveAs(id.value.Trim(), name.value.Trim());
                modal.Close();
                Saved(then);
                return false;   // 已经关了；接着做的事可能又弹出别的
            }));
            id.schedule.Execute(() => id.Focus());
        }

        void Revert()
        {
            if (!session.HasFile) { modal.Alert("恢复", "这一关还没有存过，没有可以恢复的。"); return; }
            if (session.Dirty) modal.Ask("恢复", "丢掉没有保存的改动，重新读文件？", null, ("恢复", () => Open(session.Id)));
            else Open(session.Id);
        }
    }
}
