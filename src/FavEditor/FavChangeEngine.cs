using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SaveCodec;

namespace Resp2FavEditor;

public sealed class FavEdit
{
    public string Code { get; init; }
    /// <summary>存档 Data 里的完整键（property_Property_XXXForability）。</summary>
    public string SaveKey { get; init; }
    public int OldValue { get; init; }
    public int NewValue { get; init; }

    public override string ToString() => Code + "（" + SaveKey + "）：" + OldValue.ToString(CultureInfo.InvariantCulture) + " → " + NewValue.ToString(CultureInfo.InvariantCulture);
}

/// <summary>保存确认框里的一行（好感度 / 属性分组展示用）。</summary>
public sealed class EditLine
{
    public FavEdit Edit { get; init; }
    public string Group { get; init; }
    public string Display { get; init; }
    public bool IsNew { get; init; }
}

public sealed class EditBuildResult
{
    public string SlotKey { get; init; }
    public string OriginalRootJson { get; init; }
    public string NewRootJson { get; set; }
    public string SlotBeforeJson { get; set; }
    public string SlotAfterJson { get; set; }

    public List<FavEdit> Applied { get; } = new List<FavEdit>();
    public List<string> Skipped { get; } = new List<string>();

    /// <summary>槽内（SavedData）差异。</summary>
    public List<JsonDiffItem> SlotDiffs { get; } = new List<JsonDiffItem>();
    /// <summary>根对象差异（应当只有该槽的 *_Data 一条）。</summary>
    public List<JsonDiffItem> RootDiffs { get; } = new List<JsonDiffItem>();
    /// <summary>不在允许范围内的差异（必须为空）。</summary>
    public List<JsonDiffItem> UnexpectedDiffs { get; } = new List<JsonDiffItem>();
    /// <summary>目标键不在写盘白名单里的改动（必须为空）——白名单 = properties.json + 全部 *avorability。</summary>
    public List<string> Disallowed { get; } = new List<string>();

    public string GuardMessage { get; set; }

    /// <summary>安全守卫是否通过：只要有一处非好感度改动就为 false。</summary>
    public bool GuardOk => UnexpectedDiffs.Count == 0 && string.IsNullOrEmpty(GuardMessage);

    public string DescribeUnexpected(int max = 8)
    {
        if (UnexpectedDiffs.Count == 0) return string.Empty;
        var sb = new StringBuilder();
        int n = 0;
        foreach (var d in UnexpectedDiffs)
        {
            if (n++ >= max) { sb.Append("…（其余 ").Append(UnexpectedDiffs.Count - max).Append(" 处见日志）"); break; }
            if (sb.Length > 0) sb.Append(Environment.NewLine);
            sb.Append("· ").Append(d.ToString());
        }
        return sb.ToString();
    }
}

public sealed class SaveOutcome
{
    public bool Ok { get; set; }
    public string BackupPath { get; set; }
    public string ErrorText { get; set; }
    public bool RestoredFromBackup { get; set; }
    public List<string> Notes { get; } = new List<string>();
}

