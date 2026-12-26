# 好感度枚举 → 角色中文名 映射说明

数据文件：`data/characters.json`（18 条，覆盖 `PropertyTypeValue` 中全部 `*Favorability` 成员）。
生成时间：2026-12-26。

## 一、核心证据来源（按强度排序）

1. **游戏自带 il2cpp C++ 输出（最强，代码级绑定）**
   `G:\SteamLibrary\steamapps\common\重生2我独自逆袭\重生2我独自逆袭_BackUpThisFolder_ButDontShipItWithYourGame\il2cppOutput\Assembly-CSharp__*.cpp`
   该目录是 IL2CPP 转出的 C++，且保留了原 C# 行注释。其中 `GameDataMrg` 的
   `GetPropertyNorEquip` 与地图角色贴图逻辑直接写出了“枚举成员 → 角色字段”的对应，例如：

   ```
   // if (dic.GetProperty(nameof(PropertyTypeValue.BZPFavorability),nameof(PropertyType.Property))>0)
   //     allSprite.AddRange(BaoZhuPo.GetSprites());
   ```
   （Assembly-CSharp__2.cpp:10761-10781）

   同一函数里依次绑定：MM→MeiMei、LBN→JiuBaLaoBanNian、BZP→BaoZhuPo、LQT→LiQinTon、
   XFP→XiaoFuPo、WDLY→GonShiLaoBan、XXG→XiXueGui、XJM→XiJiaoMei、MS→MiShu、PZ→PenZai。

2. **旧存档键重定向（同一函数，确认 4 组“同一角色的两个键”）**
   Assembly-CSharp__3.cpp:21392-21928：
   `TSGSNFavorability → XFPFavorability`、`XXSNFavorability → XXGFavorability`、
   `WYFavorability → LBNFavorability`、`LXYavorability → XJMFavorability`。
   即 51~54 这 4 个键是 8~20 区间同名角色的**旧键别名**（游戏读档时兼容改写）。

3. **类字段与资源名（拼音佐证）**
   - `dump.cs:161457 MapLoadData`：MeiMei / GonShiLaoBan / BaoZhuPo / LiQinTon / XiaoFuPo /
     JiuBaLaoBanNian / XiXueGui / XiJiaoMei / MiShu / PenZai。
   - `aa/catalog.json`：`Assets/FrameWork/Asset/Role/MapBaoZhuPo.png`、
     `MapLiQinTon.png`、`MapLinXiaoYu.png`、`MapWeiDuoLiYa.png`、`Chat/MiShu_YuYue.asset` 等。
   - 本地化文本包（`aa/StandaloneWindows64/qncdfgohi97` 内可读片段）读到
     `老板娘|Wan Yu|婉瑜`、`7|晓琪|Xiao Qi`、`8|熙恩|Xi En` 等行。

4. **官方演员表（外部交叉验证）**
   百度百科词条「重生2我独自逆袭」演员表（15 位）：赵雪敏 饰 妹妹、严冉 饰 安冉（吸血鬼）、
   钟小淇 饰 晓琪、桥曜娜 饰 婉瑜、麦嘉怡 饰 李青铜、vamoko 饰 包租婆、玛萨咪OvO 饰 熙恩、
   钟婉淇 饰 林小雨、章滢 饰 维多利亚、AIGC豆妹 饰 余月、77 饰 欧利艾、程坤 饰 坤拳、
   郑元 饰 马老师、Jerry 饰 叶六、许永旭 饰 贷款人。
   Steam AppID 3816120，开发 ProudmateEntertainment（爆米互动娱乐）。

## 二、逐条对照表

