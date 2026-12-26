# Resp2FavEditor —— 重生2：我独自逆袭 好感度修改器

WinForms（net8.0-windows）中文图形界面，用来逐个修改《重生2：我独自逆袭》存档里各角色对玩家的好感度。

## 构建

```powershell
$env:NUGET_PACKAGES='O:\DSH小鲸鱼\重生2修改器\src\nugetcache'
cd O:\DSH小鲸鱼\重生2修改器\src\FavEditor
dotnet build -c Release
```

产物：`bin\Release\net8.0-windows\Resp2FavEditor.exe`（依赖 .NET 8 桌面运行时）。
构建时如果仓库根的 `data\characters.json` 存在，会自动复制到 `bin\...\data\`。

## 运行

直接双击 `Resp2FavEditor.exe`；默认读取 `%USERPROFILE%\AppData\LocalLow\ProudmateEntertainment\重生2我独自逆袭\SaveData.dat`。
也可以带路径启动：`Resp2FavEditor.exe --dat "D:\某处\SaveData.dat"`。

## 命令行（静默，供验收/自动化）

| 命令 | 作用 | 退出码 |
| --- | --- | --- |
| `--selftest` | 无界面自检 13 项（含真实存档副本端到端） | 0=全通过 |
| `--e2e "<存档路径>"` | 对指定存档做「副本端到端」：读→改→写→重新解密校验→还原备份；**源存档只读**，前后 SHA-256 对比 | 0=通过 |
| `--smoke [--dat "<存档>"]` | 真建窗口跑一次启动载入，2.5 秒后写 `smoke_report.txt` 并退出 | 0=正常 |

示例：

```powershell
$exe = "O:\DSH小鲸鱼\重生2修改器\src\FavEditor\bin\Release\net8.0-windows\Resp2FavEditor.exe"
# 1) 自检
& $exe --selftest; $LASTEXITCODE
# 2) 真实存档验收（只读源文件，全部改动都在副本上）
& $exe --e2e "C:\Users\15779\AppData\LocalLow\ProudmateEntertainment\重生2我独自逆袭\SaveData.dat"; $LASTEXITCODE
```

> 从脚本里用 `Start-Process` 起 `--smoke` 时请重定向 stdout/stderr，否则 GUI 进程会一直持有父进程的输出管道。

报告文件都在 exe 同目录：`selftest_report.txt`、`e2e_report.txt`、`smoke_report.txt`；日志在 `logs\faveditor_yyyyMMdd.log`（含启动时的系统信息）。

## 功能

- 顶部：存档路径 + 浏览 + 重新读取 + 重新加载角色名；**存档槽下拉框**（30 个槽，默认 CurKey），切换槽会重新 SelectSlot 并刷新表格。
- 游戏运行状态实时检测（1.5 秒一轮）：运行中显示红字提示并**禁用保存按钮**。
- 表格：勾选 / 代号 / 角色名 / 当前好感度 / 新好感度（可填）/ 状态；双缓冲不闪烁；角色名取 `characters.json` 的 `display`，为空回退代号，绝不出现空白。
- 默认只显示 `kind` 为 heroine / easter-egg / unknown 的 14 条；`legacy-alias`（4 条旧键别名）默认隐藏，可用「显示旧键别名（不建议改）」复选框展开。
- 存档里还没有记录的角色（如 ZXSN/DBN/LJ/NAM）显示「无记录（可新增）」，填值即会新建对应键。
- 批量：`批量设为 N` + 应用到勾选行 / 应用到全部行；另有重置新值、全选、全不选。
- 底部：保存到存档 / 还原上一份备份 / 导出明文 JSON / 查看日志 / 打开日志目录。

## 安全设计（重点）

1. **只改好感度键**：写入前把「原始根 JSON」与「改后根 JSON」做逐叶子结构化比较（双层）：
   - 槽内只允许 `Data\property_Property_<代号>Favorability` 变化；
   - 根对象只允许该槽的 `<slotGuid>_Data` 字符串变化。
   任何其它差异 → 拒绝写入并列出差异，一个字都不写。
2. **自动备份**：写盘前调用 `SaveFileCodec.Backup`，备份到存档同级 `FavEditorBackup\`，文件名带毫秒时间戳。
3. **写后立刻复校**：重新从磁盘解密读取，结构必须与预期一致、好感度字典除用户改动项外零差异；否则**自动用备份还原**并明确报错。
4. **二次确认**：保存前列出所有改动（档位、文件、逐条 旧→新），默认按钮是「否」。
5. **防覆盖**：载入后若存档文件大小/时间变了（游戏又存了档），拒绝写入并提示重新读取。
6. **防误伤**：游戏进程在跑时保存按钮禁用且保存逻辑再过一遍检查。

## data\characters.json（定稿 schema）

```json
[{ "key": "MMFavorability", "enumValue": 13, "code": "MM", "name": "妹妹",
   "display": "妹妹", "kind": "heroine", "confidence": "high",
   "roleField": "MeiMei", "evidence": "..." }]
```

- 存档里的真实键 = `property_Property_` + `key`。
- `kind`：`heroine`（女主）/ `easter-egg`（彩蛋盆栽）/ `unknown`（未确认）/ `legacy-alias`（旧键别名，默认隐藏；带 `legacyOf` 指向新键）。
- 找不到文件时回退内置 18 代号（界面只显示代号），不会报错；文件改动后 1.5 秒内自动重载。

## 已知限制

- 只处理好感度；生命/金钱/QTE 等其他字段一律不碰（由守卫强制）。
- 旧键别名与主机新键同时写入可能自相矛盾，所以默认隐藏旧键别名。
- 存档格式如随游戏版本变化（键名或加密变化），需要重新适配。