/// <summary>
/// 核心逻辑（与界面无关，便于自检）：
///   1) 在原始 JSON 的新副本上只写好感度键；
///   2) 双层守卫：槽内只准目标键变、根对象只准本槽的 *_Data 字符串变；
///   3) 写盘后立刻重新解密校验，任何不符立即用备份还原。
/// </summary>
public static class FavChangeEngine
{
    /// <param name="keyAllowed">写盘白名单谓词：返回 false 的键一律拒绝（不写入、直接判失败）。传 null 表示不做键白名单检查。</param>
    public static EditBuildResult BuildEditedJson(SaveDocument doc, string pristineRootJson, string slotKey, IEnumerable<FavEdit> edits, Func<string, bool> keyAllowed = null)
    {
        if (doc == null) throw new ArgumentNullException(nameof(doc));
        if (string.IsNullOrEmpty(pristineRootJson)) throw new ArgumentException("原始存档 JSON 为空");
        if (string.IsNullOrEmpty(slotKey)) throw new ArgumentException("未指定存档槽");

        var result = new EditBuildResult { SlotKey = slotKey, OriginalRootJson = pristineRootJson };

        // 基线：从原始文本另起一份，绝不被后续改动污染
        var pristine = SaveDocument.FromJson(pristineRootJson).Root;
        var beforeNode = pristine[slotKey + "_Data"];
        result.SlotBeforeJson = beforeNode == null ? null : beforeNode.ToString();
        if (string.IsNullOrEmpty(result.SlotBeforeJson)) throw new InvalidDataException("存档槽 " + slotKey + " 没有数据");

        if (!string.Equals(doc.CurrentSlotKey, slotKey, StringComparison.OrdinalIgnoreCase)) doc.SelectSlot(slotKey);

        if (edits != null)
        {
            foreach (var e in edits)
            {
                if (e == null) continue;
                if (string.IsNullOrEmpty(e.SaveKey)) { result.Skipped.Add("（空键）" + e.Code); continue; }

                if (keyAllowed != null && !keyAllowed(e.SaveKey))
                {
                    result.Disallowed.Add(e.Code + "：" + e.SaveKey);
                    continue;
                }

                string curText;
                int? oldParsed = null;
                if (doc.TryGetData(e.SaveKey, out curText))
                {
                    int oldValue;
                    if (int.TryParse(curText, NumberStyles.Integer, CultureInfo.InvariantCulture, out oldValue)) oldParsed = oldValue;
                }

                if (oldParsed.HasValue && oldParsed.Value == e.NewValue)
                {
                    result.Skipped.Add(e.Code + "：与原值相同（" + e.NewValue.ToString(CultureInfo.InvariantCulture) + "）");
                    continue;
                }

                doc.SetIntData(e.SaveKey, e.NewValue);

                var back = doc.GetIntData(e.SaveKey);
                if (!back.HasValue || back.Value != e.NewValue)
                {
                    result.Skipped.Add(e.Code + "：写入后回读不一致（期望 " + e.NewValue.ToString(CultureInfo.InvariantCulture) + "）");
                    continue;
                }

                result.Applied.Add(new FavEdit { Code = e.Code, SaveKey = e.SaveKey, OldValue = oldParsed ?? 0, NewValue = e.NewValue });
            }
        }

        result.NewRootJson = doc.ToJson();

        var after = SaveDocument.FromJson(result.NewRootJson).Root;
        var afterNode = after[slotKey + "_Data"];
        result.SlotAfterJson = afterNode == null ? null : afterNode.ToString();

        result.SlotDiffs.AddRange(JsonDiff.CompareJson(result.SlotBeforeJson, result.SlotAfterJson ?? result.SlotBeforeJson));
        result.RootDiffs.AddRange(JsonDiff.CompareNodes(pristine, after));

        var allowedSlotPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in result.Applied) allowedSlotPaths.Add(FavorabilityCatalog.DataPathPrefix + a.SaveKey);
        string allowedRootPath = slotKey + "_Data";

        foreach (var d in result.SlotDiffs)
            if (!allowedSlotPaths.Contains(d.Path)) result.UnexpectedDiffs.Add(d);

        foreach (var d in result.RootDiffs)
            if (!string.Equals(d.Path, allowedRootPath, StringComparison.Ordinal)) result.UnexpectedDiffs.Add(d);

        if (result.Disallowed.Count > 0)
        {
            var sbBad = new StringBuilder();
            int shown = 0;
            foreach (var d in result.Disallowed)
            {
                if (shown++ >= 5) { sbBad.Append("…"); break; }
                if (sbBad.Length > 0) sbBad.Append("；");
                sbBad.Append(d);
            }
            result.GuardMessage = "拒绝写入：下列键不在允许改动的白名单里（白名单 = properties.json 的属性键 + 全部好感度键）：" + sbBad;
            return result;
        }

