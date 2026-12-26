using SaveCodec;

// 用法:
//   Resp2FavCli list   [--save 路径] [--slot guid|auto]
//   Resp2FavCli set    <代号> <数值> [--save 路径] [--slot guid|auto] [--dry]
//   Resp2FavCli setall <数值> [...]
//   Resp2FavCli slots
//   Resp2FavCli dump   <输出json路径>
var argv = args.ToList();
string Opt(string name, string def = null)
{
    var i = argv.IndexOf(name);
    if (i < 0 || i + 1 >= argv.Count) return def;
    var v = argv[i + 1];
    argv.RemoveRange(i, 2);
    return v;
}
bool Flag(string name)
{
    var i = argv.IndexOf(name);
    if (i < 0) return false;
    argv.RemoveAt(i);
    return true;
}

var savePath = Opt("--save", SaveFileCodec.DefaultSavePath);
var slotArg = Opt("--slot", "auto");
var dry = Flag("--dry");
var cmd = argv.Count > 0 ? argv[0].ToLowerInvariant() : "list";
var rest = argv.Skip(1).ToList();

if (!File.Exists(savePath)) { Console.Error.WriteLine("存档不存在: " + savePath); return 2; }
if (SaveFileCodec.IsGameRunning()) Console.Error.WriteLine("警告: 游戏正在运行，请先退出游戏再写入！");

var doc = SaveFileCodec.Load(savePath);
var slot = slotArg == "auto" || string.IsNullOrEmpty(slotArg) ? doc.CurrentSlotKey : slotArg;
doc.SelectSlot(slot);

string Pretty(string key)
{
    var code = key.Replace(SaveDocument.FavorabilityPattern, "").Replace(SaveDocument.FavorabilitySuffix, "");
    return code;
}

switch (cmd)
{
    case "slots":
        foreach (var s in doc.SlotKeys)
            Console.WriteLine($"{(s == doc.CurrentSlotKey ? "*" : " ")} {s}  {doc.SlotName(s)}");
        break;

    case "list":
    {
        Console.WriteLine("存档: " + savePath);
        Console.WriteLine("槽  : " + doc.SlotName(slot) + "  (" + slot + ")");
        foreach (var kv in doc.GetFavorabilities().OrderBy(k => Pretty(k.Key)))
            Console.WriteLine($"  {Pretty(kv.Key),-8} {kv.Value}");
        break;
    }

    case "set":
    case "setall":
    {
        var fav = doc.GetFavorabilities();
        var targets = new Dictionary<string, int>();
        if (cmd == "set")
        {
            if (rest.Count < 2) { Console.Error.WriteLine("用法: set <代号> <数值>"); return 2; }
            var code = rest[0].Replace(SaveDocument.FavorabilityPattern, "").Replace(SaveDocument.FavorabilitySuffix, "");
            var key = SaveDocument.FavorabilityPattern + code + SaveDocument.FavorabilitySuffix;
            if (!int.TryParse(rest[1], out var v)) { Console.Error.WriteLine("数值非法: " + rest[1]); return 2; }
            targets[key] = v;
        }
        else
        {
            if (rest.Count < 1 || !int.TryParse(rest[0], out var v)) { Console.Error.WriteLine("用法: setall <数值>"); return 2; }
            foreach (var k in fav.Keys) targets[k] = v;
        }

        foreach (var kv in targets)
        {
            fav.TryGetValue(kv.Key, out var old);
            Console.WriteLine($"  {Pretty(kv.Key),-8} {old} -> {kv.Value}");
            doc.SetIntData(kv.Key, kv.Value);
        }
        if (dry) { Console.WriteLine("(--dry 仅预览，未写入)"); break; }

        var backup = SaveFileCodec.Backup(savePath);
        SaveFileCodec.Save(doc, savePath);

        // 写后校验：重新读取，确认只有目标键变化
        var back = SaveFileCodec.Load(savePath);
        back.SelectSlot(slot);
        var fav2 = back.GetFavorabilities();
        var bad = fav.Keys.Union(fav2.Keys).Where(k => targets.TryGetValue(k, out var want)
            ? fav2.TryGetValue(k, out var got) && got != want
            : (fav.TryGetValue(k, out var a) ? a : -1) != (fav2.TryGetValue(k, out var b) ? b : -1)).ToList();
        if (bad.Count > 0)
        {
            Console.Error.WriteLine("校验失败，正在还原备份: " + string.Join(",", bad));
            File.Copy(backup, savePath, true);
            return 3;
        }
        Console.WriteLine("已写入，备份: " + backup);
        break;
    }

    case "props":
    {
        var all = new List<(string Key, int Val)>();
        foreach (var k in new[] { "CurKey" }) { }
        // 枚举当前槽所有 property_Property_*（排除好感度）
        var docRoot = doc.Root;
        var slotObj = System.Text.Json.Nodes.JsonNode.Parse(docRoot[slot + "_Data"].ToString());
        var dataObj = slotObj["Data"] as System.Text.Json.Nodes.JsonObject;
        if (dataObj is null) { Console.Error.WriteLine("槽里没有 Data"); return 3; }
        foreach (var kv in dataObj)
        {
            if (!kv.Key.StartsWith("property_Property_", StringComparison.Ordinal)) continue;
            if (kv.Key.EndsWith("Favorability", StringComparison.Ordinal)) continue;
            if (int.TryParse(kv.Value?.ToString(), out var v)) all.Add((kv.Key, v));
        }
        foreach (var (k, v) in all.OrderBy(x => x.Key, StringComparer.Ordinal))
            Console.WriteLine($"{k.Replace("property_Property_", ""),-36} {v}");
        Console.WriteLine($"共 {all.Count} 项");
        break;
    }

    case "getprop":
    case "setprop":
    {
        if (rest.Count < 1) { Console.Error.WriteLine("用法: getprop <键> | setprop <键> <值>"); return 2; }
        var key = rest[0].StartsWith("property_Property_", StringComparison.Ordinal) ? rest[0] : "property_Property_" + rest[0];
        if (cmd == "getprop")
        {
            var v = doc.GetIntData(key);
            Console.WriteLine(v.HasValue ? $"{key} = {v}" : $"{key} 不存在");
            break;
        }
        if (rest.Count < 2 || !int.TryParse(rest[1], out var nv)) { Console.Error.WriteLine("用法: setprop <键> <数值>"); return 2; }
        var old = doc.GetIntData(key);
        var backup2 = SaveFileCodec.Backup(savePath);
        doc.SetIntData(key, nv);
        if (dry) { Console.WriteLine($"(--dry) {key}: {old} -> {nv}"); break; }
        SaveFileCodec.Save(doc, savePath);
        var check = SaveFileCodec.Load(savePath);
        check.SelectSlot(slot);
        Console.WriteLine($"{key}: {old} -> {check.GetIntData(key)}" + (check.GetIntData(key) == nv ? "  OK" : "  失败，备份=" + backup2));
        break;
    }

    case "dump":
    {
        var outPath = rest.Count > 0 ? rest[0] : "decrypted.json";
        File.WriteAllText(outPath, doc.ToJson());
        Console.WriteLine("已导出: " + outPath);
        break;
    }

    default:
        Console.Error.WriteLine("未知命令: " + cmd);
        return 2;
}
return 0;