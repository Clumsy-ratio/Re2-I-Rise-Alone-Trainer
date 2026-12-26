using System.Globalization;
using System.Text.Json.Nodes;
using SaveCodec;

namespace Resp2FavEditor;

public sealed class SlotChoice
{
    public string Key { get; init; }
    public string Name { get; init; }

    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? Key : Name + "  [" + ShortKey + "]";

    public string ShortKey
    {
        get
        {
            if (string.IsNullOrEmpty(Key)) return "";
            return Key.Length > 8 ? Key.Substring(0, 8) + "…" : Key;
        }
    }
}

/// <summary>
/// 一次“载入存档”的会话快照。
/// OriginalFileJson 是从 .dat 解密出来的原始根 JSON 文本，永不改写，作为守卫的基线。
/// </summary>
public sealed class SaveSession
{
    public string DatPath { get; private set; }
    public string OriginalFileJson { get; private set; }
    public SaveDocument Doc { get; private set; }
    public string SlotKey { get; private set; }
    public string SlotDisplayName { get; private set; }
    public List<SlotChoice> Slots { get; private set; } = new List<SlotChoice>();
    public List<FavSlot> FavSlots { get; private set; } = new List<FavSlot>();
    public Dictionary<string, int> FavBefore { get; private set; } = new Dictionary<string, int>(StringComparer.Ordinal);
    /// <summary>当前槽里所有 property_Property_* 且可解析成整数的键（好感度 + 属性），写后校验用。</summary>
    public Dictionary<string, int> PropertyBefore { get; private set; } = new Dictionary<string, int>(StringComparer.Ordinal);
    public List<string> Notes { get; private set; } = new List<string>();
    public DateTime LoadedAt { get; private set; }
    public string FileStamp { get; private set; }

    public static SaveSession Load(string datPath, string preferSlotKey = null)
    {
        if (string.IsNullOrWhiteSpace(datPath)) throw new ArgumentException("存档路径为空，请先选择 SaveData.dat 文件");

        string full;
        try { full = Path.GetFullPath(datPath.Trim().Trim('"')); }
        catch (Exception ex) { throw new ArgumentException("存档路径不合法：" + ex.Message, ex); }

        if (!File.Exists(full)) throw new FileNotFoundException("文件不存在：" + full, full);

        byte[] raw = File.ReadAllBytes(full);
        string json = SaveCrypto.Decrypt(raw); // 可能抛异常（加密/格式问题），由界面翻译成中文提示
        var doc = SaveDocument.FromJson(json);

        var slots = new List<SlotChoice>();
        foreach (var key in doc.SlotKeys)
            slots.Add(new SlotChoice { Key = key, Name = doc.SlotName(key) });

        string slotKey = null;
        if (!string.IsNullOrEmpty(preferSlotKey))
        {
            foreach (var s in slots)
                if (string.Equals(s.Key, preferSlotKey, StringComparison.OrdinalIgnoreCase)) { slotKey = s.Key; break; }
        }
        if (slotKey == null)
        {
            string cur = doc.CurrentSlotKey;
            if (!string.IsNullOrEmpty(cur))
            {
                if (doc.Root[cur + "_Data"] != null) slotKey = cur;
            }
        }
        if (slotKey == null && slots.Count > 0) slotKey = slots[0].Key;
        if (string.IsNullOrEmpty(slotKey)) throw new InvalidDataException("存档里没有找到任何可用的存档槽（_saveKeyStr 与 *_Data 都为空）");

        doc.SelectSlot(slotKey);

        string slotText = doc.Root[slotKey + "_Data"]?.ToString();
        if (string.IsNullOrEmpty(slotText)) throw new InvalidDataException("存档槽数据为空：" + slotKey);
        JsonObject slotRoot = JsonNode.Parse(slotText) as JsonObject;
        if (slotRoot == null) throw new InvalidDataException("存档槽数据不是 JSON 对象：" + slotKey);

        var discovery = FavorabilityCatalog.Discover(slotRoot, CharacterCatalog.Current);
        var favBefore = doc.GetFavorabilities();
        foreach (var s in discovery.Slots)
        {
            int v;
            if (favBefore.TryGetValue(s.SaveKey, out v)) s.Current = v;
        }

        var session = new SaveSession
        {
            DatPath = full,
            OriginalFileJson = json,
            Doc = doc,
            SlotKey = slotKey,
            SlotDisplayName = doc.SlotName(slotKey),
            Slots = slots,
            FavSlots = discovery.Slots,
            FavBefore = favBefore,
            PropertyBefore = ReadNumericData(slotRoot),
            Notes = discovery.Notes,
            LoadedAt = DateTime.Now
        };
        session.FileStamp = Stamp(full);
        return session;
    }

    public static string Stamp(string datPath)
    {
        try
        {
            var fi = new FileInfo(datPath);
            return fi.Exists ? (fi.Length.ToString(CultureInfo.InvariantCulture) + "/" + fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)) : "(不存在)";
        }
        catch { return "(无法读取文件信息)"; }
    }

    public EditBuildResult Build(IEnumerable<FavEdit> edits, Func<string, bool> keyAllowed = null)
        => FavChangeEngine.BuildEditedJson(Doc, OriginalFileJson, SlotKey, edits, keyAllowed);

    /// <summary>取某个槽的 SavedData 对象（只读解析）。</summary>
    public static JsonObject GetSlotRoot(SaveDocument doc, string slotKey)
    {
        if (doc == null || string.IsNullOrEmpty(slotKey)) return null;
        var node = doc.Root[slotKey + "_Data"];
        if (node == null) return null;
        try { return JsonNode.Parse(node.ToString()) as JsonObject; }
        catch { return null; }
    }

    /// <summary>枚举槽里 property_Property_* 且值为整数的键（好感度 + 属性）。</summary>
    public static Dictionary<string, int> ReadNumericData(JsonObject slotRoot)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (slotRoot == null) return result;
        if (!(slotRoot["Data"] is JsonObject data)) return result;
        foreach (var kv in data)
        {
            if (kv.Key == null || !kv.Key.StartsWith(PropertyCatalog.DataPrefix, StringComparison.Ordinal)) continue;
            var value = FavorabilityCatalog.ReadIntValue(kv.Value);
            if (value.HasValue) result[kv.Key] = value.Value;
        }
        return result;
    }

    /// <summary>角色表变化后重新识别（只影响显示名，不改存档内容）。</summary>
    public void Rediscover()
    {
        try
        {
            string slotText = Doc.Root[SlotKey + "_Data"]?.ToString();
            if (string.IsNullOrEmpty(slotText)) return;
            var slotRoot = JsonNode.Parse(slotText) as JsonObject;
            if (slotRoot == null) return;
            var discovery = FavorabilityCatalog.Discover(slotRoot, CharacterCatalog.Current);
            foreach (var s in discovery.Slots)
            {
                int v;
                if (FavBefore.TryGetValue(s.SaveKey, out v)) s.Current = v;
            }
            FavSlots = discovery.Slots;
            Notes = discovery.Notes;
        }
        catch (Exception ex)
        {
            AppLog.Warn("重新识别好感度字段失败：" + ex.Message);
        }
    }
}
