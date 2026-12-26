using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SaveCodec;

namespace Resp2FavEditor;

/// <summary>data\properties.json 里的一条属性（key 是不带前缀的枚举名，如 Money）。</summary>
public sealed class PropertyInfo
{
    public string Key { get; init; }
    public string Name { get; set; }
    public string Group { get; set; }
    public long? Min { get; set; }
    public long? Max { get; set; }
    public string Note { get; set; }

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
}

/// <summary>
/// 属性表（离线属性页 + 实时页共用）。
/// 同时承担写盘白名单：「property_Property_ + properties.json 的 key」以及全部 *avorability 才允许写入。
/// </summary>
public static class PropertyCatalog
{
    public const string DataPrefix = "property_Property_";
    public const string FavSuffix = "avorability";

    private static readonly object Gate = new object();
    private static List<PropertyInfo> _all = new List<PropertyInfo>();
    private static Dictionary<string, PropertyInfo> _byKey = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);
    private static string _loadedPath;
    private static string _lastError;
    private static DateTime _stamp = DateTime.MinValue;
    private static long _length = -1;
    private static bool _fromFile;

    public static IReadOnlyList<PropertyInfo> All { get { lock (Gate) return _all.ToArray(); } }
    public static string LoadedPath { get { lock (Gate) return _loadedPath; } }
    public static string LastError { get { lock (Gate) return _lastError; } }

    /// <summary>候选路径：exe 旁 data\ → 逐级向上找仓库根 data\。</summary>
    public static List<string> CandidatePaths()
    {
        var list = new List<string>();
        void Add(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            foreach (var e in list) if (string.Equals(e, p, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(p);
        }

        string baseDir = AppContext.BaseDirectory;
        Add(Path.Combine(baseDir, "data", "properties.json"));
        Add(Path.Combine(baseDir, "properties.json"));
        try
        {
            var d = new DirectoryInfo(baseDir);
            for (int i = 0; i < 9 && d != null; i++)
            {
                Add(Path.Combine(d.FullName, "data", "properties.json"));
                d = d.Parent;
            }
        }
        catch { }
        try
        {
            string cwd = Environment.CurrentDirectory;
            Add(Path.Combine(cwd, "data", "properties.json"));
            Add(Path.Combine(cwd, "properties.json"));
        }
        catch { }
        return list;
    }

    public static string FindExistingFile()
    {
        foreach (var p in CandidatePaths())
        {
            try { if (File.Exists(p)) return p; } catch { }
        }
        return null;
    }

    /// <summary>加载/热重载；返回内容是否变化。</summary>
    public static bool Reload(bool force)
    {
        lock (Gate)
        {
            string path = FindExistingFile();
            if (path == null)
            {
                if (_fromFile || _lastError == null)
                {
                    _fromFile = false;
                    _loadedPath = null;
                    _lastError = "未找到 data/properties.json，属性名将显示原始枚举名";
                    _all = new List<PropertyInfo>();
                    _byKey = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);
                    _stamp = DateTime.MinValue;
                    _length = -1;
                    return true;
                }
                return false;
            }

            DateTime stamp;
            long length;
            try
            {
                var fi = new FileInfo(path);
                stamp = fi.LastWriteTimeUtc;
                length = fi.Length;
            }
            catch (Exception ex)
            {
                _lastError = "读取 properties.json 信息失败：" + ex.Message;
                return false;
            }

            if (!force && _fromFile && stamp == _stamp && length == _length) return false;

            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception ex)
            {
                _lastError = "读取 properties.json 失败：" + ex.Message;
                AppLog.Error("properties.json 读取失败：" + path, ex);
                return false;
            }

            string error;
            List<PropertyInfo> parsed = null;
            try { parsed = Parse(text, out error); }
            catch (Exception ex) { error = ex.Message; }

            if (parsed == null || parsed.Count == 0)
            {
                _lastError = "properties.json 解析失败或不含条目：" + (string.IsNullOrEmpty(error) ? "未知原因" : error);
                AppLog.Warn(_lastError);
                return false;
            }

            var byKey = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in parsed)
            {
                if (string.IsNullOrWhiteSpace(p.Key)) continue;
                if (!byKey.ContainsKey(p.Key)) byKey[p.Key] = p;
            }

            _all = parsed;
            _byKey = byKey;
            _loadedPath = path;
            _lastError = error;
            _stamp = stamp;
            _length = length;
            _fromFile = true;
            AppLog.Info("属性表已加载：" + path + "，共 " + parsed.Count + " 项");
            return true;
        }
    }

    public static PropertyInfo Find(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        lock (Gate)
        {
            PropertyInfo p;
            return _byKey.TryGetValue(key.Trim(), out p) ? p : null;
        }
    }

    public static string ToFullKey(string key)
        => string.IsNullOrWhiteSpace(key) ? null : DataPrefix + key.Trim();

    public static string KeyFromFullKey(string fullKey)
    {
        if (string.IsNullOrWhiteSpace(fullKey)) return null;
        var k = fullKey.Trim();
        return k.StartsWith(DataPrefix, StringComparison.Ordinal) ? k.Substring(DataPrefix.Length) : k;
    }

    /// <summary>是否是好感度键（含 LXYavorability 这种少一个 F 的写法）。</summary>
    public static bool IsFavorabilityKey(string fullKey)
        => !string.IsNullOrEmpty(fullKey) && fullKey.Trim().StartsWith(DataPrefix, StringComparison.Ordinal)
           && fullKey.Trim().EndsWith(FavSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>写盘白名单：property_Property_ + properties.json 已知 key，或任意 *avorability。其它一律不许写。</summary>
    public static bool IsWritableDataKey(string fullKey)
    {
        if (string.IsNullOrWhiteSpace(fullKey)) return false;
        var k = fullKey.Trim();
        if (!k.StartsWith(DataPrefix, StringComparison.Ordinal)) return false;
        if (IsFavorabilityKey(k)) return true;
        string key = k.Substring(DataPrefix.Length);
        lock (Gate) return _byKey.ContainsKey(key);
    }

    private static List<PropertyInfo> Parse(string text, out string error)
    {
        error = null;
        var result = new List<PropertyInfo>();
        JsonNode root;
        try
        {
            root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (Exception ex)
        {
            error = "JSON 语法错误：" + ex.Message;
            return null;
        }

        JsonArray items = null;
        if (root is JsonArray arr) items = arr;
        else if (root is JsonObject obj)
        {
            foreach (var name in new[] { "items", "Items", "list", "List", "data", "Data" })
            {
                if (obj[name] is JsonArray a) { items = a; break; }
            }
        }
        if (items == null)
        {
            error = "找不到 items 数组";
            return null;
        }

        foreach (var node in items)
        {
            var o = node as JsonObject;
            if (o == null) continue;
            string key = Str(o, new[] { "key", "Key", "name", "enum" });
            if (string.IsNullOrWhiteSpace(key)) continue;
            string name = Str(o, new[] { "name", "Name", "cn", "中文名", "display" });
            string group = Str(o, new[] { "group", "Group", "分组", "category" });
            long? min = Long(o, new[] { "min", "Min", "minimum" });
            long? max = Long(o, new[] { "max", "Max", "maximum" });
            string note = Str(o, new[] { "note", "Note", "备注", "desc" });

            result.Add(new PropertyInfo
            {
                Key = key.Trim(),
                Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
                Group = string.IsNullOrWhiteSpace(group) ? "其它" : group.Trim(),
                Min = min,
                Max = max,
                Note = note
            });
        }

        if (result.Count == 0) error = error ?? "items 里没有有效条目（需要 key）";
        return result;
    }

    private static string Str(JsonObject o, string[] names)
    {
        foreach (var n in names)
        {
            if (!o.TryGetPropertyValue(n, out var node) || node == null) continue;
            var v = node as JsonValue;
            if (v == null) continue;
            try
            {
                if (v.GetValueKind() == JsonValueKind.String)
                {
                    var s = v.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
            }
            catch { }
        }
        return null;
    }

    private static long? Long(JsonObject o, string[] names)
    {
        foreach (var n in names)
        {
            if (!o.TryGetPropertyValue(n, out var node) || node == null) continue;
            var v = node as JsonValue;
            if (v == null) continue;
            long i;
            try { if (v.TryGetValue<long>(out i)) return i; } catch { }
            try
            {
                if (v.GetValueKind() == JsonValueKind.String && long.TryParse(v.GetValue<string>(), NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) return i;
            }
            catch { }
        }
        return null;
    }
}