        if (result.UnexpectedDiffs.Count > 0)
        {
            result.GuardMessage = "拒绝写入：检测到 " + result.UnexpectedDiffs.Count.ToString(CultureInfo.InvariantCulture) + " 处非允许范围内的差异。";
            return result;
        }

        if (result.SlotDiffs.Count != result.Applied.Count)
        {
            result.GuardMessage = "拒绝写入：槽内差异条数（" + result.SlotDiffs.Count.ToString(CultureInfo.InvariantCulture) + "）与改动条数（" + result.Applied.Count.ToString(CultureInfo.InvariantCulture) + "）不一致。";
            return result;
        }

        if (result.Applied.Count > 0 && result.RootDiffs.Count != 1)
        {
            result.GuardMessage = "拒绝写入：根对象差异条数异常（" + result.RootDiffs.Count.ToString(CultureInfo.InvariantCulture) + "，应为 1）。";
            return result;
        }

        if (result.Applied.Count == 0 && result.RootDiffs.Count != 0)
        {
            result.GuardMessage = "拒绝写入：没有任何改动却出现了根对象差异。";
            return result;
        }

        foreach (var a in result.Applied)
        {
            string path = FavorabilityCatalog.DataPathPrefix + a.SaveKey;
            JsonDiffItem hit = null;
            foreach (var d in result.SlotDiffs)
                if (string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)) { hit = d; break; }

            if (hit == null)
            {
                result.GuardMessage = "拒绝写入：改动 " + a.SaveKey + " 未出现在差异表中。";
                return result;
            }

            string got = hit.NewValue.Trim('"');
            if (!string.Equals(got, a.NewValue.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                result.GuardMessage = "拒绝写入：改动 " + a.SaveKey + " 的新值核对不一致（期望 " + a.NewValue.ToString(CultureInfo.InvariantCulture) + "，实际 " + hit.NewValue + "）。";
                return result;
            }
        }

