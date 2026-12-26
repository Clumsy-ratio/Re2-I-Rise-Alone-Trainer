# 重生2：我独自逆袭 修改器 · Re2: I Rise Alone Trainer

单机游戏《重生2：我独自逆袭》(Steam AppID 3816120) 的好感度 / 属性修改器，**同时支持改存档和改运行中内存**。

> 纯本地工具：不上传、不联网、不注入 DLL、不碰游戏安装目录。改之前自动备份。

| 能力 | 说明 |
| --- | --- |
| 好感度 | 18 个角色键逐个手动改（含 4 个无恋爱线支线角色） |
| 属性 | 金钱 / 体力(行动力) / 智慧 / 魅力 / 道德 / 酒量 / 执行力 / 压力 / 技能点 / 战斗参数等，共 49 个键 |
| 实时模式 | 游戏不用退，直接读写运行中进程的内存（IL2CPP 托管堆里定位 `Dictionary<string,string>`） |
| 安全 | 自动备份 + 白名单守卫（只允许好感度与属性键变化）+ 写后重新解密复校 + 失败自动还原 |

单机游戏《重生2：我独自逆袭》的存档好感度修改工具。支持**逐个角色手动设置**对玩家的好感度。

## 原理（逆向结论）

游戏是 Unity 2021.3.45f2c1 + IL2CPP，使用 Odin Serializer / LitJson，存档文件：

```
%USERPROFILE%\AppData\LocalLow\ProudmateEntertainment\重生2我独自逆袭\SaveData.dat
```

存档加密方式（来自 `FrameWork.Tool.Decrypt` / `Encrypt` 的反汇编）：

| 项目 | 值 |
| --- | --- |
| 算法 | AES（RijndaelManaged） |
| 密钥来源 | `Convert.FromBase64String("kujs1kkdlo4454GG00105sajuklmbkdl")` → 24 字节 |
| 密钥长度 | 192 位 |
| 模式 | **ECB** |
| 填充 | **PKCS7** |
| IV | 未设置（ECB 不使用） |
| 明文编码 | UTF-8 JSON |

解密后的结构：

```jsonc
{
  "CurKey": "<当前存档槽 GUID>",
  "_saveKeyStr": "[\"guid\", ...]",          // 30 个存档槽
  "<guid>_Data": "<该槽 SavedData 的 JSON 文本>",
  ...
}
```

`SavedData` = `{ Time, Key, Round, SavedName, isNew, isStart, is360, event360Key, Data }`，
其中 `Data` 是 `字典<string,string>`，**好感度就是里面的**：

```
Data["property_Property_<角色代号>Favorability"] = "整数文本"
```

读取入口对应 `FrameWork.Tool.GetProperty(dict, name, type)` → `dict["property_" + type + "_" + name]`，好感度 `type = "Property"`。


## 角色对照表（好感度键）

键名规则：`Data["property_Property_<代号>Favorability"] = "整数"`

| 枚举值 | 存档键 | 代号 | 显示名 | 类型 |
| --- | --- | --- | --- | --- |
| 13 | `MMFavorability` | MM | 妹妹 | heroine |
| 8 | `BZPFavorability` | BZP | 包租婆 | heroine |
| 12 | `LQTFavorability` | LQT | 李青铜 | heroine |
| 9 | `WDLYFavorability` | WDLY | 维多利亚 | heroine |
| 10 | `XFPFavorability` | XFP | 小富婆 | heroine |
| 11 | `XXGFavorability` | XXG | 吸血鬼（安冉） | heroine |
| 14 | `LBNFavorability` | LBN | 婉瑜（酒吧老板娘） | heroine |
| 18 | `XJMFavorability` | XJM | 林小雨（洗脚妹） | heroine |
| 20 | `MSFavorability` | MS | 余月（秘书） | heroine |
| 31 | `PZFavorability` | PZ | 盆栽（彩蛋） | easter-egg |
| 15 | `ZXSNFavorability` | ZXSN | （未确定） | unknown |
| 16 | `DBNFavorability` | DBN | （未确定） | unknown |
| 17 | `LJFavorability` | LJ | （未确定） | unknown |
| 19 | `NAMFavorability` | NAM | （未确定） | unknown |
| 51 | `TSGSNFavorability` | TSGSN | 小富婆 | legacy-alias |
| 52 | `XXSNFavorability` | XXSN | 吸血鬼 | legacy-alias |
| 53 | `WYFavorability` | WY | 婉瑜 | legacy-alias |
| 54 | `LXYavorability` | LXY | 林小雨 | legacy-alias |

说明：

