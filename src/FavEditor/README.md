# Resp2FavEditor —— 重生2：我独自逆袭 好感度 / 属性 / 实时修改器

WinForms（net8.0-windows，x64）中文图形界面修改器，三个页签：
**好感度（存档）**、**属性（存档）**、**实时（游戏运行中）**。

## 构建

```powershell
$env:NUGET_PACKAGES='O:\DSH小鲸鱼\重生2修改器\src\nugetcache'
cd O:\DSH小鲸鱼\重生2修改器\src\FavEditor
dotnet build -c Release
```

产物：`bin\Release\net8.0-windows\Resp2FavEditor.exe`（依赖 .NET 8 桌面运行时，x64）。

### 关于 MemEdit 的引用方式（重要）

本项目把 `src\MemEdit` 编译出的 `MemEdit.dll` 用 `<Reference>` + `HintPath` 引用，而不是 `ProjectReference`。
原因：本机沙箱禁止 MSBuild 子节点通信，**只要项目图达到 3 个项目**，并行 MSBuild 下 restore 的
project-path-walk 会静默失败（输出“0 个错误 + 生成失败”，只有 `-m:1` 才能过）。
用 DLL 引用把图压回 2 个项目后，标准命令 `dotnet build -c Release` 才能直接成功。

- MemEdit 源码变了要先重编它：`dotnet build src\MemEdit\MemEdit.csproj -c Release`（本项目构建时会检查 DLL 是否存在并给出提示）。
- 在正常桌面环境 / CI 上想改回 ProjectReference：`dotnet build -c Release -p:UseMemEditProject=true`。

## 运行

双击 `Resp2FavEditor.exe`；默认读取 `%USERPROFILE%\AppData\LocalLow\ProudmateEntertainment\重生2我独自逆袭\SaveData.dat`。
也可带路径启动：`Resp2FavEditor.exe --dat "D:\某处\SaveData.dat"`。

## 命令行（静默，供验收/自动化）

| 命令 | 作用 | 退出码 |
| --- | --- | --- |
| `--selftest` | 无界面自检 19 项（含真实存档副本的好感度/属性端到端） | 0=全通过 |
| `--e2e "<存档路径>"` | 对指定存档做「副本端到端」：读→改→写→重新解密校验→还原备份；**源存档只读**，前后 SHA-256 对比 | 0=通过 |
| `--smoke [--dat "<存档>"]` | 真建窗口跑一次启动载入，2.5 秒后写 `smoke_report.txt` 并退出 | 0=正常 |

```powershell
$exe = "O:\DSH小鲸鱼\重生2修改器\src\FavEditor\bin\Release\net8.0-windows\Resp2FavEditor.exe"
& $exe --selftest; $LASTEXITCODE
& $exe --e2e "C:\Users\15779\AppData\LocalLow\ProudmateEntertainment\重生2我独自逆袭\SaveData.dat"; $LASTEXITCODE
```

> 从脚本里用 `Start-Process` 起 `--smoke` 时请重定向 stdout/stderr，否则 GUI 进程会一直持有父进程的输出管道。

报告与日志都在 exe 同目录：`selftest_report.txt`、`e2e_report.txt`、`smoke_report.txt`、`logs\faveditor_yyyyMMdd.log`（含启动时的系统信息）。

## 页签 1：好感度（存档）

- 顶部：存档路径 + 浏览 + 重新读取 + 重新加载角色名；**存档槽下拉框**（30 个槽，默认 CurKey），切换槽重新 SelectSlot 并刷新。
- 游戏运行状态实时检测：运行中显示红字并**禁用保存**。
- 表格：勾选 / 代号 / 角色名 / 当前好感度 / 新好感度 / 状态；双缓冲不闪烁。
- 角色名取 `characters.json` 的 `display`，空回退代号；默认只显示 14 条常规角色，`legacy-alias` 旧键别名默认隐藏（可勾选显示）。
- 存档里没有记录的角色显示「无记录（可新增）」，填值即新建键。
- 批量设为 N（-999~999）+ 应用到勾选行/全部行；重置新值、全选、全不选。