| 枚举值 | key | 代号 | 中文名 | 置信度 | 依据 |
|---|---|---|---|---|---|
| 8 | BZPFavorability | BZP | 包租婆 | high | 代码 BZP→BaoZhuPo；演员表 vamoko 饰 包租婆 |
| 9 | WDLYFavorability | WDLY | 维多利亚 | high | 代码 WDLY→GonShiLaoBan（公司老板）；演员表 章滢 饰 维多利亚 |
| 10 | XFPFavorability | XFP | 小富婆 | high | 代码 XFP→XiaoFuPo |
| 11 | XXGFavorability | XXG | 吸血鬼 | high | 代码 XXG→XiXueGui；演员表 严冉 饰 安冉（吸血鬼） |
| 12 | LQTFavorability | LQT | 李青铜 | high | 代码 LQT→LiQinTon；演员表 麦嘉怡 饰 李青铜 |
| 13 | MMFavorability | MM | 妹妹 | high | 代码 MM→MeiMei；演员表 赵雪敏 饰 妹妹 |
| 14 | LBNFavorability | LBN | 婉瑜（酒吧老板娘） | high | 代码 LBN→JiuBaLaoBanNian；WY 别名重定向到 LBN；演员表 桥曜娜 饰 婉瑜=酒吧老板娘 |
| 15 | ZXSNFavorability | ZXSN | **未确定** | unknown | 仅见于“一键加好感”道具列表，无角色绑定 |
| 16 | DBNFavorability | DBN | **未确定** | unknown | 同上 |
| 17 | LJFavorability | LJ | **未确定** | unknown | 同上 |
| 18 | XJMFavorability | XJM | 林小雨（洗脚妹） | medium | 代码 XJM→XiJiaoMei；LXY 别名重定向到 XJM ⇒ 林小雨即洗脚妹 |
| 19 | NAMFavorability | NAM | **未确定** | unknown | 同上，无角色绑定 |
| 20 | MSFavorability | MS | 余月（秘书） | high | 代码 MS→MiShu；Chat/MiShu_YuYue.asset；演员表 AIGC豆妹 饰 余月 |
| 31 | PZFavorability | PZ | 盆栽（**非人物**） | high | 代码 PZ→PenZai；是“照顾盆栽”彩蛋，不是可攻略角色 |
| 51 | TSGSNFavorability | TSGSN | 小富婆（旧键） | medium | 读档重定向 TSGSN→XFP |
| 52 | XXSNFavorability | XXSN | 吸血鬼（旧键） | medium | 读档重定向 XXSN→XXG |
| 53 | WYFavorability | WY | 婉瑜（旧键） | high | 演员表 + 本地化“老板娘|Wan Yu|婉瑜” + 重定向 WY→LBN |
| 54 | LXYavorability | LXY | 林小雨（旧键） | high | 枚举名本身 + MapLinXiaoYu.png + 重定向 LXY→XJM |

## 三、必须注意的两点

1. **51~54 不是新角色**，而是 8~20 区间里 4 个角色的旧键（小富婆/吸血鬼/婉瑜/林小雨）。
   改档时如果同时写新旧两个键，正常情况只需改新键（XFP/XXG/LBN/XJM），旧键游戏会自动重定向；
   部分旧存档里可能只有旧键，所以两套都保留在表里。
2. **PZ(31) = 盆栽**，是场景里的盆栽好感度彩蛋，UI 上不要当人。

## 四、未确定的 4 个代号（ZXSN / DBN / LJ / NAM）

这 4 个枚举成员在**整个 il2cpp 输出中只出现一次**：
`Assembly-CSharp__7.cpp:48341/48347/48353/48365` 的“某个道具一键加好感”列表，
既没有绑定 `SpriteData` 字段，也没有出现在 `RoleLoveData`/`MapLoadData`/`Chat` 资源中，
说明它们要么是未启用/预留槽位，要么对应只在数据表（xlsx）里出现的 NPC。

因此 name 留空、confidence=unknown，**不猜测**。若要确定，唯一可行的办法是：
进游戏把某个角色的好感度改成非 0，导出存档看哪个 key 变化；或在角色面板逐个核对。

## 五、试过但走不通的路线（给后来者省时间）

| 路线 | 结果 |
|---|---|
| `stringliteral.json`（10508 条字面量） | 无任何中文角色名（游戏文本在资源包，字面量里只有系统提示与 AI 对话提示词） |
| `dump.cs` 里搜 BZP/WDLY/... | 只有 `PropertyTypeValue` 枚举定义本身，无角色名 |
| `resources.assets` / `sharedassets0,1,2,5,7,8,9` / `level7,8` 扫 UTF-8/UTF-16LE | “包租婆/婉瑜/林小雨/李青铜/维多利亚” 0 命中（文本在压缩 bundle 里） |
| `SharedAssets/aa/*.bundle` 原始字节扫描 | bundle 为 UnityFS+LZ4HC，只能读到零散 literal 片段（拿到“老板娘/婉瑜/熙恩/晓琪/按摩师”等行，但拿不全） |
| 手工实现 UnityFS 解析（LZ4 block 解码 + blocksInfo 定位） | blocksInfo 定位与解压未成功（cbis=263/ubis=491 的结构尺寸能对上 41 blocks + 1 node，但按 LZ4 解码不出合法块表），未继续 |
| `pip install UnityPy` | pypi 与清华镜像均取不到包（沙箱内网络不可用），无法用现成库解包 |
| `StreamingAssets/i55N8rvfL6a/**.txt` | 49707 个文件全是多语言 SRT 字幕（泰语/英语等），无角色表 |
| 游戏内 `SaveData.dat` | 1.9MB AES 加密，键不在静态资源里 |

**最终捷径**：`重生2我独自逆袭_BackUpThisFolder_ButDontShipItWithYourGame\il2cppOutput\Assembly-CSharp__*.cpp`
里保留了原始 C# 注释，是这座游戏的“活文档”，以后找任何 枚举→资源 的对应都先查它。
