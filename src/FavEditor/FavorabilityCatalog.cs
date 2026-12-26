using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Resp2FavEditor;

public sealed class FavSlot
{
    public string Code { get; init; }
    /// <summary>存档 Data 里的完整键，如 property_Property_BZPFavorability。</summary>
    public string SaveKey { get; init; }
    /// <summary>界面显示名：characters.json 的 display 优先，其次中文名，最后回退代号。</summary>
    public string Name { get; set; }
    /// <summary>heroine / easter-egg / unknown / legacy-alias。</summary>
    public string Kind { get; init; }
    /// <summary>当前值；null 表示这个角色在该存档里还没有记录（可以新增）。</summary>
    public int? Current { get; set; }

    public bool IsLegacyAlias => string.Equals(Kind, "legacy-alias", StringComparison.OrdinalIgnoreCase);

    /// <summary>永不为空：有名字用名字，没有就用代号。</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Code : Name.Trim();

    public string KindLabel
    {
        get
        {
            if (string.Equals(Kind, "heroine", StringComparison.OrdinalIgnoreCase)) return "女主";
            if (string.Equals(Kind, "easter-egg", StringComparison.OrdinalIgnoreCase)) return "彩蛋";
            if (string.Equals(Kind, "unknown", StringComparison.OrdinalIgnoreCase)) return "未确认";
            if (string.Equals(Kind, "legacy-alias", StringComparison.OrdinalIgnoreCase)) return "旧键别名";
            return null;
        }
    }

    public bool ExistsInSave => Current.HasValue;
    public string CurrentText => Current.HasValue ? Current.Value.ToString(CultureInfo.InvariantCulture) : "—";

    public string BaseStatus
    {
        get
        {
            string kind = KindLabel == null ? "" : " · " + KindLabel;
            return Current.HasValue ? "未修改" + kind : "无记录（可新增）" + kind;
        }
    }
}

public sealed class FavDiscoveryResult
{
    public List<FavSlot> Slots { get; } = new List<FavSlot>();
    public List<string> Notes { get; } = new List<string>();
}

/// <summary>
/// 在“当前存档槽的 SavedData.Data”里定位好感度键。
/// 真实键形如 property_Property_BZPFavorability（前缀 property_Property_ + 代号 + Favorability）。
/// 优先用 characters.json 给出的 key；否则按 代号+Favorability 精确命中；再否则按键名正则/包含关系兜底。
/// </summary>
public static class FavorabilityCatalog
{
    public const string KeyPrefix = CharacterCatalog.SaveKeyPrefix;   // property_Property_
    public const string KeySuffix = CharacterCatalog.SaveKeySuffix;   // Favorability
    public const string DataPathPrefix = "Data/";

    private static readonly Regex KeyPattern = new Regex(
        "^(?:property_Property_)?(?<code>[A-Za-z][A-Za-z0-9]{0,9})Favorability$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>取出槽对象里的 Data 字典。</summary>
    public static bool TryGetDataObject(JsonObject slotRoot, out JsonObject data)
    {
        data = null;
        if (slotRoot == null) return false;
        data = slotRoot["Data"] as JsonObject;
        return data != null;
    }

    public static int? ReadIntValue(JsonNode node)
    {
        if (node == null) return null;
        if (!(node is JsonValue v)) return null;
        try { if (v.TryGetValue<int>(out var i)) return i; } catch { }
        string s;
        try { s = v.ToJsonString().Trim(); } catch { return null; }
        s = s.Trim('"');
        int parsed;
        return int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out parsed) ? parsed : (int?)null;
    }

    public static FavDiscoveryResult Discover(JsonObject slotRoot, IReadOnlyList<CharacterInfo> characters)
    {
        var result = new FavDiscoveryResult();
        var chars = characters ?? Array.Empty<CharacterInfo>();

        JsonObject data;
        if (!TryGetDataObject(slotRoot, out data))
        {
            result.Notes.Add("该存档槽里没有 Data 字典，无法定位好感度字段。");
            return result;
        }

        var best = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var prio = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        void Consider(string code, string key, int p)
        {
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrEmpty(key)) return;
            code = code.Trim();
            if (!data.ContainsKey(key)) return;
            int cur;
            if (!prio.TryGetValue(code, out cur) || p < cur) { prio[code] = p; best[code] = key; }
        }

        // 0：characters.json 明确给出的 key 最可信
        foreach (var c in chars)
            if (!string.IsNullOrEmpty(c.SaveKey)) Consider(c.Code, c.SaveKey, 0);

        var known = new List<string>();
        var knownSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in chars) if (!string.IsNullOrWhiteSpace(c.Code) && knownSeen.Add(c.Code)) known.Add(c.Code);
        foreach (var c in CharacterCatalog.BuiltinCodes) if (knownSeen.Add(c)) known.Add(c);

        // 1：前缀 + 代号 + Favorability 精确命中
        foreach (var code in known) Consider(code, KeyPrefix + code + KeySuffix, 1);

        // 2：扫键名（自动认得未来新增角色，也兼容没有前缀的写法）
        foreach (var kv in data)
        {
            var m = KeyPattern.Match(kv.Key);
            if (m.Success) Consider(m.Groups["code"].Value, kv.Key, 2);
        }

        // 3：键名含代号且含 avor（兜住枚举里 "LXYavorability" 这类拼写缺陷）
        var scanCodes = new List<string>(known);
        foreach (var code in best.Keys) if (!knownSeen.Contains(code)) scanCodes.Add(code);
        foreach (var code in scanCodes)
        {
            foreach (var kv in data)
            {
                if (kv.Key.IndexOf(code, StringComparison.OrdinalIgnoreCase) >= 0
                    && kv.Key.IndexOf("avor", StringComparison.OrdinalIgnoreCase) >= 0)
                    Consider(code, kv.Key, 3);
            }
        }

        // 输出顺序：characters.json 顺序 → 内置顺序 → 其余按字母
        var order = new List<string>();
        var orderSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in chars) if (!string.IsNullOrWhiteSpace(c.Code) && orderSeen.Add(c.Code.Trim())) order.Add(c.Code.Trim());
        foreach (var c in CharacterCatalog.BuiltinCodes) if (orderSeen.Add(c)) order.Add(c);
        foreach (var code in best.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) if (orderSeen.Add(code)) order.Add(code);

        foreach (var code in order)
        {
            CharacterInfo info = null;
            foreach (var c in chars)
                if (string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase)) { info = c; break; }

            string key;
            int? current = null;
            if (best.TryGetValue(code, out key))
            {
                current = ReadIntValue(data[key]);
            }
            else
            {
                if (info != null && !string.IsNullOrEmpty(info.SaveKey)) key = info.SaveKey;
                else key = KeyPrefix + code + KeySuffix;
            }

            result.Slots.Add(new FavSlot
            {
                Code = code,
                SaveKey = key,
                Name = info == null ? null : info.DisplayText,
                Kind = info == null ? null : info.Kind,
                Current = current
            });
        }

        int present = 0;
        foreach (var s in result.Slots) if (s.ExistsInSave) present++;
        result.Notes.Add("识别到 " + present.ToString(CultureInfo.InvariantCulture) + " 个已有好感度记录，共 " + result.Slots.Count.ToString(CultureInfo.InvariantCulture) + " 个角色（其余可在本工具里新增）。");
        return result;
    }
}