- `kind = legacy-alias` 的 4 项（TSGSN/XXSN/WY/LXY）是**旧键别名**，游戏读档时会把它们自动改写成新键（TSGSN→XFP、XXSN→XXG、WY→LBN、LXY→XJM）。修改器默认隐藏它们，避免新旧键自相矛盾。
- `PZ` 是「盆栽」（`ZhiWuNian` 植物娘）的彩蛋好感度，不是人类角色，但仍可修改。
- `ZXSN / DBN / LJ / NAM` 这 4 个代号在游戏的 `RoleData` 里没有任何绑定（不在女主恋爱线数据中），只出现在「一键加好感道具」的属性列表里，因此中文名未能静态确定。它们在修改器里显示为代号，可正常修改数值；若你知道游戏里对应谁，直接编辑 `data/characters.json` 的 `display` 字段即可。

证据来源：游戏目录自带的 `重生2我独自逆袭_BackUpThisFolder_ButDontShipItWithYourGame/il2cppOutput/` 中的 IL2CPP 转 C++ 文件**保留了原始 C# 注释**，例如：

```
// if (dic.GetProperty(nameof(PropertyTypeValue.BZPFavorability),nameof(PropertyType.Property))>0)
//     allSprite.AddRange(BaoZhuPo.GetSprites());
```

以及 `FrameWork.RoleLoveData.RoleData` 的 10 个字段：`XiaoFuPo / GonShiLaoBan / BaoZhuPo / XiXueGui / MeiMei / LiQinTon / LinXiaoYu / ZhiWuNian / MiShu / JiuBaLaoBan`。


## 两种修改模式

### 1) 离线（改存档）

退出游戏后运行 `Resp2FavEditor.exe`，选存档槽 → 改值 → 保存。适合一次性大改。

### 2) 实时（改内存，游戏不用退）

游戏运行中打开程序 →「实时」页 →「连接游戏」。程序会扫描游戏进程内存，直接定位 `SavedData.Data` 里那份属性字典并改值。

原理（不依赖硬编码指针，抗更新）：

1. 扫内存找 UTF-16 的 `property_` 字符串对象（IL2CPP 托管字符串布局：`klass@0x0 / monitor@0x8 / length@0x10 / chars@0x14`），并用 `klass->name == "String"` 校验；
2. 全内存找指向这些字符串的 8 字节指针 —— 命中的就是 `Dictionary<string,string>` 的 `Entry.key`（Entry 步长 0x18：`hashCode/next/key@0x8/value@0x10`）；
3. `entry+0x10` 读出值指针，按托管字符串解析成整数；
4. 写值：位数不变或变短时原地改 `length` + 字符；变长时在目标进程 `VirtualAllocEx` 申请一页，伪造一个托管字符串（复制原 `klass` 指针）并替换 `value` 指针。

冒烟验证：`dotnet run --project src/MemEditSelfTest` —— 会起一个伪造 IL2CPP 内存布局的子进程，让扫描器真实跑一遍（读、等长写、变短写、变长写、负数、不存在键），15 项全绿才算通过。

已知限制：

- 必须已经进游戏并读到档（主菜单没有属性数据，扫描会提示「先读档」）；
- 游戏更新后属性枚举名不变就仍然可用；如果哪天改了键名规则，需要改 `MemEdit/LiveSave.cs` 的前缀常量；
- 实时改动只在内存里，游戏内正常存档后才会落盘；
- 若打开进程失败（err=5），用管理员身份运行。

## 目录

- `src/SaveCodec` — 存档加解密与读写库（核心）
- `src/FavEditor` — WinForms 图形修改器（主交付物）
- `src/FavCli` — 命令行工具（存档：好感度 + 属性）
- `src/MemEdit` — 实时内存读写引擎（扫描 + 读写属性）
- `src/MemCli` — 命令行工具（实时内存）
- `src/MemEditSelfTest` — 内存引擎模拟自测
- `src/SelfTest` — 编解码自检（字节级往返校验）
- `src/DisAsm` — 逆向时使用的 Iced 反汇编器
- `data/characters.json` — 角色代号 → 中文名映射
- `tools/il2cppdumper` — 逆向产物（dump.cs / il2cpp.h / script.json / stringliteral.json）

## 使用

1. **完全退出游戏**（含后台进程）。
2. 运行 `Resp2FavEditor.exe`。
3. 选择存档槽 → 修改各角色好感度 → 点「保存到存档」。
4. 保存前会自动备份到存档同级的 `FavEditorBackup\` 目录。

> Steam 云同步开启（AppID 3816120）。若启动游戏时提示云存档冲突，请选择**本地文件**，否则云端的旧档会覆盖修改。

## 构建

```powershell
$env:NUGET_PACKAGES="O:\DSH小鲸鱼\重生2修改器\src\nugetcache"
dotnet build src\FavEditor\Resp2FavEditor.csproj -c Release
```

## 免责声明

仅供单人离线游戏自用。使用前请务必备份存档（工具会自动备份，但请自行确认备份目录存在）。
在线/联机场景下使用第三方修改工具可能违反服务条款，作者不承担因此产生的任何后果。
如果游戏后续更新导致存档格式或内存结构变化，本工具可能失效。

## 许可

代码仅供学习与个人使用。
