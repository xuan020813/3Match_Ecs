# Match3Ecs

Unity 三消游戏的新工程：玩法核心是纯 C#，Unity 和后端编译同一份源码。背景、规矩和后续顺序见 [docs/brief.md](docs/brief.md)。

环境：Unity 6000.3.29f1、URP 17.3.0、.NET 10 SDK。

## 目录

| 目录 | 内容 |
|---|---|
| `Assets/Core/Ecs` | 底层：实体、组件存取、事件队列、事件记录、随机数、校验码。不认识棋子和棋盘 |
| `Assets/Core/Game` | 玩法：`Components` 组件、`Systems` 系统、`BoardRunner` 棋盘运行器 |
| `Assets/Core/Content` | 读取和检查内容文件，录像的格式 |
| `Assets/Client` | 画面：照事件记录播放，收集玩家操作 |
| `Assets/Resources/Content` | 内容：`rules.json` 棋盘规则、`pieces/` 一个棋子一个文件、`levels/` 关卡 |
| `Assets/Tests` | 在 Unity 里跑的测试 |
| `dotnet` | 后端校验 `Server`、开发工具 `Tools`、测试 `Tests`，以及编译 `Assets/Core` 的三个工程 |

前三个程序集打开了 `No Engine References`，编译上就引用不到 Unity。

## 玩一局，再交给后端校验

1. 用 Unity 打开这个目录，打开 `Assets/Scenes/Play.unity`，点播放。拖动或先后点两格是交换，点炸弹是引爆。
2. 一局结束会自动存下录像，中途也可以点「保存录像」。文件在 `Replays/`，不入库。
3. 在 `dotnet` 目录下校验：

```powershell
dotnet run --project Server -- ../Assets/Resources/Content ../Replays/<录像文件>
```

返回值 0 是有效且每一步都一致，1 是无效，2 是有效但客户端的盘面和后端不同。

## 测试

```powershell
dotnet test dotnet/Tests
```

Unity 里用 Window → General → Test Runner：EditMode 用同一份固定录像核对两边结果相同，PlayMode 在场景里自动玩完一局并存下录像。

有意改了规则或内容，结果就会变，这时要重录固定录像；规则代码变了还要给 `BoardRunner.RulesVersion` 加一：

```powershell
dotnet run --project dotnet/Tools -- record Assets/Resources/Content demo 20261222 Assets/Tests/EditMode/demo-replay.json
```

测每一步的耗时和内存：

```powershell
dotnet run -c Release --project dotnet/Tools -- bench Assets/Resources/Content demo 300
```

## 加一个棋子

在 `Assets/Resources/Content/pieces` 下新建一个文件，挑组件、填参数，再放一个同名的预制体到 `Assets/Client/Resources/Pieces`。写错的地方，载入时会一次列全。

## 加一种新玩法

1. 在 `Assets/Core/Game/Components` 写组件，只放数据，字段只能是 `int`、枚举或由它们组成的结构；在 `GameComponents` 末尾登记。
2. 在 `Assets/Core/Game/Systems` 写系统，实现关心的时刻（上场、点击、交换、死亡）；在 `GameSystems` 末尾登记。
3. 不需要改已有的系统。需要改的话，先停下来想想是不是划分错了。

## 还没有做

- 棋子编辑器、关卡编辑器。
- 连线合成炸弹，两颗炸弹交换的 9×9。现在炸弹来自关卡的摆放和少量补充，交换两颗炸弹时各炸各的。
- 关卡目标、分数、胜负。现在步数用完就结束。
- 斜着滑落。棋子只往正下方掉，会穿过没有格子的地方；被挡住的格子下面会空着。
- 波及伤害：类型留好了，还没有系统发起它。
- 水果的动画、特效和 FMOD 音效。画面目前只有移动和缩小。
- 提示、无解时洗牌、多格棋子的移动。