## 页签 2：属性（存档）

- 列出**当前存档槽** Data 里所有 `property_Property_*`（不含 `*Favorability`，那些在好感度页）。
- 名称/分组/范围取自 `data\properties.json`（38 项 7 组）；未收录的键显示原始枚举名、归入「未收录」。
- 表格：勾选 / 属性名 / 键名 / 当前值 / 新值 / 范围 / 状态；可按分组筛选；可批量填值。
- 数值按该属性的 `min~max` 校验（如金钱 0~2000000000、道德可为负）。

## 页签 3：实时（游戏运行中）

- 「连接游戏」：`GameProcess.IsRunning` → `Attach` → **后台线程** `LiveSave.Discover`（1~10 秒，界面不卡），完成后填表。
- 若已载入存档，会把当前槽的属性数值作为**指纹**传给 `Discover`，优先命中与存档吻合的那本字典，避免改到上一次读档的残留。
- 表格与属性页一致；「自动刷新（1 秒）」勾上后每秒只读重读当前值；「应用改动」逐个 `SetValue` 并 `GetValue` 复核，失败项标红。
- 游戏退出 / 读不到值 → 自动判定断连并清空，不崩。连接失败时会提示可在命令行跑 `Resp2MemCli.exe list` 诊断。
- **实时模式完全不碰存档文件**，也不依赖 SaveCodec；改动只在游戏内存里生效，想在存档里留下需在游戏内正常存档。

## 安全设计（存档写盘）

1. **写盘白名单**：只允许改 `property_Property_ + properties.json 里的 key` 以及全部 `*avorability`（含 `LXYavorability` 这种少一个 F 的写法）；
   其它键（未收录属性、`property_Value_*`、`property_Event_*`、`Chat_*`、结构键、顶层键）一律拒绝写入并报错。
2. **双层差异守卫**：槽内只准白名单内的目标键变化，根对象只准该槽的 `<guid>_Data` 字符串变化；任何其它差异 → 拒绝写入。
3. **自动备份**：写盘前 `SaveFileCodec.Backup` 到存档同级 `FavEditorBackup\`（毫秒时间戳）。
4. **写后立刻复校**：重新解密读取，结构与预期一致、好感度+属性数值除用户改动项外零差异，否则**自动用备份还原**并明确报错。
5. **二次确认**：保存前列出「好感度 / 属性」两组改动（旧→新，含新增标注），默认按钮是「否」。
6. **防覆盖**：载入后存档文件大小/时间变了（游戏又存了档）→ 拒绝写入，提示重新读取。
7. 游戏运行中保存按钮禁用，保存逻辑里还会再检查一次。

## data\ 数据文件

- `characters.json`：18 个角色，字段 `key/enumValue/code/name/display/kind/confidence/evidence`，`kind` = heroine / easter-egg / unknown / legacy-alias。
- `properties.json`：`{schema,note,items:[{key,name,group,min,max,note}]}`，`key` 为去掉 `property_Property_` 前缀的枚举名。
- 两个文件都按「exe 目录 data\ → 向上逐级找仓库根 data\」查找；改文件后 1.5 秒内自动热重载；找不到就优雅降级，不报错。

## 已知限制

- 实时模式依赖 `LiveSave` 在内存里定位 `Dictionary<string,string>`：**必须在游戏内读档进入**才能定位；游戏版本变化可能导致定位失败。
- 实时写入变长数值时会往目标进程申请新页放伪造托管字符串（托管 GC 之后可能失效），所以建议写完后在游戏内正常存档一次把值落到存档。
- 实时页只列属性（不含好感度）；好感度的内存修改可通过同一套机制扩展，但当前未做。
- 存档写盘会把整份 JSON 重新序列化（中文转 `\uXXXX` 转义），语义等价、游戏可正常读取。
- 只处理好感度与属性；其它结构（事件、聊天、任务进度等）不改也改不了（白名单强制）。
