using System.Text.Json;
using System.Text.Json.Nodes;

namespace SaveCodec;

/// <summary>
/// 解锁后的存档。真实结构（逆向确认）：
///   根对象 = { "CurKey": "&lt;slotGuid&gt;", "_saveKeyStr": "["guid",...]", "&lt;guid&gt;_Data": "&lt;SavedData 的 JSON 文本&gt;", ... }
///   SavedData = { Time, Key, Round, SavedName, isNew, isStart, is360, event360Key, Data: { "key": "value", ... } }
///   好感度就是 Data 里的 "property_Property_&lt;角色&gt;Favorability" = "整数文本"。
/// </summary>
public sealed class SaveDocument
{
    public const string FavorabilityPattern = "property_Property_";
    public const string FavorabilitySuffix = "Favorability";

    public JsonObject Root { get; }

    private string _slotKey;
    private JsonObject _slotRoot;
    private JsonObject _data;

    internal SaveDocument(JsonObject root)
    {
        Root = root;
        _slotKey = root["CurKey"]?.ToString();
    }

    public static SaveDocument FromJson(string json)
    {
        var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        if (node is not JsonObject o) throw new InvalidDataException("存档根节点不是 JSON 对象");
        return new SaveDocument(o);
    }

    /// <summary>所有存档槽的 GUID（来自 _saveKeyStr 与根对象里实际存在的 *_Data）。</summary>
    public IReadOnlyList<string> SlotKeys
    {
        get
        {
            var list = new List<string>();
            var raw = Root["_saveKeyStr"]?.ToString();
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    if (JsonNode.Parse(raw) is JsonArray arr)
                        foreach (var n in arr)
                        {
                            var s = n?.ToString();
                            if (!string.IsNullOrEmpty(s) && Root[s + "_Data"] is not null) list.Add(s);
                        }
                }
                catch { /* 解析失败则回退 */ }
            }
            if (list.Count == 0)
                foreach (var kv in Root)
                    if (kv.Key.EndsWith("_Data", StringComparison.Ordinal))
                        list.Add(kv.Key[..^5]);
            return list;
        }
    }

    /// <summary>当前游戏存档槽（CurKey）。</summary>
    public string CurrentSlotKey
    {
        get => _slotKey;
        set => SelectSlot(value);
    }

    public void SelectSlot(string slotKey)
    {
        if (slotKey == _slotKey && _data is not null) return;
        if (Root[slotKey + "_Data"] is null) throw new ArgumentException("存档槽不存在: " + slotKey);
        _slotKey = slotKey;
        _slotRoot = null;
        _data = null;
    }

    public string SlotName(string slotKey)
    {
        try
        {
            var s = ParseSlot(slotKey);
            var name = s["SavedName"]?.ToString();
            var round = s["Round"]?.ToString();
            return string.IsNullOrEmpty(name) ? slotKey : $"{name}（第{round}轮）";
        }
        catch { return slotKey; }
    }

    private JsonObject ParseSlot(string slotKey)
    {
        var text = Root[slotKey + "_Data"]?.ToString();
        if (string.IsNullOrEmpty(text)) throw new InvalidDataException("存档槽数据为空: " + slotKey);
        return JsonNode.Parse(text) as JsonObject
               ?? throw new InvalidDataException("存档槽数据不是 JSON 对象: " + slotKey);
    }

    private JsonObject SlotRoot => _slotRoot ??= ParseSlot(_slotKey);

    /// <summary>当前槽的 SavedData.Data 字典。</summary>
    private JsonObject DataObject
    {
        get
        {
            if (_data is not null) return _data;
            var slot = SlotRoot;
            if (slot["Data"] is JsonObject d) { _data = d; return d; }
            var created = new JsonObject();
            slot["Data"] = created;
            _data = created;
            return created;
        }
    }

    public bool TryGetData(string key, out string value)
    {
        if (DataObject.TryGetPropertyValue(key, out var n) && n is not null) { value = n.ToString(); return true; }
        value = null;
        return false;
    }

    public void SetData(string key, string value) => DataObject[key] = value;

    public int? GetIntData(string key)
        => TryGetData(key, out var v) && int.TryParse(v, out var i) ? i : null;

    public void SetIntData(string key, int value) => SetData(key, value.ToString());

    /// <summary>当前槽里所有好感度项：key -> 数值。</summary>
    public Dictionary<string, int> GetFavorabilities()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var kv in DataObject)
        {
            if (!kv.Key.StartsWith(FavorabilityPattern, StringComparison.Ordinal)) continue;
            if (!kv.Key.EndsWith(FavorabilitySuffix, StringComparison.Ordinal)) continue;
            if (int.TryParse(kv.Value?.ToString(), out var v)) result[kv.Key] = v;
        }
        return result;
    }

    /// <summary>把改过的槽数据写回根对象，返回最终 JSON 文本。</summary>
    public string ToJson()
    {
        if (_slotRoot is not null) Root[_slotKey + "_Data"] = _slotRoot.ToJsonString();
        return Root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }
}
