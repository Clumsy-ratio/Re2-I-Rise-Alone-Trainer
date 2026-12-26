using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Resp2FavEditor;

/// <summary>启动时采集本机配置（写进日志，报错时便于判断环境问题）。全部包在 try/catch 里，绝不因取不到某项而崩。</summary>
public static class SysInfo
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public static ulong TotalPhysicalMemoryBytes()
    {
        try
        {
            var st = new MEMORYSTATUSEX();
            st.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref st)) return st.ullTotalPhys;
        }
        catch { }
        return 0;
    }

    public static string CpuName()
    {
        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey("HARDWARE" + Path.DirectorySeparatorChar + "DESCRIPTION" + Path.DirectorySeparatorChar + "System" + Path.DirectorySeparatorChar + "CentralProcessor" + Path.DirectorySeparatorChar + "0"))
            {
                var v = key?.GetValue("ProcessorNameString") as string;
                if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            }
        }
        catch { }
        try
        {
            var env = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
            if (!string.IsNullOrWhiteSpace(env)) return env.Trim();
        }
        catch { }
        return "(未知)";
    }

    public static string WindowsProductName()
    {
        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey("SOFTWARE" + Path.DirectorySeparatorChar + "Microsoft" + Path.DirectorySeparatorChar + "Windows NT" + Path.DirectorySeparatorChar + "CurrentVersion"))
            {
                if (key == null) return "(未知)";
                var name = key.GetValue("ProductName") as string;
                var display = key.GetValue("DisplayVersion") as string;
                var build = key.GetValue("CurrentBuildNumber") as string;
                var ubr = key.GetValue("UBR");
                var sb = new System.Text.StringBuilder();
                sb.Append(string.IsNullOrWhiteSpace(name) ? "(未知)" : name.Trim());
                if (!string.IsNullOrWhiteSpace(display)) sb.Append(" ").Append(display.Trim());
                if (!string.IsNullOrWhiteSpace(build)) sb.Append(" (Build ").Append(build.Trim()).Append(".").Append(ubr ?? "?").Append(")");
                return sb.ToString();
            }
        }
        catch { }
        return Environment.OSVersion.VersionString;
    }

    public static string ComputerModel()
    {
        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey("HARDWARE" + Path.DirectorySeparatorChar + "DESCRIPTION" + Path.DirectorySeparatorChar + "System" + Path.DirectorySeparatorChar + "BIOS"))
            {
                var maker = key?.GetValue("SystemManufacturer") as string;
                var model = key?.GetValue("SystemProductName") as string;
                var joined = ((maker ?? "") + " " + (model ?? "")).Trim();
                if (joined.Length > 0) return joined;
            }
        }
        catch { }
        return "(未知)";
    }

    /// <summary>多行“键：值”清单。</summary>
    public static string Describe()
    {
        var lines = new List<string>();
        void Add(string label, Func<string> getter)
        {
            string v;
            try { v = getter(); } catch (Exception ex) { v = "(采集失败: " + ex.Message + ")"; }
            lines.Add("  " + label + "：" + (string.IsNullOrWhiteSpace(v) ? "(未知)" : v));
        }

        Add("操作系统", () => WindowsProductName());
        Add("OS 版本号", () => Environment.OSVersion.VersionString);
        Add("系统架构", () => RuntimeInformation.OSArchitecture.ToString() + " / 进程 " + RuntimeInformation.ProcessArchitecture);
        Add("电脑品牌型号", () => ComputerModel());
        Add("CPU", () => CpuName());
        Add("CPU 逻辑核心数", () => Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture));
        Add("物理内存", () =>
        {
            var bytes = TotalPhysicalMemoryBytes();
            return bytes == 0 ? "(未知)" : (bytes / 1024.0 / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        });
        Add("计算机名", () => Environment.MachineName);
        Add("当前用户", () => Environment.UserName);
        Add(".NET 运行时", () => Environment.Version.ToString() + " / " + RuntimeInformation.FrameworkDescription);
        Add("进程是否 64 位", () => Environment.Is64BitProcess ? "是" : "否");
        Add("界面语言", () => CultureInfo.CurrentUICulture.Name + " (" + CultureInfo.CurrentUICulture.DisplayName + ")");
        Add("时区", () => TimeZoneInfo.Local.Id + " / UTC" + TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).ToString(@"hh\:mm"));
        Add("屏幕", () =>
        {
            var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            return b.Width + "x" + b.Height;
        });
        Add("DPI 缩放", () =>
        {
            using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                return (g.DpiX / 96.0).ToString("0.0#", CultureInfo.InvariantCulture) + "x (DpiX=" + g.DpiX.ToString("0", CultureInfo.InvariantCulture) + ")";
        });
        Add("程序版本", () =>
        {
            var asm = typeof(SysInfo).Assembly.GetName();
            return (asm.Version?.ToString() ?? "?") + " / " + asm.Name;
        });
        Add("进程路径", () => Environment.ProcessPath ?? "(未知)");
        Add("工作目录", () => Environment.CurrentDirectory);
        Add("命令行", () => Environment.CommandLine);

        return string.Join(Environment.NewLine, lines);
    }

}
