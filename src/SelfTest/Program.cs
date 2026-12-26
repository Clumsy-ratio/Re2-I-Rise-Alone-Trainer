using SaveCodec;
using System.Text.Json.Nodes;

static void Assert(bool cond, string msg)
{
    if (!cond) { Console.WriteLine("[FAIL] " + msg); Environment.ExitCode = 1; }
    else Console.WriteLine("[ok]   " + msg);
}

static bool DeepEqual(JsonNode a, JsonNode b) => JsonNode.DeepEquals(a, b);

var real = SaveFileCodec.DefaultSavePath;
Console.WriteLine("存档: " + real);
Assert(File.Exists(real), "存档文件存在");

var raw = File.ReadAllBytes(real);
var text = SaveCrypto.Decrypt(raw);
Console.WriteLine("明文长度: " + text.Length);

// 1) 加解密往返：再加密后与原文件字节是否完全一致
var re = SaveCrypto.Encrypt(text);
Assert(re.Length == raw.Length, $"重加密长度一致 ({re.Length} vs {raw.Length})");
Assert(re.AsSpan().SequenceEqual(raw), "重加密字节与原文件完全一致");

// 2) 文档层往返：ToJson 后语义必须等价
var doc = SaveDocument.FromJson(text);
Console.WriteLine("当前槽: " + doc.CurrentSlotKey + " / " + doc.SlotName(doc.CurrentSlotKey));
var slots = doc.SlotKeys;
Console.WriteLine($"槽数: {slots.Count}");
foreach (var s in slots) Console.WriteLine("  - " + s + "  " + doc.SlotName(s));

var fav = doc.GetFavorabilities();
Console.WriteLine("好感度项: " + fav.Count);
foreach (var kv in fav.OrderBy(k => k.Key)) Console.WriteLine($"  {kv.Key} = {kv.Value}");

var rt = doc.ToJson();
var o1 = JsonNode.Parse(text).AsObject();
var o2 = JsonNode.Parse(rt).AsObject();
var diffKeys = new List<string>();
var allKeys = o1.Select(kv => kv.Key).Union(o2.Select(kv => kv.Key)).ToList();
foreach (var k in allKeys)
{
    var a = o1[k]; var b = o2[k];
    if (a is null || b is null) { if (!ReferenceEquals(a, b)) diffKeys.Add(k); continue; }
    if (k.EndsWith("_Data") && a.GetValueKind() == System.Text.Json.JsonValueKind.String)
    { if (!JsonNode.DeepEquals(JsonNode.Parse(a.ToString()), JsonNode.Parse(b.ToString()))) diffKeys.Add(k); }
    else if (!JsonNode.DeepEquals(a, b)) diffKeys.Add(k);
}
Assert(diffKeys.Count == 0, "ToJson 往返语义等价 (差异键: " + string.Join(",", diffKeys) + ")");

// 3) 改值 -> 写盘 -> 读回校验
var tmpDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "out", "test");
tmpDir = Path.GetFullPath(tmpDir);
Directory.CreateDirectory(tmpDir);
var copy = Path.Combine(tmpDir, "SaveData.dat");
File.Copy(real, copy, true);

var target = fav.Keys.OrderBy(k => k).First();
var oldVal = fav[target];
var newVal = oldVal + 7;
doc.SetIntData(target, newVal);
var backup = SaveFileCodec.Backup(copy);
SaveFileCodec.Save(doc, copy);
Console.WriteLine("已写入副本: " + copy + "  备份: " + backup);

var doc2 = SaveFileCodec.Load(copy);
var fav2 = doc2.GetFavorabilities();
Assert(fav2[target] == newVal, $"修改生效 {target}: {oldVal} -> {fav2[target]}");
Assert(fav.Count == fav2.Count, "好感度项数量不变");
var changed = fav.Where(kv => fav2[kv.Key] != kv.Value).ToList();
Assert(changed.Count == 1, "只有目标项发生变化，其余不变");

// 4) 整份存档除目标键外语义一致
var before = JsonNode.Parse(text);
var after = JsonNode.Parse(SaveCrypto.Decrypt(File.ReadAllBytes(copy)));
before["CurKey"] = after["CurKey"].DeepClone();
var slotKey = doc2.CurrentSlotKey;
var slotBefore = JsonNode.Parse(before[slotKey + "_Data"].ToString());
var slotAfter = JsonNode.Parse(after[slotKey + "_Data"].ToString());
slotBefore["Data"][target] = slotAfter["Data"][target].DeepClone();
Assert(DeepEqual(slotBefore, slotAfter), "槽内除目标键外全部一致");
before[slotKey + "_Data"] = slotAfter.ToJsonString();
before["_saveKeyStr"] = after["_saveKeyStr"].DeepClone();
Assert(DeepEqual(before, after), "整份存档除目标键外全部一致");

Console.WriteLine("全部检查完成");