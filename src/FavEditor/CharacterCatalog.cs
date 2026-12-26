using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SaveCodec;

namespace Resp2FavEditor;

public sealed class CharacterInfo
{
    public string Code { get; init; }
    /// <summary>原始中文名（可能为空）。</summary>
    public string Name { get; set; }
    /// <summary>characters.json 的 display：界面建议直接显示的名字（可能为空）。</summary>
    public string Display { get; set; }
    /// <summary>characters.json 里的 key，如 "BZPFavorability"。</summary>
    public string RawKey { get; set; }
    /// <summary>存档 Data 里的完整键，如 "property_Property_BZPFavorability"。</summary>
    public string SaveKey { get; set; }
    /// <summary>heroine / easter-egg / unknown / legacy-alias。</summary>
    public string Kind { get; set; }
    public string RoleField { get; set; }
    public string LegacyOf { get; set; }
    public int? EnumValue { get; set; }
    public string Confidence { get; set; }
    public string Evidence { get; set; }

    public bool IsLegacyAlias => string.Equals(Kind, "legacy-alias", StringComparison.OrdinalIgnoreCase);

    /// <summary>名字：display 优先，其次 name，最后代号。永不为空、永不只有空白。</summary>
    public string DisplayText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Display)) return Display.Trim();
            if (!string.IsNullOrWhiteSpace(Name)) return Name.Trim();
            return Code;
        }
    }
}

/// <summary>
/// 角色名映射。优先读 exe 旁 data\characters.json（定稿 schema：数组，元素含 key/enumValue/code/name），
/// 再找开发期路径；都没有就回退内置 18 个代号（不报错，界面显示代号）。
/// </summary>
public static class CharacterCatalog
{
    public const string SaveKeyPrefix = SaveDocument.FavorabilityPattern;
    public const string SaveKeySuffix = SaveDocument.FavorabilitySuffix;

    /// <summary>从 PropertyTypeValue 枚举反查的 18 个好感度代号（兜底顺序 = 枚举值顺序）。</summary>
    public static readonly string[] BuiltinCodes =
    {
        "BZP", "WDLY", "XFP", "XXG", "LQT", "MM", "LBN", "ZXSN", "DBN",
        "LJ", "XJM", "NAM", "MS", "PZ", "TSGSN", "XXSN", "WY", "LXY"
    };

    private static readonly object Gate = new object();
    private static List<CharacterInfo> _current = BuildFallback();
    private static string _loadedPath;
    private static string _lastError;
    private static DateTime _stamp = DateTime.MinValue;
    private static long _length = -1;
    private static bool _fromFile;
    private static string _lastLoggedError;

    public static IReadOnlyList<CharacterInfo> Current { get { lock (Gate) return _current.ToArray(); } }
    public static string LoadedPath { get { lock (Gate) return _loadedPath; } }
    public static string LastError { get { lock (Gate) return _lastError; } }

