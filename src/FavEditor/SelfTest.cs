using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using SaveCodec;

namespace Resp2FavEditor;

internal sealed class SelfTestCheck
{
    public string Id { get; init; }
    public string Name { get; init; }
    public string Status { get; set; }
    public string Detail { get; set; }
}

/// <summary>--selftest：无界面自检（含真实存档副本的端到端读写校验）。</summary>
internal static class SelfTest
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    private const int AttachParentProcess = -1;

    private static readonly List<SelfTestCheck> Checks = new List<SelfTestCheck>();

    public static int Run()
    {
        Checks.Clear();
        AppLog.Info("======== 自检开始 ========");

        Add("log", "日志文件写入", TestLog);
        Add("sysinfo", "系统信息采集", TestSysInfo);
        Add("characters", "角色名映射加载", TestCharacters);
        Add("displayname", "角色名显示降级（代号/代号（中文名））", TestDisplayName);
        Add("discover", "好感度键识别（合成存档）", TestDiscover);
        Add("build", "编辑构建与双层守卫（合成存档）", TestBuild);
        Add("guard", "守卫拦截非好感度改动", TestGuard);
        Add("range", "数值范围与解析", TestRange);
        Add("errtext", "异常提示文案", TestErrorText);
        Add("gameproc", "游戏进程检测", TestGameProcess);
        Add("backup", "备份目录定位", TestBackup);
        Add("props", "properties.json 解析", TestProperties);
        Add("policy", "写盘白名单（属性放行 / 其它键拦截）", TestPolicy);
        Add("propdiscover", "属性项识别（合成存档）", TestPropertyDiscover);
        Add("propbuild", "属性改动构建与守卫（合成存档）", TestPropertyBuild);
        Add("memedit", "MemEdit 程序集可加载 / 离线安全", TestMemEdit);

        string testSave = FindTestSave();
        if (string.IsNullOrEmpty(testSave))
        {
            Skip("slots", "多槽识别与切换（真实副本）", "未找到 out/test/SaveData.dat 副本");
            Skip("e2e", "真实存档副本端到端（读→改→写→校验→还原）", "同上");
        }
        else
        {
            Add("slots", "多槽识别与切换（真实副本）", () => TestSlots(testSave));
            Add("e2e", "真实存档副本端到端（读→改→写→校验→还原）", () => TestEndToEnd(testSave));
            Add("e2eprop", "真实存档副本端到端（属性写盘）", () => TestEndToEndProperty(testSave));

            CleanupWorkCopy();
        }

        return Report();
    }

    // ---------------- 检查项 ----------------

    private static string TestLog()
    {
        AppLog.Info("自检：日志写入测试");
        Ass(!string.IsNullOrEmpty(AppLog.LogFile), "日志文件路径为空");
        Ass(File.Exists(AppLog.LogFile), "日志文件没有生成：" + AppLog.LogFile);
        string head = "";
        try
        {
            var lines = File.ReadAllLines(AppLog.LogFile, Encoding.UTF8);
            if (lines.Length > 0) head = lines[0];
        }
        catch { }
        return AppLog.LogFile + "；首行 " + head;
    }

    private static string TestSysInfo()
    {
        string text = SysInfo.Describe();
        Ass(!string.IsNullOrEmpty(text), "系统信息为空");
        Ass(text.Contains("CPU"), "系统信息里没有 CPU 项");
        Ass(text.Contains("操作系统"), "系统信息里没有操作系统项");
        Ass(text.Contains(".NET 运行时"), "系统信息里没有 .NET 版本项");
        Ass(text.Contains("物理内存"), "系统信息里没有内存项");

        var lines = text.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
        var sb = new StringBuilder();
        sb.Append("采集 ").Append(lines.Length).Append(" 项：");
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].IndexOf("CPU：", StringComparison.Ordinal) >= 0 ||
                lines[i].IndexOf("操作系统：", StringComparison.Ordinal) >= 0 ||
                lines[i].IndexOf("物理内存：", StringComparison.Ordinal) >= 0)
            {
                sb.Append(" ｜ ").Append(lines[i].Trim());
            }
        }
        return sb.ToString();
    }

    private static string TestCharacters()
    {
        CharacterCatalog.Reload(true);
        var list = CharacterCatalog.Current;
        Ass(list.Count > 0, "角色表为空");
        Ass(list.Count >= CharacterCatalog.BuiltinCodes.Length, "角色数量少于内置代号数量");

        int withName = 0;
        string sample = "";
        foreach (var c in list)
        {
            if (string.IsNullOrWhiteSpace(c.Name)) continue;
            withName++;
            if (sample.Length == 0) sample = c.Code + "=" + c.Name;
        }
        string source = CharacterCatalog.LoadedPath == null ? "(未找到 characters.json，使用内置代号)" : CharacterCatalog.LoadedPath;

        // 有定稿文件时，按 kind 校验可显示集合
        if (!string.IsNullOrEmpty(CharacterCatalog.LoadedPath))
        {
            int heroine = 0, easter = 0, unknown = 0, legacy = 0;
            foreach (var c in list)
            {
                if (string.Equals(c.Kind, "heroine", StringComparison.OrdinalIgnoreCase)) heroine++;
                else if (string.Equals(c.Kind, "easter-egg", StringComparison.OrdinalIgnoreCase)) easter++;
                else if (string.Equals(c.Kind, "unknown", StringComparison.OrdinalIgnoreCase)) unknown++;
                else if (string.Equals(c.Kind, "legacy-alias", StringComparison.OrdinalIgnoreCase)) legacy++;
            }
            Ass(heroine + easter + unknown + legacy == list.Count, "有条目的 kind 未识别（共 " + list.Count + " 条，命名 " + (heroine + easter + unknown + legacy) + " 条）");
            Ass(legacy == 4, "legacy-alias 应为 4 条，实际 " + legacy);
            Ass(heroine + easter + unknown == 14, "默认可显示的常规角色应为 14 条，实际 " + (heroine + easter + unknown));
            Ass(heroine >= 1 && easter >= 1 && unknown >= 1, "kind 分布异常：heroine=" + heroine + " easter-egg=" + easter + " unknown=" + unknown);

            string displaySample = "";
            foreach (var c in list)
            {
                if (string.IsNullOrWhiteSpace(c.Display)) continue;
                displaySample = c.Code + "=" + c.Display;
                break;
            }
            Ass(displaySample.Length > 0, "没有任何条目带 display 字段");

            // 中文必须真正解码，不能是 \uXXXX 字面量
            string escaped = null;
            foreach (var c in list)
            {
                if (c.Name != null && c.Name.IndexOf("\\u", StringComparison.Ordinal) >= 0) { escaped = c.Code + ".name"; break; }
                if (c.Display != null && c.Display.IndexOf("\\u", StringComparison.Ordinal) >= 0) { escaped = c.Code + ".display"; break; }
            }
            Ass(escaped == null, "角色名出现了未解码的 \\uXXXX 转义：" + escaped);
            return "来源 " + source + "；角色 " + list.Count + " 个（heroine " + heroine + " / easter-egg " + easter + " / unknown " + unknown + " / legacy-alias " + legacy + "，默认显示 " + (heroine + easter + unknown) + " 条）；样例 " + displaySample;
        }

        return "来源 " + source + "；角色 " + list.Count + " 个（中文名 " + withName + " 个）" + (sample.Length > 0 ? "；样例 " + sample : "");
    }

    private static string TestDisplayName()
    {
        var a = new FavSlot { Code = "LBN", SaveKey = "k1", Name = "婉瑜（酒吧老板娘）", Kind = "heroine", Current = 1 };
        Ass(a.DisplayName == "婉瑜（酒吧老板娘）", "有 display 时应直接用 display，实际 " + a.DisplayName);

        var b = new FavSlot { Code = "ZXSN", SaveKey = "k2", Name = null, Kind = "unknown", Current = null };
        Ass(b.DisplayName == "ZXSN", "display 为空时应回退代号，实际 " + b.DisplayName);

        var c = new FavSlot { Code = "LJ", SaveKey = "k3", Name = "   ", Kind = "unknown", Current = null };
        Ass(c.DisplayName == "LJ", "空白名时应回退代号，实际 " + c.DisplayName);

        Ass(b.BaseStatus.Length > 0 && c.BaseStatus.Length > 0, "无记录的行必须有状态文案，不能是空白");
        Ass(b.CurrentText == "—", "无记录的当前值应显示 —，实际 " + b.CurrentText);
        Ass(a.KindLabel == "女主", "kind=heroine 的标签应为「女主」，实际 " + a.KindLabel);
        Ass(!a.IsLegacyAlias, "heroine 不应被当成旧键别名");

        var d = new FavSlot { Code = "WY", SaveKey = "k4", Name = "婉瑜", Kind = "legacy-alias", Current = 5 };
        Ass(d.IsLegacyAlias, "kind=legacy-alias 应被识别为旧键别名");
        Ass(d.KindLabel == "旧键别名", "旧键别名标签不对：" + d.KindLabel);
        return "display 优先 → 无名回退代号（永不为空）；kind 标签与旧键别名识别正常";
    }

    private static string TestDiscover()
    {
        string rootJson = BuildSyntheticRoot();
        var doc = SaveDocument.FromJson(rootJson);
        var slotRoot = ParseSlotRoot(doc.Root, "slot-a");
        var discovery = FavorabilityCatalog.Discover(slotRoot, CharacterCatalog.Current);

        int present = 0;
        FavSlot bzp = null;
        FavSlot mm = null;
        foreach (var s in discovery.Slots)
        {
            if (s.ExistsInSave) present++;
            if (string.Equals(s.Code, "BZP", StringComparison.OrdinalIgnoreCase)) bzp = s;
            if (string.Equals(s.Code, "MM", StringComparison.OrdinalIgnoreCase)) mm = s;
        }
        Ass(present == 3, "应有 3 个已有好感度记录，实际 " + present);
        Ass(bzp != null && bzp.Current == 19, "BZP 应识别为 19");
        Ass(mm != null && mm.Current == 5, "MM 应识别为 5");
        Ass(bzp.SaveKey == "property_Property_BZPFavorability", "BZP 存档键不对：" + bzp.SaveKey);
        return "识别到 " + present + " 个已有记录；BZP=19、MM=5；存档键 " + bzp.SaveKey;
    }

    private static string TestBuild()
    {
        string rootJson = BuildSyntheticRoot();
        var doc = SaveDocument.FromJson(rootJson);

        var edits = new List<FavEdit>();
        edits.Add(new FavEdit { Code = "BZP", SaveKey = "property_Property_BZPFavorability", OldValue = 19, NewValue = 999 });
        edits.Add(new FavEdit { Code = "LBN", SaveKey = "property_Property_LBNFavorability", OldValue = 0, NewValue = 500 });

        var plan = FavChangeEngine.BuildEditedJson(doc, rootJson, "slot-a", edits);
        Ass(plan.GuardOk, "守卫不应拒绝：" + plan.GuardMessage);
        Ass(plan.Applied.Count == 2, "应有 2 处改动，实际 " + plan.Applied.Count);
        Ass(plan.SlotDiffs.Count == 2, "槽内差异应为 2，实际 " + plan.SlotDiffs.Count);
        Ass(plan.RootDiffs.Count == 1, "根对象差异应为 1（slot-a_Data），实际 " + plan.RootDiffs.Count);

        var after = SaveDocument.FromJson(plan.NewRootJson);
        var slot = ParseSlotRoot(after.Root, "slot-a");
        var data = slot["Data"] as JsonObject;
        Ass(data != null, "改后 Data 丢失");
        Ass(data["property_Property_BZPFavorability"].ToString() == "999", "BZP 未写入 999");
        Ass(data["property_Property_LBNFavorability"].ToString() == "500", "LBN 新键未创建");
        Ass(data["Money"].ToString() == "100", "Money 被意外改动");
        Ass(data["Wisdom"].ToString() == "3", "Wisdom 被意外改动");

        var slotB = ParseSlotRoot(after.Root, "slot-b");
        var dataB = slotB["Data"] as JsonObject;
        Ass(dataB != null && dataB["Money"].ToString() == "1", "另一个槽被改动");
        return "2 处改动（含 1 处新增键）守卫通过；其它字段与另一个槽零差异";
    }

    private static string TestGuard()
    {
        string rootJson = BuildSyntheticRoot();
        var doc = SaveDocument.FromJson(rootJson);
        var edits = new List<FavEdit>();
        edits.Add(new FavEdit { Code = "BZP", SaveKey = "property_Property_BZPFavorability", OldValue = 19, NewValue = 999 });
        var plan = FavChangeEngine.BuildEditedJson(doc, rootJson, "slot-a", edits);
        Ass(plan.GuardOk, "正常改动被误拦：" + plan.GuardMessage);

        var tampered = SaveDocument.FromJson(plan.NewRootJson);
        var slot = ParseSlotRoot(tampered.Root, "slot-a");
        var data = slot["Data"] as JsonObject;
        Ass(data != null, "篡改测试找不到 Data");
        data["Money"] = "999";
        tampered.Root["slot-a_Data"] = slot.ToJsonString();
        string tamperedJson = tampered.Root.ToJsonString();

        var keys = new List<string>();
        foreach (var a in plan.Applied) keys.Add(a.SaveKey);
        var bad = FavChangeEngine.UnexpectedDiffs(rootJson, tamperedJson, keys);
        Ass(bad.Count >= 1, "守卫没有发现被篡改的 Money 字段（应发现）");

        bool foundMoney = false;
        foreach (var d in bad)
            if (d.Path.IndexOf("Money", StringComparison.Ordinal) >= 0) foundMoney = true;
        Ass(foundMoney, "守卫发现的差异里没有 Money");
        return "发现 " + bad.Count + " 处非预期差异（例如 " + bad[0].Path + "）";
    }

    private static string TestRange()
    {
        int v;
        Ass(FavValue.TryParse("0", out v) && v == 0, "0 解析失败");
        Ass(FavValue.TryParse("-999", out v) && v == -999, "-999 解析失败");
        Ass(FavValue.TryParse("  999 ", out v) && v == 999, "带空格的 999 解析失败");
        Ass(!FavValue.TryParse("", out v), "空串不应通过");
        Ass(!FavValue.TryParse("abc", out v), "abc 不应通过");
        Ass(!FavValue.TryParse("1.5", out v), "1.5 不应通过");
        Ass(FavValue.InRange(-999) && FavValue.InRange(999), "边界值应通过");
        Ass(!FavValue.InRange(1000) && !FavValue.InRange(-1000), "越界值不应通过");
        return "范围 " + FavValue.RangeText + "；边界与非法输入判定正确";
    }

    private static string TestErrorText()
    {
        string notSupported = ErrorText.For(new NotSupportedException("SaveCrypto 尚未实现"), "载入存档");
        Ass(notSupported.IndexOf("尚未实现", StringComparison.Ordinal) >= 0, "未实现异常的提示缺少说明");
        Ass(notSupported.IndexOf("载入存档失败", StringComparison.Ordinal) >= 0, "提示里没有带动作名");

        string notFound = ErrorText.For(new FileNotFoundException("x.dat 不在", "x.dat"), "载入存档");
        Ass(notFound.IndexOf("找不到存档文件", StringComparison.Ordinal) >= 0, "文件不存在的提示不对");

        string io = ErrorText.For(new IOException("被占用"), "写入存档");
        Ass(io.IndexOf("游戏已完全退出", StringComparison.Ordinal) >= 0, "IO 异常提示没有引导退出游戏");

        string other = ErrorText.For(new InvalidOperationException("boom"), "保存");
        Ass(other.IndexOf("日志", StringComparison.Ordinal) >= 0, "兜底提示没有提到日志");
        return "NotSupported / FileNotFound / IO / 兜底 四种文案均正常";
    }

    private static string TestGameProcess()
    {
        bool running = SaveFileCodec.IsGameRunning();
        return "IsGameRunning() 可用，当前返回 " + (running ? "运行中（界面会禁用保存）" : "未运行");
    }

    private static string TestBackup()
    {
        string fake = Path.Combine(AppContext.BaseDirectory, "selftest_nonexistent", "SaveData.dat");
        string dir = FavChangeEngine.BackupDirectory(fake);
        Ass(!string.IsNullOrEmpty(dir), "备份目录为空");
        Ass(dir.EndsWith("FavEditorBackup", StringComparison.OrdinalIgnoreCase), "备份目录命名与 SaveFileCodec.Backup 不一致：" + dir);
        string latest = FavChangeEngine.FindLatestBackup(fake);
        Ass(latest == null, "不存在的备份目录不应返回备份");
        return "备份目录约定 " + dir + "；无备份时返回 null";
    }

    private static string TestProperties()
    {
        PropertyCatalog.Reload(true);
        var all = PropertyCatalog.All;
        Ass(all.Count > 0, "properties.json 没有解析出任何属性");
        Ass(PropertyCatalog.LoadedPath != null, "没有找到 properties.json：" + (PropertyCatalog.LastError ?? ""));

        var money = PropertyCatalog.Find("Money");
        Ass(money != null, "缺口 Money 属性");
        Ass(money.DisplayName == "金钱", "Money 的中文名应为「金钱」，实际 " + money.DisplayName);
        Ass(money.Group != null && money.Group.Length > 0, "Money 没有分组");
        Ass(money.Min.HasValue && money.Max.HasValue, "Money 缺少范围");

        int withGroup = 0;
        var groups = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in all)
        {
            if (!string.IsNullOrWhiteSpace(p.Group)) { withGroup++; groups.Add(p.Group); }
        }
        Ass(withGroup == all.Count, "有条目缺少 group");
        return "来源 " + PropertyCatalog.LoadedPath + "；" + all.Count + " 项 / " + groups.Count + " 个分组；Money=金钱，范围 " + money.RangeText;
    }

    private static string TestPolicy()
    {
        PropertyCatalog.Reload(true);

        Ass(PropertyCatalog.IsWritableDataKey("property_Property_Money"), "属性键 Money 应允许写入");
        Ass(PropertyCatalog.IsWritableDataKey("property_Property_Stamina"), "属性键 Stamina 应允许写入");
        Ass(PropertyCatalog.IsWritableDataKey("property_Property_BZPFavorability"), "好感度键应允许写入");
        Ass(PropertyCatalog.IsWritableDataKey("property_Property_LXYavorability"), "LXYavorability 这种少 F 的好感度键也应允许写入");

        Ass(!PropertyCatalog.IsWritableDataKey("property_Property_NotInCatalog"), "未收录的 property_Property_* 不应允许写入");
        Ass(!PropertyCatalog.IsWritableDataKey("property_Value_Money"), "property_Value_* 不应允许写入");
        Ass(!PropertyCatalog.IsWritableDataKey("property_Event_x"), "property_Event_* 不应允许写入");
        Ass(!PropertyCatalog.IsWritableDataKey("Chat_LinXiaoYu"), "Chat_* 不应允许写入");
        Ass(!PropertyCatalog.IsWritableDataKey("Round"), "结构键 Round 不应允许写入");
        Ass(!PropertyCatalog.IsWritableDataKey("CurKey"), "顶层键 CurKey 不应允许写入");
        Ass(!PropertyCatalog.IsWritableDataKey(null) && !PropertyCatalog.IsWritableDataKey(""), "空键不应允许写入");

        return "放行：属性键 + 全部 *avorability；拦截：未收录属性 / property_Value_ / property_Event_ / Chat_ / 结构键";
    }

    private static string TestPropertyDiscover()
    {
        PropertyCatalog.Reload(true);
        string rootJson = BuildSyntheticRootWithProperties();
        var doc = SaveDocument.FromJson(rootJson);
        var slotRoot = ParseSlotRoot(doc.Root, "slot-a");
        var slots = PropertySlot.Discover(slotRoot);

        var keys = new List<string>();
        foreach (var s in slots) keys.Add(s.Key);

        Ass(keys.Contains("Money"), "应识别出 Money");
        Ass(keys.Contains("Stamina"), "应识别出 Stamina");
        Ass(!keys.Any(k => k.IndexOf("Favorability", StringComparison.OrdinalIgnoreCase) >= 0), "属性页不应包含好感度键");
        Ass(!keys.Contains("property_Value_Money"), "不应把 property_Value_* 当成属性");
        Ass(keys.Count == 2, "应正好识别 2 个属性，实际 " + keys.Count + "（" + string.Join(",", keys.ToArray()) + "）");

        string detail = "";
        foreach (var s in slots) detail += s.Key + "=" + s.CurrentText + "(" + s.DisplayName + ") ";
        return detail.Trim();
    }

    private static string TestPropertyBuild()
    {
        PropertyCatalog.Reload(true);
        string rootJson = BuildSyntheticRootWithProperties();
        var doc = SaveDocument.FromJson(rootJson);

        var edits = new List<FavEdit>();
        edits.Add(new FavEdit { Code = "金钱", SaveKey = "property_Property_Money", OldValue = 100, NewValue = 987654 });

        var plan = FavChangeEngine.BuildEditedJson(doc, rootJson, "slot-a", edits, PropertyCatalog.IsWritableDataKey);
        Ass(plan.GuardOk, "合法属性改动被拦截：" + plan.GuardMessage);
        Ass(plan.Applied.Count == 1, "应有 1 处改动，实际 " + plan.Applied.Count);
        Ass(plan.SlotDiffs.Count == 1, "槽内差异应为 1，实际 " + plan.SlotDiffs.Count);
        Ass(plan.RootDiffs.Count == 1, "根对象差异应为 1，实际 " + plan.RootDiffs.Count);

        var after = SaveDocument.FromJson(plan.NewRootJson);
        var slot = ParseSlotRoot(after.Root, "slot-a");
        var data = slot["Data"] as JsonObject;
        Ass(data != null, "改后 Data 丢失");
        Ass(data["property_Property_Money"].ToString() == "987654", "Money 未写入 987654");
        Ass(data["property_Property_Stamina"].ToString() == "7", "Stamina 被意外改动");
        Ass(data["property_Value_Money"].ToString() == "1", "property_Value_Money 被意外改动");
        Ass(data["property_Property_MMFavorability"].ToString() == "5", "好感度被意外改动");

        // 白名单外键：引擎必须直接拒写
        var doc2 = SaveDocument.FromJson(rootJson);
        var bad = new List<FavEdit>();
        bad.Add(new FavEdit { Code = "偷改", SaveKey = "property_Value_Money", OldValue = 1, NewValue = 999 });
        var plan2 = FavChangeEngine.BuildEditedJson(doc2, rootJson, "slot-a", bad, PropertyCatalog.IsWritableDataKey);
        Ass(!plan2.GuardOk, "白名单外的 property_Value_* 竟然被放行");
        Ass(plan2.Disallowed.Count == 1, "应记录 1 条白名单外改动，实际 " + plan2.Disallowed.Count);
        Ass(plan2.Applied.Count == 0, "白名单外的改动不应产生写入");

        // 结构键也不能动
        var doc3 = SaveDocument.FromJson(rootJson);
        var bad2 = new List<FavEdit>();
        bad2.Add(new FavEdit { Code = "偷改结构", SaveKey = "Round", OldValue = 7, NewValue = 1 });
        var plan3 = FavChangeEngine.BuildEditedJson(doc3, rootJson, "slot-a", bad2, PropertyCatalog.IsWritableDataKey);
        Ass(!plan3.GuardOk, "结构键 Round 竟然被放行");

        // 守卫仍要抓到“旁路偷偷改”的非白名单差异
        var tampered = SaveDocument.FromJson(plan.NewRootJson);
        var tslot = ParseSlotRoot(tampered.Root, "slot-a");
        var tdata = tslot["Data"] as JsonObject;
        Ass(tdata != null, "篡改测试找不到 Data");
        tdata["property_Event_x"] = "999";
        tampered.Root["slot-a_Data"] = tslot.ToJsonString();
        var keys = new List<string>();
        foreach (var a in plan.Applied) keys.Add(a.SaveKey);
        var unexpected = FavChangeEngine.UnexpectedDiffs(rootJson, tampered.Root.ToJsonString(), keys);
        Ass(unexpected.Count >= 1, "守卫没有发现被偷偷加进去的 property_Event_x");

        return "Money 100→987654 放行；property_Value_Money / 结构键 Round 全部拒写；旁路 property_Event_x 被守卫抓到";
    }

    private static string TestMemEdit()
    {
        var t = typeof(MemEdit.GameProcess);
        Ass(t.Assembly.GetName().Name == "MemEdit", "MemEdit 程序集名不对：" + t.Assembly.GetName().Name);
        Ass(typeof(MemEdit.LiveSave) != null, "找不到 MemEdit.LiveSave");

        bool running = false;
        try { running = MemEdit.GameProcess.IsRunning(); } catch (Exception ex) { throw new InvalidOperationException("IsRunning 抛异常：" + ex.Message); }

        if (!running)
        {
            try
            {
                using (var p = MemEdit.GameProcess.Attach()) { }
                throw new InvalidOperationException("游戏没在运行时 Attach 竟然成功了");
            }
            catch (InvalidOperationException ex)
            {
                if (ex.Message.IndexOf("游戏没有在运行", StringComparison.Ordinal) < 0)
                    throw new InvalidOperationException("Attach 的提示不友好：" + ex.Message);
            }
            return "MemEdit 程序集加载正常；游戏未运行，IsRunning=false 且 Attach 给出中文提示（离线也能跑自检）";
        }

        return "MemEdit 程序集加载正常；当前游戏在运行，跳过 Attach 失败分支";
    }

    private static string TestSlots(string testSave)
    {
        string workPath = PrepareWorkCopy(testSave);
        var session = SaveSession.Load(workPath);
        Ass(session.Slots.Count >= 2, "存档槽数量异常：" + session.Slots.Count);

        int total = 0;
        string firstWithFav = null;
        foreach (var sc in session.Slots)
        {
            var probe = SaveSession.Load(workPath, sc.Key);
            int n = 0;
            foreach (var f in probe.FavSlots) if (f.ExistsInSave) n++;
            total += n;
            if (firstWithFav == null && n > 0) firstWithFav = sc.Key + "（" + n + " 条）";
        }
        Ass(total > 0, "所有槽里都没有好感度记录");

        if (session.Slots.Count > 1)
        {
            var a = SaveSession.Load(workPath, session.Slots[0].Key);
            var b = SaveSession.Load(workPath, session.Slots[session.Slots.Count - 1].Key);
            Ass(a.SlotKey == session.Slots[0].Key && b.SlotKey == session.Slots[session.Slots.Count - 1].Key, "切换存档槽没有生效");
        }
        return "槽数量 " + session.Slots.Count + "；好感度记录合计 " + total + " 条；首个有好感度的槽 " + firstWithFav;
    }

    private static string TestEndToEnd(string testSave) => RunEndToEndOnCopy(testSave);

    /// <summary>对任意源存档做「副本端到端」：源文件只读，不写。</summary>
    internal static string RunEndToEndOnCopy(string sourceSave)
    {
        string workPath = PrepareWorkCopy(sourceSave);
        return EndToEndOnWorkCopy(workPath);
    }

    internal static void CleanupWorkCopy()
    {
        string workDir = WorkingDirectory();
        try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); }
        catch (Exception ex) { AppLog.Warn("清理端到端工作目录失败：" + ex.Message); }
    }

    private static string EndToEndOnWorkCopy(string workPath)
    {
        var initial = SaveSession.Load(workPath);
        string bestSlot = initial.SlotKey;
        int bestCount = -1;
        foreach (var sc in initial.Slots)
        {
            var probe = SaveSession.Load(workPath, sc.Key);
            int n = 0;
            foreach (var f in probe.FavSlots) if (f.ExistsInSave) n++;
            if (n > bestCount) { bestCount = n; bestSlot = sc.Key; }
        }
        Ass(bestCount > 0, "找不到任何带好感度的槽");

        var session = SaveSession.Load(workPath, bestSlot);
        FavSlot target = null;
        foreach (var f in session.FavSlots)
        {
            if (f.ExistsInSave) { target = f; break; }
        }
        Ass(target != null, "没有可改的目标角色");

        int newValue = target.Current.Value + 1;
        if (!FavValue.InRange(newValue)) newValue = target.Current.Value - 1;
        Ass(FavValue.InRange(newValue), "目标值越界，无法测试");

        var edit = new FavEdit { Code = target.Code, SaveKey = target.SaveKey, OldValue = target.Current.Value, NewValue = newValue };
        var plan = session.Build(new[] { edit });
        Ass(plan.GuardOk, "守卫拒绝：" + plan.GuardMessage);
        Ass(plan.Applied.Count == 1, "改动数应为 1，实际 " + plan.Applied.Count);

        var outcome = FavChangeEngine.ExecuteSave(session, plan);
        Ass(outcome.Ok, "写入失败：" + outcome.ErrorText);
        Ass(!string.IsNullOrEmpty(outcome.BackupPath) && File.Exists(outcome.BackupPath), "备份文件不存在：" + outcome.BackupPath);

        var after = SaveSession.Load(workPath, bestSlot);
        int got;
        Ass(after.FavBefore.TryGetValue(target.SaveKey, out got), "写后目标键消失");
        Ass(got == newValue, "写后值不对：期望 " + newValue + "，实际 " + got);
        foreach (var kv in session.FavBefore)
        {
            if (string.Equals(kv.Key, target.SaveKey, StringComparison.Ordinal)) continue;
            int other;
            Ass(after.FavBefore.TryGetValue(kv.Key, out other), "写后丢了键 " + kv.Key);
            Ass(other == kv.Value, "写后键 " + kv.Key + " 被改动：" + kv.Value + " → " + other);
        }

        var beforeDoc = SaveDocument.FromJson(session.OriginalFileJson);
        string afterJson = SaveCrypto.Decrypt(File.ReadAllBytes(workPath));
        var afterDoc = SaveDocument.FromJson(afterJson);

        foreach (var key in beforeDoc.SlotKeys)
        {
            if (string.Equals(key, bestSlot, StringComparison.OrdinalIgnoreCase)) continue;
            string a = beforeDoc.Root[key + "_Data"] == null ? null : beforeDoc.Root[key + "_Data"].ToString();
            string b = afterDoc.Root[key + "_Data"] == null ? null : afterDoc.Root[key + "_Data"].ToString();
            var d = JsonDiff.CompareJson(a, b);
            Ass(d.Count == 0, "其它槽 " + key + " 被改动");
        }

        foreach (var kv in beforeDoc.Root)
        {
            if (kv.Key.EndsWith("_Data", StringComparison.Ordinal)) continue;
            string oldText = kv.Value == null ? null : kv.Value.ToJsonString();
            string newText = afterDoc.Root[kv.Key] == null ? null : afterDoc.Root[kv.Key].ToJsonString();
            Ass(string.Equals(oldText, newText, StringComparison.Ordinal), "顶层字段 " + kv.Key + " 被改动");
        }

        string beforeSlot = beforeDoc.Root[bestSlot + "_Data"].ToString();
        string afterSlot = afterDoc.Root[bestSlot + "_Data"].ToString();
        var slotDiff = JsonDiff.CompareJson(beforeSlot, afterSlot);
        Ass(slotDiff.Count == 1, "槽内差异应为 1，实际 " + slotDiff.Count);
        Ass(slotDiff[0].Path == "Data/" + target.SaveKey, "槽内差异路径不对：" + slotDiff[0].Path);

        string latest = FavChangeEngine.FindLatestBackup(workPath);
        Ass(!string.IsNullOrEmpty(latest), "找不到刚生成的备份");
        Ass(FavChangeEngine.TryRestore(latest, workPath, new SaveOutcome()), "还原备份失败");
        var restored = SaveSession.Load(workPath, bestSlot);
        int restoredValue;
        Ass(restored.FavBefore.TryGetValue(target.SaveKey, out restoredValue), "还原后目标键消失");
        Ass(restoredValue == target.Current.Value, "还原后值不对：期望 " + target.Current.Value + "，实际 " + restoredValue);

        return "槽 " + bestSlot + "（" + session.SlotDisplayName + "）；" + target.Code + "：" + target.Current.Value + " → " + newValue
             + "；备份 " + Path.GetFileName(outcome.BackupPath) + "；写后重新解密校验通过、其它槽与顶层字段零差异、备份还原可用";
    }

    /// <summary>属性写盘端到端：挑一个有值的属性，改 +1，写盘、重新解密校验、还原备份。</summary>
    private static string TestEndToEndProperty(string testSave)
    {
        string workPath = PrepareWorkCopy(testSave);
        var initial = SaveSession.Load(workPath);

        string bestSlot = null;
        int bestCount = -1;
        foreach (var sc in initial.Slots)
        {
            var probe = SaveSession.Load(workPath, sc.Key);
            var props = PropertySlot.Discover(SaveSession.GetSlotRoot(probe.Doc, probe.SlotKey));
            int n = 0;
            foreach (var p in props) if (p.Current.HasValue) n++;
            if (n > bestCount) { bestCount = n; bestSlot = sc.Key; }
        }
        if (bestCount <= 0)
            return "该存档副本里没有可用的非好感度属性键，跳过属性端到端（不算失败）";

        var session = SaveSession.Load(workPath, bestSlot);
        var slots = PropertySlot.Discover(SaveSession.GetSlotRoot(session.Doc, session.SlotKey));

        PropertySlot target = null;
        foreach (var p in slots)
        {
            if (!p.Current.HasValue) continue;
            int candidate = p.Current.Value + 1;
            if (p.RangeOk(candidate)) { target = p; break; }
        }
        Ass(target != null, "找不到落在允许范围内的属性可测");

        int newValue = target.Current.Value + 1;
        var edit = new FavEdit { Code = target.DisplayName, SaveKey = target.FullKey, OldValue = target.Current.Value, NewValue = newValue };
        var plan = session.Build(new[] { edit }, PropertyCatalog.IsWritableDataKey);
        Ass(plan.GuardOk, "属性守卫拒绝：" + plan.GuardMessage);
        Ass(plan.Applied.Count == 1, "属性改动数应为 1，实际 " + plan.Applied.Count);

        var outcome = FavChangeEngine.ExecuteSave(session, plan);
        Ass(outcome.Ok, "属性写盘失败：" + outcome.ErrorText);

        var after = SaveSession.Load(workPath, bestSlot);
        int got;
        Ass(after.PropertyBefore.TryGetValue(target.FullKey, out got), "写后属性键消失：" + target.FullKey);
        Ass(got == newValue, "写后属性值不对：期望 " + newValue + "，实际 " + got);

        foreach (var kv in session.PropertyBefore)
        {
            if (string.Equals(kv.Key, target.FullKey, StringComparison.Ordinal)) continue;
            int other;
            Ass(after.PropertyBefore.TryGetValue(kv.Key, out other), "写后丢了键 " + kv.Key);
            Ass(other == kv.Value, "写后键 " + kv.Key + " 被改动：" + kv.Value + " → " + other);
        }

        string beforeSlot = SaveDocument.FromJson(session.OriginalFileJson).Root[bestSlot + "_Data"].ToString();
        string afterSlot = SaveDocument.FromJson(SaveCrypto.Decrypt(File.ReadAllBytes(workPath))).Root[bestSlot + "_Data"].ToString();
        var diff = JsonDiff.CompareJson(beforeSlot, afterSlot);
        Ass(diff.Count == 1, "槽内差异应为 1，实际 " + diff.Count);
        Ass(diff[0].Path == "Data/" + target.FullKey, "槽内差异路径不对：" + diff[0].Path);

        string latest = FavChangeEngine.FindLatestBackup(workPath);
        Ass(!string.IsNullOrEmpty(latest), "找不到属性写盘的备份");
        Ass(FavChangeEngine.TryRestore(latest, workPath, new SaveOutcome()), "还原备份失败");

        return "槽 " + bestSlot + "；" + target.DisplayName + "（" + target.FullKey + "）：" + target.Current.Value + " → " + newValue
             + "；重新解密校验通过、同槽其它键零差异、备份可还原";
    }

    // ---------------- 工具 ----------------

    private static void Add(string id, string name, Func<string> body)
    {
        var c = new SelfTestCheck { Id = id, Name = name };
        try
        {
            string detail = body();
            c.Detail = detail ?? string.Empty;
            c.Status = "PASS";
        }
        catch (Exception ex)
        {
            c.Status = "FAIL";
            c.Detail = ex.GetType().Name + ": " + ex.Message;
            AppLog.Error("自检失败：" + name, ex);
        }
        Checks.Add(c);
    }

    private static void Skip(string id, string name, string reason)
        => Checks.Add(new SelfTestCheck { Id = id, Name = name, Status = "SKIP", Detail = reason });

    private static void Ass(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string WorkingDirectory() => Path.Combine(AppContext.BaseDirectory, "selftest_work");

    private static string PrepareWorkCopy(string source)
    {
        string workDir = WorkingDirectory();
        string workPath = Path.Combine(workDir, "SaveData.dat");
        if (Directory.Exists(workDir)) Directory.Delete(workDir, true);
        Directory.CreateDirectory(workDir);
        File.Copy(source, workPath, overwrite: true);
        return workPath;
    }

    private static string FindTestSave()
    {
        var candidates = new List<string>();
        try
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 7 && d != null; i++)
            {
                candidates.Add(Path.Combine(d.FullName, "out", "test", "SaveData.dat"));
                d = d.Parent;
            }
        }
        catch { }
        try { candidates.Add(Path.Combine(Environment.CurrentDirectory, "out", "test", "SaveData.dat")); } catch { }

        foreach (var p in candidates)
        {
            try { if (File.Exists(p)) return p; } catch { }
        }
        return null;
    }

    private static JsonObject ParseSlotRoot(JsonObject root, string slotKey)
    {
        var node = root[slotKey + "_Data"];
        if (node == null) throw new InvalidOperationException("槽不存在：" + slotKey);
        string text = node.ToString();
        var parsed = JsonNode.Parse(text) as JsonObject;
        if (parsed == null) throw new InvalidOperationException("槽数据不是对象：" + slotKey);
        return parsed;
    }

    private static string BuildSyntheticRoot()
    {
        var savedData = new JsonObject();
        savedData["Time"] = 123L;
        savedData["Key"] = "synthetic/a";
        savedData["Round"] = 7;
        savedData["SavedName"] = "自检存档";
        savedData["isNew"] = false;
        savedData["isStart"] = true;
        var data = new JsonObject();
        data["property_Property_BZPFavorability"] = "19";
        data["property_Property_MMFavorability"] = "5";
        data["property_Property_XFPFavorability"] = "0";
        data["Money"] = "100";
        data["Wisdom"] = "3";
        savedData["Data"] = data;

        var slotB = new JsonObject();
        slotB["Round"] = 3;
        slotB["SavedName"] = "手动存档";
        var dataB = new JsonObject();
        dataB["Money"] = "1";
        slotB["Data"] = dataB;

        var root = new JsonObject();
        root["CurKey"] = "slot-a";
        root["_saveKeyStr"] = "[\"slot-a\",\"slot-b\"]";
        root["slot-a_Data"] = savedData.ToJsonString();
        root["slot-b_Data"] = slotB.ToJsonString();
        return root.ToJsonString();
    }

    /// <summary>带属性的合成存档：好感度 + 属性 + 陷阱键（property_Value_ / 结构键）。</summary>
    private static string BuildSyntheticRootWithProperties()
    {
        var data = new JsonObject();
        data["property_Property_Money"] = "100";
        data["property_Property_Stamina"] = "7";
        data["property_Value_Money"] = "1";
        data["property_Event_x"] = "0";
        data["Chat_LinXiaoYu"] = "1";
        data["property_Property_MMFavorability"] = "5";

        var savedData = new JsonObject();
        savedData["Time"] = 123L;
        savedData["Key"] = "synthetic-prop";
        savedData["Round"] = 7;
        savedData["SavedName"] = "自检属性存档";
        savedData["Data"] = data;

        var root = new JsonObject();
        root["CurKey"] = "slot-a";
        root["_saveKeyStr"] = "[\"slot-a\"]";
        root["slot-a_Data"] = savedData.ToJsonString();
        return root.ToJsonString();
    }

    private static int Report()
    {
        int pass = 0, fail = 0, skip = 0;
        foreach (var c in Checks)
        {
            if (c.Status == "PASS") pass++;
            else if (c.Status == "SKIP") skip++;
            else fail++;
        }

        string sep = new string('-', 72);
        var report = new StringBuilder();
        report.Append("Resp2FavEditor 自检报告  ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(Environment.NewLine);
        report.Append("PASS=").Append(pass).Append("  FAIL=").Append(fail).Append("  SKIP=").Append(skip).Append(Environment.NewLine);
        report.Append(sep).Append(Environment.NewLine);
        foreach (var c in Checks)
        {
            report.Append(c.Status).Append("\t[").Append(c.Id).Append("] ").Append(c.Name).Append(Environment.NewLine);
            report.Append("      ").Append(c.Detail).Append(Environment.NewLine);
        }
        report.Append(sep).Append(Environment.NewLine);
        report.Append("日志文件：").Append(AppLog.LogFile).Append(Environment.NewLine);

        string reportPath = Path.Combine(AppContext.BaseDirectory, "selftest_report.txt");
        try { File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false)); }
        catch (Exception ex) { AppLog.Error("写自检报告失败", ex); }

        try
        {
            AttachConsole(AttachParentProcess);
            var stdout = Console.OpenStandardOutput();
            if (stdout != null)
            {
                var writer = new StreamWriter(stdout, new UTF8Encoding(false));
                writer.AutoFlush = true;
                Console.SetOut(writer);
            }
        }
        catch { }

        try
        {
            Console.WriteLine("selftest: PASS=" + pass + " FAIL=" + fail + " SKIP=" + skip);
            foreach (var c in Checks) Console.WriteLine(c.Status + "\t" + c.Id);
            Console.WriteLine("report: " + reportPath);
            Console.WriteLine("log: " + AppLog.LogFile);
        }
        catch { }

        AppLog.Info("======== 自检结束：PASS=" + pass + " FAIL=" + fail + " SKIP=" + skip + " ========");
        return fail == 0 ? 0 : 1;
    }
}
