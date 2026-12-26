using System.Globalization;
using System.Text.Json.Nodes;

namespace Resp2FavEditor;

/// <summary>一行可编辑数值（属性页 + 实时页共用）。</summary>
public sealed class PropertySlot
{
    /// <summary>存档/内存里的完整键，如 property_Property_Money。</summary>
    public string FullKey { get; init; }
    /// <summary>去掉前缀的枚举名，如 Money。</summary>
    public string Key { get; init; }
    public string Name { get; set; }
    public string Group { get; set; }
    public long? Min { get; set; }
    public long? Max { get; set; }
    public string Note { get; set; }
    /// <summary>当前值；null = 该项不存在或不可解析。</summary>
    public int? Current { get; set; }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Key : Name.Trim();

    public string RangeText
    {
        get
        {
            if (!Min.HasValue && !Max.HasValue) return "—";
            return (Min.HasValue ? Min.Value.ToString(CultureInfo.InvariantCulture) : "?")
                 + " ~ " + (Max.HasValue ? Max.Value.ToString(CultureInfo.InvariantCulture) : "?");
        }
    }

    public string CurrentText => Current.HasValue ? Current.Value.ToString(CultureInfo.InvariantCulture) : "—";

    public bool RangeOk(int value)
    {
        if (Min.HasValue && value < Min.Value) return false;
        if (Max.HasValue && value > Max.Value) return false;
        return true;
    }

    /// <summary>从存档槽（SavedData）的 Data 里枚举属性项：property_Property_* 且不是好感度。</summary>
    public static List<PropertySlot> Discover(JsonObject slotRoot)
    {
        var list = new List<PropertySlot>();
        if (slotRoot == null) return list;
        if (!(slotRoot["Data"] is JsonObject data)) return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in data)
        {
            if (kv.Key == null) continue;
            if (!kv.Key.StartsWith(PropertyCatalog.DataPrefix, StringComparison.Ordinal)) continue;
            if (PropertyCatalog.IsFavorabilityKey(kv.Key)) continue;
            if (!seen.Add(kv.Key)) continue;

            string key = PropertyCatalog.KeyFromFullKey(kv.Key);
            var info = PropertyCatalog.Find(key);
            list.Add(new PropertySlot
            {
                FullKey = kv.Key,
                Key = key,
                Name = info == null ? null : info.Name,
                Group = info == null ? "未收录" : info.Group,
                Min = info == null ? null : info.Min,
                Max = info == null ? null : info.Max,
                Note = info == null ? null : info.Note,
                Current = FavorabilityCatalog.ReadIntValue(kv.Value)
            });
        }

        Sort(list);
        return list;
    }

    /// <summary>按 properties.json 的顺序 + 分组排；未收录的放最后。</summary>
    public static void Sort(List<PropertySlot> list)
    {
        if (list == null) return;
        var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var groups = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int i = 0;
        foreach (var p in PropertyCatalog.All)
        {
            if (!order.ContainsKey(p.Key)) order[p.Key] = i++;
            if (!string.IsNullOrEmpty(p.Group) && !groups.ContainsKey(p.Group)) groups[p.Group] = groups.Count;
        }

        list.Sort(delegate (PropertySlot a, PropertySlot b)
        {
            bool ka = order.ContainsKey(a.Key), kb = order.ContainsKey(b.Key);
            if (ka != kb) return ka ? -1 : 1;
            if (ka && kb)
            {
                int c = order[a.Key].CompareTo(order[b.Key]);
                if (c != 0) return c;
            }
            else
            {
                int ga = groups.ContainsKey(a.Group ?? "") ? groups[a.Group] : int.MaxValue;
                int gb = groups.ContainsKey(b.Group ?? "") ? groups[b.Group] : int.MaxValue;
                int c = ga.CompareTo(gb);
                if (c != 0) return c;
            }
            return string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
        });
    }
}
