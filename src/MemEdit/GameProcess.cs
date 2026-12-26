using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MemEdit;

/// <summary>游戏进程的读写句柄。</summary>
public sealed class GameProcess : IDisposable
{
    public const string DefaultProcessName = "重生2我独自逆袭";

    public int Pid { get; }
    private readonly IntPtr _handle;
    private readonly List<long> _allocated = new();

    private GameProcess(int pid, IntPtr h) { Pid = pid; _handle = h; }

    public static bool IsRunning(string name = DefaultProcessName)
        => Process.GetProcessesByName(name).Length > 0;

    public static GameProcess AttachToPid(int pid)
    {
        var h = Native.OpenProcess(
            Native.PROCESS_VM_READ | Native.PROCESS_VM_WRITE | Native.PROCESS_VM_OPERATION | Native.PROCESS_QUERY_INFORMATION,
            false, pid);
        if (h == IntPtr.Zero)
        {
            var err = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"打开进程失败 (pid={pid}, err={err})。请尝试以管理员身份运行修改器。");
        }
        return new GameProcess(pid, h);
    }

    public static GameProcess Attach(string name = DefaultProcessName)
    {
        var procs = Process.GetProcessesByName(name);
        if (procs.Length == 0) throw new InvalidOperationException("游戏没有在运行：" + name);
        var pid = procs[0].Id;
        var h = Native.OpenProcess(
            Native.PROCESS_VM_READ | Native.PROCESS_VM_WRITE | Native.PROCESS_VM_OPERATION | Native.PROCESS_QUERY_INFORMATION,
            false, pid);
        if (h == IntPtr.Zero)
        {
            var err = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"打开进程失败 (pid={pid}, err={err})。请尝试以管理员身份运行修改器。");
        }
        return new GameProcess(pid, h);
    }

    public bool TryRead(long addr, Span<byte> buf)
    {
        var tmp = new byte[buf.Length];
        if (!Native.ReadProcessMemory(_handle, (IntPtr)addr, tmp, (IntPtr)tmp.Length, out var read) || (int)read != tmp.Length)
            return false;
        tmp.CopyTo(buf);
        return true;
    }

    public bool TryReadBytes(long addr, int size, out byte[] data)
    {
        data = new byte[size];
        if (!Native.ReadProcessMemory(_handle, (IntPtr)addr, data, (IntPtr)size, out var read) || (int)read != size)
        { data = null; return false; }
        return true;
    }

    public bool TryWrite(long addr, ReadOnlySpan<byte> data)
    {
        var tmp = data.ToArray();
        return Native.WriteProcessMemory(_handle, (IntPtr)addr, tmp, (IntPtr)tmp.Length, out var written)
               && (int)written == tmp.Length;
    }

    public long ReadInt64(long addr)
    {
        if (!TryReadBytes(addr, 8, out var b)) return 0;
        return BitConverter.ToInt64(b, 0);
    }

    public int ReadInt32(long addr)
    {
        if (!TryReadBytes(addr, 4, out var b)) return 0;
        return BitConverter.ToInt32(b, 0);
    }

    /// <summary>枚举所有可读写的私有提交区（托管堆就住在这里）。</summary>
    public List<(long Start, long Size)> ReadWriteRegions(long maxSizePerRegion = 512L * 1024 * 1024)
    {
        var list = new List<(long, long)>();
        long addr = 0;
        var mbiSize = (IntPtr)Marshal.SizeOf<Native.MEMORY_BASIC_INFORMATION64>();
        while (addr < 0x7FFFFFFF0000L)
        {
            if (Native.VirtualQueryEx(_handle, (IntPtr)addr, out var mbi, mbiSize) == IntPtr.Zero) break;
            long regionSize = (long)mbi.RegionSize;
            if (regionSize <= 0) break;
            bool writable = mbi.Protect is Native.PAGE_READWRITE or Native.PAGE_EXECUTE_READWRITE or Native.PAGE_WRITECOPY or Native.PAGE_EXECUTE_WRITECOPY;
            bool guarded = (mbi.Protect & Native.PAGE_GUARD) != 0;
            if (mbi.State == Native.MEM_COMMIT && writable && !guarded && regionSize <= maxSizePerRegion)
                list.Add(((long)mbi.BaseAddress, regionSize));
            addr = (long)mbi.BaseAddress + regionSize;
            if (addr <= 0) break;
        }
        return list;
    }

    /// <summary>读 IL2CPP 托管字符串；校验 klass->name == "String"。</summary>
    public string ReadManagedString(long objAddr, int maxLen = 512)
    {
        if (objAddr <= 0x10000) return null;
        if (!TryReadBytes(objAddr, 24, out var head)) return null;
        var klass = BitConverter.ToInt64(head, 0);
        var length = BitConverter.ToInt32(head, 0x10);
        if (klass <= 0x10000 || length < 0 || length > maxLen) return null;
        if (!TryReadBytes(klass, 0x20, out var khead)) return null;
        var namePtr = BitConverter.ToInt64(khead, 0x10);
        var name = ReadCString(namePtr, 32);
        if (name != "String") return null;
        var byteLen = length * 2;
        if (!TryReadBytes(objAddr + 0x14, byteLen, out var chars)) return null;
        return System.Text.Encoding.Unicode.GetString(chars);
    }

    public string ReadCString(long addr, int maxLen = 64)
    {
        if (addr <= 0x10000) return null;
        if (!TryReadBytes(addr, maxLen, out var buf)) return null;
        int end = Array.IndexOf(buf, (byte)0);
        if (end < 0) end = buf.Length;
        if (end == 0) return null;
        return System.Text.Encoding.ASCII.GetString(buf, 0, end);
    }

    /// <summary>在目标进程申请一页内存（用于放置伪造的托管字符串，解决数值变长问题）。</summary>
    public long Allocate(int size)
    {
        var p = Native.VirtualAllocEx(_handle, IntPtr.Zero, (IntPtr)size,
            Native.MEM_COMMIT_ALLOC | Native.MEM_RESERVE, Native.PAGE_READWRITE);
        if (p == IntPtr.Zero) return 0;
        _allocated.Add((long)p);
        return (long)p;
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero) Native.CloseHandle(_handle);
    }
}
