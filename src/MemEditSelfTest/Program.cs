using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MemEdit;

// 自测：一个进程伪造 IL2CPP 托管堆（klass / string / Dictionary Entry），另一个进程用 MemEdit 扫描并改写它。
// 用法: MemEditSelfTest            -> 驱动模式（起子进程、扫描、改写、校验）
//       MemEditSelfTest host <file> -> 宿主模式（伪造内存，写出自己的 pid）

if (args.Length >= 2 && args[0] == "host")
{
    Host(args[1]);
    return 0;
}

return Driver();

static int Driver()
{
    var pidFile = Path.Combine(Path.GetTempPath(), "memedit_selftest_" + Guid.NewGuid().ToString("N") + ".pid");
    var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
    psi.ArgumentList.Add("host");
    psi.ArgumentList.Add(pidFile);
    using var child = Process.Start(psi)!;

    int pid = 0;
    for (int i = 0; i < 100 && pid == 0; i++)
    {
        Thread.Sleep(100);
        if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile).Trim(), out var v)) pid = v;
    }
    if (pid == 0) { Console.WriteLine("[FAIL] 宿主没起来"); return 1; }
    Console.WriteLine($"[ok]   宿主进程 pid={pid}");

    int fails = 0;
    void Check(bool cond, string msg)
    {
        if (cond) Console.WriteLine("[ok]   " + msg);
        else { Console.WriteLine("[FAIL] " + msg); fails++; }
    }

    GameProcess gp = null;
    try { gp = GameProcess.AttachToPid(pid); Check(true, "AttachToPid 成功"); }
    catch (Exception ex) { Check(false, "AttachToPid 失败: " + ex.Message); child.Kill(); return 1; }
    using var _gp = gp;

    try
    {
        var live = LiveSave.Discover(gp, m => Console.WriteLine("       " + m));
        Check(live.Keys.Any(), "扫描到属性项: " + live.Keys.Count() + " 个");
        Check(live.GetValue("property_Property_Money") == 125490365, "读到 Money = " + live.GetValue("property_Property_Money"));
        Check(live.GetValue("property_Property_Stamina") == 155, "读到 Stamina = " + live.GetValue("property_Property_Stamina"));
        Check(live.GetValue("property_Property_Charm") == 247, "读到 Charm = " + live.GetValue("property_Property_Charm"));

        // 等长改写
        Check(live.SetValue("property_Property_Money", 999999999), "SetValue Money 999999999 返回成功");
        Check(live.GetValue("property_Property_Money") == 999999999, "复核 Money = " + live.GetValue("property_Property_Money"));

        // 变短改写
        Check(live.SetValue("property_Property_Stamina", 7), "SetValue Stamina 7（变短）成功");
        Check(live.GetValue("property_Property_Stamina") == 7, "复核 Stamina = " + live.GetValue("property_Property_Stamina"));

        // 变长改写（触发伪造字符串 + 指针替换）
        Check(live.SetValue("property_Property_Charm", 1234567890), "SetValue Charm 1234567890（变长）成功");
        Check(live.GetValue("property_Property_Charm") == 1234567890, "复核 Charm = " + live.GetValue("property_Property_Charm"));

        // 负数
        Check(live.SetValue("property_Property_Morality", -999), "SetValue Morality -999 成功");
        Check(live.GetValue("property_Property_Morality") == -999, "复核 Morality = " + live.GetValue("property_Property_Morality"));

        // 不存在的键
        Check(live.GetValue("property_Property_NotExist") is null, "不存在的键返回 null");
        Check(!live.SetValue("property_Property_NotExist", 1), "不存在的键写入返回 false");
    }
    catch (Exception ex)
    {
        Console.WriteLine("[FAIL] 异常: " + ex.Message);
        fails++;
    }
    finally
    {
        try { child.Kill(); } catch { }
        try { File.Delete(pidFile); } catch { }
    }

    Console.WriteLine(fails == 0 ? "全部通过" : $"失败 {fails} 项");
    return fails == 0 ? 0 : 1;
}

static void Host(string pidFile)
{
    // 伪造 klass：offset 0x10 放 name 指针，指向 C 字符串 "String"
    long klass = (long)Marshal.AllocHGlobal(0x40);
    for (int i = 0; i < 0x40; i++) Marshal.WriteByte((IntPtr)(klass + i), 0);
    var nameBytes = Encoding.ASCII.GetBytes("String\0");
    long namePtr = (long)Marshal.AllocHGlobal(nameBytes.Length);
    Marshal.Copy(nameBytes, 0, (IntPtr)namePtr, nameBytes.Length);
    Marshal.WriteInt64((IntPtr)(klass + 0x10), namePtr);

    long MakeString(string text)
    {
        int need = 0x14 + text.Length * 2 + 8;
        long p = (long)Marshal.AllocHGlobal(need);
        for (int i = 0; i < need; i++) Marshal.WriteByte((IntPtr)(p + i), 0);
        Marshal.WriteInt64((IntPtr)p, klass);
        Marshal.WriteInt32((IntPtr)(p + 0x10), text.Length);
        var b = Encoding.Unicode.GetBytes(text);
        Marshal.Copy(b, 0, (IntPtr)(p + 0x14), b.Length);
        return p;
    }

    var kv = new (string Key, string Value)[]
    {
        ("property_Property_Money", "125490365"),
        ("property_Property_Stamina", "155"),
        ("property_Property_Charm", "247"),
        ("property_Property_Morality", "-7"),
        ("property_Property_Wisdom", "181"),
        ("property_Property_MMFavorability", "44"),
    };

    // Entry 数组：前面留 0x100 个 0，方便回溯时找到数组起点
    int stride = 0x18;
    int arrSize = 0x100 + stride * kv.Length;
    long arr = (long)Marshal.AllocHGlobal(arrSize);
    for (int i = 0; i < arrSize; i++) Marshal.WriteByte((IntPtr)(arr + i), 0);

    for (int i = 0; i < kv.Length; i++)
    {
        long entry = arr + 0x100 + stride * i;
        Marshal.WriteInt32((IntPtr)entry, i);            // hashCode
        Marshal.WriteInt32((IntPtr)(entry + 4), 0);       // next
        Marshal.WriteInt64((IntPtr)(entry + 8), MakeString(kv[i].Key));
        Marshal.WriteInt64((IntPtr)(entry + 0x10), MakeString(kv[i].Value));
    }

    File.WriteAllText(pidFile, Environment.ProcessId.ToString());
    Thread.Sleep(TimeSpan.FromSeconds(90));
}