        return result;
    }

    /// <summary>
    /// 独立守卫校验（自检/复核用）：给定两段根 JSON 与允许改动的完整好感度键。
    /// 会自动钻进 *_Data 里的字符串，把槽内差异按 Data/xxx 上报，而不是笼统地只报 "_Data 变了"。
    /// </summary>
    public static List<JsonDiffItem> UnexpectedDiffs(string oldJson, string newJson, IEnumerable<string> allowedFullKeys)
    {
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (allowedFullKeys != null)
            foreach (var k in allowedFullKeys)
                if (!string.IsNullOrEmpty(k)) allowed.Add(FavorabilityCatalog.DataPathPrefix + k);

        var bad = new List<JsonDiffItem>();
        var oldRoot = SaveDocument.FromJson(oldJson).Root;
        var newRoot = SaveDocument.FromJson(newJson).Root;

        foreach (var d in JsonDiff.CompareNodes(oldRoot, newRoot))
        {
            if (!IsSlotDataPath(d, oldRoot, newRoot))
            {
                bad.Add(d);
                continue;
            }

            string oldText = oldRoot[d.Path] == null ? null : oldRoot[d.Path].ToString();
            string newText = newRoot[d.Path] == null ? null : newRoot[d.Path].ToString();
            var inner = SafeCompare(oldText, newText);
            if (inner == null)
            {
                bad.Add(d);
                continue;
            }
            foreach (var item in inner)
                if (!allowed.Contains(item.Path)) bad.Add(item);
        }
        return bad;
    }

    private static bool IsSlotDataPath(JsonDiffItem d, JsonObject oldRoot, JsonObject newRoot)
    {
        if (!d.Path.EndsWith("_Data", StringComparison.Ordinal)) return false;
        var oldNode = oldRoot[d.Path];
        var newNode = newRoot[d.Path];
        if (oldNode == null || newNode == null) return false;
        return oldNode is JsonValue && newNode is JsonValue;
    }

    private static List<JsonDiffItem> SafeCompare(string oldText, string newText)
    {
        if (oldText == null || newText == null) return null;
        try
        {
            var a = System.Text.Json.Nodes.JsonNode.Parse(oldText) as JsonObject;
            var b = System.Text.Json.Nodes.JsonNode.Parse(newText) as JsonObject;
            if (a == null || b == null) return null;
            return JsonDiff.CompareNodes(a, b);
        }
        catch
        {
            return null;
        }
    }

    public static string BackupDirectory(string datPath)
    {
        try
        {
            var full = Path.GetFullPath(datPath);
            var dir = Path.GetDirectoryName(full);
            return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, "FavEditorBackup");
        }
        catch { return null; }
    }

    public static string FindLatestBackup(string datPath)
    {
        var list = ListBackups(datPath);
        return list.Count == 0 ? null : list[0];
    }

    public static List<string> ListBackups(string datPath)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(datPath)) return list;
        var dir = BackupDirectory(datPath);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
        try
        {
            var files = new DirectoryInfo(dir).GetFiles("*.dat");
            Array.Sort(files, delegate (FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            foreach (var f in files) list.Add(f.FullName);
        }
        catch (Exception ex)
        {
            AppLog.Warn("枚举备份目录失败（" + dir + "）：" + ex.Message);
        }
        return list;
    }

    /// <summary>备份 → 写入 → 立刻重新解密校验；任何异常/不符都用备份还原。</summary>
    public static SaveOutcome ExecuteSave(SaveSession session, EditBuildResult plan)
    {
        if (session == null) throw new ArgumentNullException(nameof(session));
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        var outcome = new SaveOutcome();

        if (plan.Applied.Count == 0)
        {
            outcome.Ok = false;
            outcome.ErrorText = "没有需要写入的改动。";
            return outcome;
        }

        if (!plan.GuardOk)
        {
            outcome.Ok = false;
            outcome.ErrorText = string.IsNullOrEmpty(plan.GuardMessage) ? "安全校验未通过，已拒绝写入。" : plan.GuardMessage;
            return outcome;
        }

        if (SaveFileCodec.IsGameRunning())
        {
            outcome.Ok = false;
            outcome.ErrorText = "检测到游戏正在运行，已拒绝写入。请先完全退出游戏（含启动器后台进程）再保存。";
            return outcome;
        }

        if (!File.Exists(session.DatPath))
        {
            outcome.Ok = false;
            outcome.ErrorText = "存档文件不在了：" + session.DatPath;
            return outcome;
        }

        if (!string.Equals(SaveSession.Stamp(session.DatPath), session.FileStamp, StringComparison.Ordinal))
        {
            outcome.Ok = false;
            outcome.ErrorText = "存档文件在载入之后被改动过（可能游戏又存了一次档）。为安全起见已拒绝写入，请点“重新读取”后再改。";
            return outcome;
        }

        string backup = null;
        try
        {
            backup = SaveFileCodec.Backup(session.DatPath);
            outcome.BackupPath = backup;
            AppLog.Info("自动备份完成：" + backup);
        }
        catch (Exception ex)
        {
            AppLog.Error("自动备份失败，写入已中止", ex);
            outcome.Ok = false;
            outcome.ErrorText = "自动备份失败，为了安全已中止写入。" + Environment.NewLine + Environment.NewLine + ErrorText.For(ex, "备份存档");
            return outcome;
        }

        try
        {
            var newDoc = SaveDocument.FromJson(plan.NewRootJson);
            SaveFileCodec.Save(newDoc, session.DatPath);
            AppLog.Info("已写入存档：" + session.DatPath + "，改动 " + plan.Applied.Count.ToString(CultureInfo.InvariantCulture) + " 处，槽 " + session.SlotKey);
        }
        catch (Exception ex)
        {
            AppLog.Error("写入存档失败", ex);
            outcome.Ok = false;
            outcome.ErrorText = ErrorText.For(ex, "写入存档");
            if (TryRestore(backup, session.DatPath, outcome))
                outcome.ErrorText += Environment.NewLine + Environment.NewLine + "已用刚才的备份还原原存档。";
            return outcome;
        }

        try
        {
            var verify = SaveFileCodec.Load(session.DatPath);
            string verifyJson = verify.ToJson();

            var rootDiff = JsonDiff.CompareJson(plan.NewRootJson, verifyJson);
            if (rootDiff.Count > 0)
                throw new InvalidDataException("写回后重新读取，发现 " + rootDiff.Count.ToString(CultureInfo.InvariantCulture) + " 处与预期不一致：" + DescribeDiffs(rootDiff));

            verify.SelectSlot(session.SlotKey);

            // 校验基线包含“好感度 + 属性”，比只看好感度更严：除用户改动项外任何数值差异都算失败
            var baseline = session.PropertyBefore.Count > 0 ? session.PropertyBefore : session.FavBefore;
            var afterData = SaveSession.ReadNumericData(SaveSession.GetSlotRoot(verify, session.SlotKey));
            var expected = new Dictionary<string, int>(baseline, StringComparer.Ordinal);
            foreach (var a in plan.Applied) expected[a.SaveKey] = a.NewValue;

            var mismatch = DiffFavorabilities(expected, afterData);
            if (mismatch.Count > 0)
                throw new InvalidDataException("写回后的数值与预期不一致：" + string.Join("；", mismatch.ToArray()));

            outcome.Ok = true;
            outcome.Notes.Add("写后校验通过：重新解密读取，好感度与属性数值与预期完全一致，其它字段没有任何差异。");
        }
        catch (Exception ex)
        {
            AppLog.Error("写后校验未通过", ex);
            outcome.Ok = false;
            outcome.ErrorText = "写入后校验未通过，正在用备份还原。" + Environment.NewLine + Environment.NewLine + ex.Message;
            if (TryRestore(backup, session.DatPath, outcome))
            {
                outcome.ErrorText += Environment.NewLine + Environment.NewLine + "已用备份还原原存档。";
                outcome.Notes.Add("已还原备份：" + backup);
            }
            else
            {
                outcome.ErrorText += Environment.NewLine + Environment.NewLine + "备份还原失败！请手动把 " + backup + " 复制回存档位置。";
            }
        }

        return outcome;
    }

    public static bool TryRestore(string backupPath, string datPath, SaveOutcome outcome)
    {
        if (string.IsNullOrEmpty(backupPath) || !File.Exists(backupPath)) return false;
        try
        {
            File.Copy(backupPath, datPath, overwrite: true);
            if (outcome != null) outcome.RestoredFromBackup = true;
            AppLog.Warn("已用备份还原存档：" + backupPath + " → " + datPath);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("备份还原失败", ex);
            return false;
        }
    }

    public static string DescribeDiffs(IReadOnlyList<JsonDiffItem> diffs, int max = 8)
    {
        var sb = new StringBuilder();
        int n = 0;
        foreach (var d in diffs)
        {
            if (n++ >= max) { sb.Append("…"); break; }
            if (sb.Length > 0) sb.Append("；");
            sb.Append(d.ToString());
        }
        return sb.ToString();
    }

    private static List<string> DiffFavorabilities(Dictionary<string, int> expected, Dictionary<string, int> actual)
    {
        var problems = new List<string>();
        foreach (var kv in expected)
        {
            int got;
            if (!actual.TryGetValue(kv.Key, out got)) problems.Add(kv.Key + " 丢失（期望 " + kv.Value.ToString(CultureInfo.InvariantCulture) + "）");
            else if (got != kv.Value) problems.Add(kv.Key + " 不一致（期望 " + kv.Value.ToString(CultureInfo.InvariantCulture) + "，实际 " + got.ToString(CultureInfo.InvariantCulture) + "）");
        }
        foreach (var kv in actual)
            if (!expected.ContainsKey(kv.Key)) problems.Add(kv.Key + " 多出（" + kv.Value.ToString(CultureInfo.InvariantCulture) + "）");
        return problems;
    }
}