    /// <summary>把 characters.json 的 key 规范成存档里的完整键。</summary>
    public static string ToSaveKey(string rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey)) return null;
        var k = rawKey.Trim();
        if (k.StartsWith(SaveKeyPrefix, StringComparison.Ordinal)) return k;
        return SaveKeyPrefix + k;
    }

    /// <summary>从完整键反推代号：property_Property_BZPFavorability → BZP。</summary>
    public static string CodeFromSaveKey(string saveKey)
    {
        if (string.IsNullOrWhiteSpace(saveKey)) return null;
        var k = saveKey.Trim();
        if (k.StartsWith(SaveKeyPrefix, StringComparison.Ordinal)) k = k.Substring(SaveKeyPrefix.Length);
        if (k.EndsWith(SaveKeySuffix, StringComparison.Ordinal)) k = k.Substring(0, k.Length - SaveKeySuffix.Length);
        return k;
    }

    public static CharacterInfo Find(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        lock (Gate)
        {
            foreach (var c in _current)
                if (string.Equals(c.Code, code.Trim(), StringComparison.OrdinalIgnoreCase)) return c;
        }
        return null;
    }

    public static List<string> CandidatePaths()
    {
        var list = new List<string>();
        void Add(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            foreach (var existing in list)
                if (string.Equals(existing, p, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(p);
        }

        string baseDir = AppContext.BaseDirectory;
        Add(Path.Combine(baseDir, "data", "characters.json"));
        Add(Path.Combine(baseDir, "characters.json"));

        try
        {
            var d = new DirectoryInfo(baseDir);
            for (int i = 0; i < 9 && d != null; i++)
            {
                Add(Path.Combine(d.FullName, "data", "characters.json"));
                d = d.Parent;
            }
        }
        catch { }

        try
        {
            string cwd = Environment.CurrentDirectory;
            Add(Path.Combine(cwd, "data", "characters.json"));
            Add(Path.Combine(cwd, "characters.json"));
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

    /// <summary>重新加载；返回“内容是否有变化”。force=false 时按文件时间/长度决定是否重读。</summary>
    public static bool Reload(bool force)
    {
        lock (Gate)
        {
            string path = FindExistingFile();
            if (path == null)
            {
                bool changed = _fromFile || _lastError == null;
                _fromFile = false;
                _loadedPath = null;
                _lastError = "未找到 data/characters.json，角色名暂时用代号显示";
                _stamp = DateTime.MinValue;
                _length = -1;
                if (changed) _current = BuildFallback();
                return changed;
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
                _lastError = "读取角色表文件信息失败：" + ex.Message;
                return false;
            }

            if (!force && _fromFile && stamp == _stamp && length == _length) return false;

            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception ex)
            {
                _lastError = "读取角色表失败：" + ex.Message;
                LogOnce(_lastError, ex);
                return false;
            }

            string error;
            List<CharacterInfo> parsed = null;
            try { parsed = Parse(text, out error); }
            catch (Exception ex) { error = ex.Message; }

            if (parsed == null || parsed.Count == 0)
            {
                _lastError = "角色表解析失败或不含条目：" + (string.IsNullOrEmpty(error) ? "未知原因" : error) + "（文件：" + path + "）";
                LogOnce(_lastError, null);
                return false; // 不更新 stamp：文件改好后自然会重试
            }

            _stamp = stamp;
            _length = length;
            _fromFile = true;
            _loadedPath = path;
            _lastError = error;
            _lastLoggedError = null;
            _current = Merge(parsed);
            AppLog.Info("角色表已加载：" + path + "；条目 " + parsed.Count + " 个，其中带中文名 " + _current.Count(c => !string.IsNullOrWhiteSpace(c.Name)) + " 个");
            return true;
        }
    }

    private static void LogOnce(string message, Exception ex)
    {
        if (_lastLoggedError == message) return;
        _lastLoggedError = message;
        if (ex == null) AppLog.Warn(message); else AppLog.Error(message, ex);
    }

    private static List<CharacterInfo> BuildFallback()
    {
        var list = new List<CharacterInfo>();
        foreach (var code in BuiltinCodes)
            list.Add(new CharacterInfo { Code = code, SaveKey = SaveKeyPrefix + code + SaveKeySuffix });
        return list;
    }

    /// <summary>保留 characters.json 的条目顺序（已按 UI 顺序排好）；缺失的代号补在最后。</summary>
    private static List<CharacterInfo> Merge(List<CharacterInfo> parsed)
    {
        var result = new List<CharacterInfo>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var c in parsed)
        {
            if (string.IsNullOrWhiteSpace(c.Code)) continue;
            if (!used.Add(c.Code)) continue;
            if (string.IsNullOrEmpty(c.SaveKey)) c.SaveKey = SaveKeyPrefix + c.Code + SaveKeySuffix;
            result.Add(c);
        }

        foreach (var code in BuiltinCodes)
        {
            if (!used.Add(code)) continue;
            result.Add(new CharacterInfo
            {
                Code = code,
                SaveKey = SaveKeyPrefix + code + SaveKeySuffix,
                Kind = "unknown"
            });
        }
        return result;
    }

    private static List<CharacterInfo> Parse(string text, out string error)
    {
        error = null;
        var result = new List<CharacterInfo>();
        JsonNode root;
        try
        {
            root = JsonNode.Parse(text, documentOptions: new System.Text.Json.JsonDocumentOptions
            {
                CommentHandling = System.Text.Json.JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (Exception ex)
        {
            error = "JSON 语法错误：" + ex.Message;
            return null;
        }

        if (root is JsonArray arr)
        {
            foreach (var item in arr) ParseEntry(item, null, result);
        }
        else if (root is JsonObject obj)
        {
            JsonArray listNode = null;
            foreach (var name in new[] { "characters", "Characters", "list", "List", "data", "Data", "roles", "Roles" })
            {
                if (obj[name] is JsonArray a) { listNode = a; break; }
            }
            if (listNode != null)
            {
                foreach (var item in listNode) ParseEntry(item, null, result);
            }
            else
            {
                foreach (var kv in obj) ParseEntry(kv.Value, kv.Key, result);
            }
        }
        else
        {
            error = "根节点既不是数组也不是对象";
            return null;
        }

        result.RemoveAll(c => string.IsNullOrWhiteSpace(c.Code) && string.IsNullOrWhiteSpace(c.Name));
        if (result.Count == 0) error = error ?? "没有任何有效条目（需要 code / name / key 字段）";
        return result;
    }

    private static void ParseEntry(JsonNode node, string fallbackCode, List<CharacterInfo> sink)
    {
        if (node == null) return;

        if (node is JsonValue v)
        {
            string s = DecodeString(v);
            if (string.IsNullOrWhiteSpace(s)) return;
            if (!string.IsNullOrWhiteSpace(fallbackCode))
                sink.Add(new CharacterInfo { Code = fallbackCode.Trim(), Name = s.Trim() });
            else if (IsLikelyCode(s))
                sink.Add(new CharacterInfo { Code = s.Trim() });
            return;
        }

        if (!(node is JsonObject o)) return;

        string rawKey = FirstString(o, new[] { "key", "Key", "KEY", "saveKey", "SaveKey", "dictKey", "property", "Property" });
        string code = FirstString(o, new[] { "code", "Code", "CODE", "id", "Id", "ID", "abbr", "Abbr", "代号" }) ?? fallbackCode;
        string name = FirstString(o, new[] { "name", "Name", "NAME", "cn", "Cn", "zh", "Zh", "中文名", "中文", "display", "DisplayName" });

        if (string.IsNullOrWhiteSpace(code) && !string.IsNullOrWhiteSpace(rawKey))
            code = CodeFromSaveKey(ToSaveKey(rawKey));
        if (string.IsNullOrWhiteSpace(code)) code = name;
        if (string.IsNullOrWhiteSpace(code)) return;

        int? enumValue = FirstInt(o, new[] { "enumValue", "EnumValue", "enum", "value", "Value", "index" });
        string confidence = FirstString(o, new[] { "confidence", "Confidence" });
        string evidence = FirstString(o, new[] { "evidence", "Evidence", "note", "Note" });
        string display = FirstString(o, new[] { "display", "Display", "显示", "显示名" });
        string kind = FirstString(o, new[] { "kind", "Kind", "类别", "type", "Type" });
        string roleField = FirstString(o, new[] { "roleField", "RoleField" });
        string legacyOf = FirstString(o, new[] { "legacyOf", "LegacyOf" });

        sink.Add(new CharacterInfo
        {
            Code = code.Trim(),
            Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            Display = string.IsNullOrWhiteSpace(display) ? null : display.Trim(),
            RawKey = string.IsNullOrWhiteSpace(rawKey) ? null : rawKey.Trim(),
            SaveKey = ToSaveKey(string.IsNullOrWhiteSpace(rawKey) ? code.Trim() + SaveKeySuffix : rawKey.Trim()),
            Kind = string.IsNullOrWhiteSpace(kind) ? null : kind.Trim(),
            RoleField = string.IsNullOrWhiteSpace(roleField) ? null : roleField.Trim(),
            LegacyOf = string.IsNullOrWhiteSpace(legacyOf) ? null : legacyOf.Trim(),
            EnumValue = enumValue,
            Confidence = confidence,
            Evidence = evidence
        });
    }

    /// <summary>把 JSON 字符串值解码成真正的 .NET 字符串（关键：不能用 ToJsonString，否则中文会变成 \uXXXX 字面量）。</summary>
    private static string DecodeString(JsonValue v)
    {
        if (v == null) return null;
        try
        {
            if (v.GetValueKind() == JsonValueKind.String) return v.GetValue<string>();
        }
        catch { }
        try { return v.ToJsonString().Trim().Trim('"'); }
        catch { return null; }
    }

    private static string FirstString(JsonObject o, string[] names)
    {
        foreach (var n in names)
        {
            if (!o.TryGetPropertyValue(n, out var node) || node == null) continue;
            if (!(node is JsonValue v)) continue;
            string s = DecodeString(v);
            if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
        }
        return null;
    }

    private static int? FirstInt(JsonObject o, string[] names)
    {
        foreach (var n in names)
        {
            if (!o.TryGetPropertyValue(n, out var node) || node == null) continue;
            if (!(node is JsonValue v)) continue;
            int i;
            try { if (v.TryGetValue<int>(out i)) return i; } catch { }
            try
            {
                if (int.TryParse(v.ToJsonString().Trim().Trim('"'), NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) return i;
            }
            catch { }
        }
        return null;
    }

    private static bool IsLikelyCode(string s)
        => s.Length > 0 && s.Length <= 8 && s.All(ch => char.IsLetterOrDigit(ch) && ch < 128);
}
