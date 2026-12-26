using MemEdit;

// Resp2MemCli list            列出内存里所有可读属性
// Resp2MemCli get <Key>       读一个值（Key 可写 Money 或 property_Property_Money）
// Resp2MemCli set <Key> <值>  实时写入
var argv = args.ToList();
var cmd = argv.Count > 0 ? argv[0].ToLowerInvariant() : "list";
var rest = argv.Skip(1).ToList();

string Norm(string k) => k.StartsWith("property_", StringComparison.Ordinal) ? k : "property_Property_" + k;

if (!GameProcess.IsRunning())
{
    Console.Error.WriteLine("游戏没在运行（需要先进游戏读档，数据才会出现在内存里）。");
    return 2;
}

using var p = GameProcess.Attach();
Console.WriteLine($"已连接 pid={p.Pid}");
var save = LiveSave.Discover(p, Console.WriteLine);

switch (cmd)
{
    case "list":
    {
        var rows = save.Keys
            .Where(k => k.StartsWith("property_Property_", StringComparison.Ordinal))
            .Select(k => (k, v: save.GetValue(k)))
            .Where(x => x.v.HasValue)
            .OrderBy(x => x.k, StringComparer.Ordinal)
            .ToList();
        foreach (var (k, v) in rows) Console.WriteLine($"{k,-48} {v}");
        Console.WriteLine($"共 {rows.Count} 项");
        break;
    }
    case "get":
    {
        if (rest.Count < 1) { Console.Error.WriteLine("用法: get <Key>"); return 2; }
        var k = Norm(rest[0]);
        var v = save.GetValue(k);
        Console.WriteLine(v.HasValue ? $"{k} = {v}" : $"{k} 不在内存里（可能还没解锁）");
        break;
    }
    case "set":
    {
        if (rest.Count < 2) { Console.Error.WriteLine("用法: set <Key> <值>"); return 2; }
        var k = Norm(rest[0]);
        if (!int.TryParse(rest[1], out var want)) { Console.Error.WriteLine("数值非法"); return 2; }
        var before = save.GetValue(k);
        if (!save.SetValue(k, want)) { Console.Error.WriteLine("写入失败（键不存在或内存不可写）"); return 3; }
        var after = save.GetValue(k);
        Console.WriteLine($"{k}: {before} -> {after}" + (after == want ? "  OK" : "  写入未生效"));
        break;
    }
    default:
        Console.Error.WriteLine("未知命令: " + cmd);
        return 2;
}
return 0;