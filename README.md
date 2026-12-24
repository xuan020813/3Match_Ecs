# Match3Ecs

Unity 三消游戏的新工程：玩法核心是纯 C#，Unity 和后端编译同一份源码。背景、规矩和后续顺序见 [docs/brief.md](docs/brief.md)。

环境：Unity 6000.3.29f1、URP 17.3.0、.NET 10 SDK。

## 目录

| 目录 | 内容 |
|---|---|
| `Assets/Core/Ecs` | 底层：实体、组件存取、事件队列、事件记录、随机数、校验码。不认识棋子和棋盘 |
| `Assets/Core/Game` | 玩法：`Components` 组件、`Systems` 系统、`BoardRunner` 棋盘运行器 |
| `Assets/Core/Content` | 读写和检查内容文件，录像的格式 |
| `Assets/Authoring` | 棋子资产 `PieceAsset`；`Cards` 里一个组件一个卡片文件，Inspector 面板写在各自的 `#if UNITY_EDITOR` 里；`Editor` 负责导出 |
| `Assets/Client` | 画面：照事件记录播放，收集玩家操作；`Views` 里是挂在棋子预制体上的画面组件，一个文件管一件事 |
| `Assets/HotUpdate/Content` | 内容：`rules.json` 棋盘规则、`pieces/` 棋子（这两样由资产导出，不要手改）、`levels/` 关卡 |
| `Assets/HotUpdate/Pieces` | 全部棋子资产，直接平铺，不放别的 |
| `Assets/Settings/BoardRules.asset` | 棋盘规则资产，在棋子窗口里改 |
| `Assets/HotUpdate/Art` | `Pieces` 里每种棋子一个文件夹，放预制体、图、特效，`Common` 是共用的动画、特效、底板 `MovablePiece`（没配图时的边框和名字也在上面）和没有预制体时用的 `Fallback`；`Shaders` 是着色器 |
| `Assets/Tests` | 在 Unity 里跑的测试 |
| `dotnet` | 后端校验 `Server`、开发工具 `Tools`、测试 `Tests`，以及编译 `Assets/Core` 的三个工程 |

前三个程序集打开了 `No Engine References`，编译上就引用不到 Unity。

## 玩一局，再交给后端校验

1. 用 Unity 打开这个目录，打开 `Assets/Scenes/Play.unity`，点播放。拖动或先后点两格是交换。
2. 一局结束会自动存下录像，中途也可以点「保存录像」。文件在 `Replays/`，不入库。
3. 在 `dotnet` 目录下校验：

```powershell
dotnet run --project Server -- ../Assets/HotUpdate/Content ../Replays/<录像文件>
```

返回值 0 是有效且每一步都一致，1 是无效，2 是有效但客户端的盘面和后端不同。

## 测试

```powershell
dotnet test dotnet/Tests
```

Unity 里用 Window → General → Test Runner：EditMode 用同一份固定录像核对两边结果相同，PlayMode 在场景里自动玩完一局并存下录像。

有意改了规则或内容，结果就会变，这时要重录固定录像；规则代码变了还要给 `BoardRunner.RulesVersion` 加一：

```powershell
dotnet run --project dotnet/Tools -- record Assets/HotUpdate/Content demo 20261222 Assets/Tests/EditMode/demo-replay.json
```

测每一步的耗时和内存：

```powershell
dotnet run -c Release --project dotnet/Tools -- bench Assets/HotUpdate/Content demo 300
```

## 资源加载和热更

能热更的资源都放在 `Assets/HotUpdate`，用 YooAsset 打成资源包，不放 `Resources`。代码里只通过 `GameAssets` 加载，位置写相对 `Assets/HotUpdate` 的路径。

场景 `Play` 里的 `PlayController` 上选「资源从哪里来」：

| 选项 | 用途 |
| --- | --- |
| 编辑器里直接读，不打包 | 平时开发 |
| 随安装包的资源包 | 用菜单「Match3 → 打资源包（出安装包前）」打好的那份，不联网 |
| 从服务器更新 | 开局前先查版本、下载缺的文件，再载入；要填服务器地址 |

发一次热更：菜单「Match3 → 打资源包（只更新服务器）」，再把 `Bundles/Upload` 里的内容传到服务器。在本机试的话，用 `python -m http.server 8090 --directory Bundles/Upload` 当服务器，地址填 `http://127.0.0.1:8090`。

## 加一个棋子

1. 菜单 Match3 → 棋子 打开棋子窗口，点「新建 → 棋子」，填编号和名字，选放在哪个目录。资产放在 `Assets/HotUpdate/Pieces`，文件名就是编号；预制体会一起建好，和图、特效都放在 `Assets/HotUpdate/Art/Pieces/<编号>`。
2. 左边是数据：用「添加组件」挑组件、填参数；每个组件都带说明，可以搜，点一下就加上，能连着加好几个。这时已经能玩了，还没配图的棋子显示成边框和名字。
3. 右边是画面：卡片跟着左边的组件自动增减，只要把图、动画和特效拖进格子里。
   - 「公用」每个棋子都有：不会动的放「主图」；自己会动的把特效放到「本体动画」，再选它平常、生成、落地时各播哪一段。
   - 左边移除一个组件，对应的卡片还空着就跟着去掉；已经配过东西的会留着，写上「数据里没有了」，由你决定要不要移除。留着也不会在游戏里起作用。
   - 「外观沿用」选底板或另一个棋子：没有自己配的地方都和它一样，它改了也跟着变，例如双无人机沿用无人机。换了沿用谁，自己配过的都还在。
   - 换「外观沿用」和「本体动画」会马上存盘，不能用 Ctrl+Z 撤销，要改回去就再选一次。
   - 分横竖的棋子多一张「方向-横竖」卡片，横竖各配一份本体、描边和爆炸特效；没配的就用「公用」和别的卡片里的。
   - 要手动调位置、大小，点「打开预制体」。在里面自己加过或删过物体的，就不能再换「外观沿用」了，窗口会说明是哪一个。
