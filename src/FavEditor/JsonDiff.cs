using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SaveCodec;

namespace Resp2FavEditor;

public sealed class JsonDiffItem
{
    public string Path { get; init; }
    public string OldValue { get; init; }
    public string NewValue { get; init; }

    public override string ToString() => Path + "：" + OldValue + " → " + NewValue;
}

/// <summary>
/// 两段 JSON 的结构化逐叶子比较（与属性顺序、空白、字符串转义、数字写法无关）。
/// 用于两层守卫：槽内只准好感度键变、根对象只准该槽的 *_Data 字符串变。
/// </summary>
public static class JsonDiff
{
    public static List<JsonDiffItem> CompareJson(string oldJson, string newJson)
        => CompareNodes(SaveDocument.FromJson(oldJson).Root, SaveDocument.FromJson(newJson).Root);

    public static List<JsonDiffItem> CompareNodes(JsonNode a, JsonNode b)
    {
        var list = new List<JsonDiffItem>();
        Walk(a, b, string.Empty, list);
        return list;
    }

    private static void Walk(JsonNode a, JsonNode b, string path, List<JsonDiffItem> list)
    {
        if (a == null && b == null) return;
        if (a == null || b == null)
        {
            list.Add(new JsonDiffItem { Path = Norm(path), OldValue = Show(a), NewValue = Show(b) });
            return;
        }

        if (a is JsonObject oa)
        {
            if (!(b is JsonObject ob))
            {
                list.Add(new JsonDiffItem { Path = Norm(path), OldValue = "<对象>", NewValue = Show(b) });
                return;
            }
            var keys = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in oa) if (seen.Add(kv.Key)) keys.Add(kv.Key);
            foreach (var kv in ob) if (seen.Add(kv.Key)) keys.Add(kv.Key);
            keys.Sort(StringComparer.Ordinal);
            foreach (var k in keys)
            {
                oa.TryGetPropertyValue(k, out var va);
                ob.TryGetPropertyValue(k, out var vb);
                Walk(va, vb, path + "/" + k, list);
            }
            return;
        }

        if (a is JsonArray aa)
        {
            if (!(b is JsonArray bb))
            {
                list.Add(new JsonDiffItem { Path = Norm(path), OldValue = "<数组>", NewValue = Show(b) });
                return;
            }
            if (aa.Count != bb.Count)
            {
                list.Add(new JsonDiffItem { Path = Norm(path) + " <数组长度>", OldValue = aa.Count.ToString(CultureInfo.InvariantCulture), NewValue = bb.Count.ToString(CultureInfo.InvariantCulture) });
                return;
            }
            for (int i = 0; i < aa.Count; i++)
                Walk(aa[i], bb[i], path + "/[" + i + "]", list);
            return;
        }

        string ka = ValueKey(a);
        string kb = ValueKey(b);
        if (!string.Equals(ka, kb, StringComparison.Ordinal))
            list.Add(new JsonDiffItem { Path = Norm(path), OldValue = Show(a), NewValue = Show(b) });
    }

    /// <summary>把叶子值归一化成可比较的键：字符串按原文、数字按数值、布尔/null 按字面。</summary>
    private static string ValueKey(JsonNode node)
    {
        if (node is JsonValue v)
        {
            try
            {
                switch (v.GetValueKind())
                {
                    case JsonValueKind.String:
                        return "s:" + v.GetValue<string>();
                    case JsonValueKind.Number:
                        {
                            decimal d;
                            string raw = v.ToJsonString();
                            if (decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                                return "n:" + d.ToString(CultureInfo.InvariantCulture);
                            return "n:" + raw;
                        }
                    case JsonValueKind.True:
                        return "b:true";
                    case JsonValueKind.False:
                        return "b:false";
                    case JsonValueKind.Null:
                        return "null";
                }
            }
            catch { }
            return "v:" + v.ToJsonString();
        }
        return "x:" + node.ToJsonString();
    }

    private static string Show(JsonNode n)
    {
        if (n == null) return "<缺失>";
        if (n is JsonObject) return "<对象>";
        if (n is JsonArray arr) return "<数组 " + arr.Count.ToString(CultureInfo.InvariantCulture) + " 项>";
        return n.ToJsonString();
    }

    private static string Norm(string path) => path.StartsWith("/", StringComparison.Ordinal) ? path.Substring(1) : path;
}