4. 右边中间是预览：一个能直接上手玩的小棋盘，规则和画面都和游戏里一样，几列几行可以改。蓝框里的是本棋子，带紫点的只作参考。最左边列表里的小图也是用这个棋盘画的，不用另外配。
   - 从最左边的列表把棋子拖上来，会按规则掉到底；拖向旁边是交换，拖向空格是换不动，滚轮换颜色、横竖。
   - 点一下做什么在右边的「点击」里选：默认是销毁；选匹配、溅射或爆炸，就对那一格造成 1 点这种伤害，不带颜色，也不波及旁边。扣了几点血、吃不吃这种伤害，写在时间轴上面。
   - 右边自动列出这个手势的时间轴，点或拖可以看某一刻；拖回开头就是手势之前，可以再试一次。速度只影响预览。
   - 会爆炸的棋子在「爆炸」这张画面卡片里配特效；配了「前摇特效」就先演完它再炸。爆炸从中心往外波及，每远一格晚多久，在场景里 `BoardView` 的播放节奏上统一调。
   - 最下面一行「占用该格」是死亡以后，上面的棋子隔多久才能掉过这一格，和特效多长无关；只有这一列要等，别的列照常掉。它只影响播放，不导出，后端也不知道。
5. 改完点上面的「保存」，或者在这个窗口里按 Ctrl+S：棋子、它们的预制体和棋盘规则一起存。没存的棋子名字后面带 `*`。存盘时自动导出到 `Assets/HotUpdate/Content/pieces`，游戏和后端读的都是导出的那份。有问题的棋子不会导出，Inspector 和控制台里会说明原因。

棋子多了就分目录：目录是 `Assets/HotUpdate/Pieces` 下的子文件夹，可以一级套一级。把棋子拖到目录上，或右键「移到目录」，就是移过去；目录上右键可以新建、改名、删除（空的才能删）。编号在全部目录里不能重复。目录只是为了好找，导出的内容不分目录，所以换目录不影响关卡、规则、录像和后端。

## 改棋盘规则

棋子窗口左边列表最上面是「棋盘规则」，存盘时导出到 `Assets/HotUpdate/Content/rules.json`。

- 匹配：点格子涂形状，选它生成什么棋子；拖左边的把手换先后，越靠上越优先。生成的棋子分横竖，就在「方向」里选横、竖或随机。
- 组合：玩家把哪两个棋子互换，会变成什么。变成的棋子也分横竖，就照用掉的那个的方向。

有问题的规则不会导出，面板下面和控制台里会说明是第几行、什么原因。

## 加一种新玩法

1. 在 `Assets/Core/Game/Components` 写组件，只放数据，字段只能是 `int`、枚举、开关 `YesNo` 或由它们组成的结构；标上 `[Serializable]` 和 `[Component("名字", "该组件允许……")]`，后面那句话会显示在卡片上；在 `GameComponents` 末尾登记。
2. 在 `Assets/Authoring/Cards` 给它写一个卡片文件。面板默认按参数自动画，想要专门的控件就重写 `DrawInspector`。
3. 在 `Assets/Core/Game/Systems` 写系统，实现关心的时刻（上场、点击、交换、死亡）；在 `GameSystems` 末尾登记。
4. 要有自己的画面，就在 `Assets/Client/Runtime/Views` 写一个 `PieceViewPart`，标上 `[ViewOf(typeof(组件))]` 和 `[Label("卡片上的名字")]`，只重写用得到的时刻（上场、生成、交换、下落、死亡……）。纯规则的组件不用写。
5. 不需要改已有的系统。需要改的话，先停下来想想是不是划分错了。

「寻路」要多一种挑终点的办法，不用写组件：在 `SeekRule` 加一项并写上说明，`SeekOrder` 多留一个位置，`SeekSystem` 里写怎么算。面板的下拉会自己多出这一项。

## 还没有做

- 关卡编辑器。关卡现在还是手写的 JSON。
- 彩球、超级彩球，和它们在棋盘规则里的行。
- 火箭被没露出来的橡子挡住。现在火箭总是打满一整排。
- 无人机爆炸时的震屏。旧工程里有，没有搬。
- 关卡目标、分数、胜负。现在步数用完就结束。
- 斜着滑落。棋子只往正下方掉，会穿过没有格子的地方；被挡住的格子下面会空着。
- FMOD 音效。水果的收集特效和提示动画已经搬来，要等做了目标和提示才会用到。
- 资源服务器的正式地址，和资源包加密。
- 代码热更（HybridCLR）。
- 提示、无解时洗牌、多格棋子的移动。
