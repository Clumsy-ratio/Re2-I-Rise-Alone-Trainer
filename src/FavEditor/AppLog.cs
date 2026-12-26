using System.Text;

namespace Resp2FavEditor;

/// <summary>
/// 极简日志器：写到 exe 同目录 logs\faveditor_yyyyMMdd.log（UTF-8，逐行落盘）。
/// 冷启动时的系统信息、载入路径、每处改动、异常堆栈都走这里。
/// </summary>
public static class AppLog
{
    private static readonly object Gate = new object();
    private static string _logDir;
    private static string _logFile;
    private static bool _initialized;

    public static string LogDirectory => _logDir;
    public static string LogFile => _logFile;

    public static void Init()
    {
        lock (Gate)
        {
            if (_initialized) return;
            _initialized = true;

            string dir = Path.Combine(AppContext.BaseDirectory, "logs");
            try
            {
                Directory.CreateDirectory(dir);
                // 试写一次，确认沙箱/权限允许
                File.AppendAllText(Path.Combine(dir, "write_probe.tmp"), "", Encoding.UTF8);
                File.Delete(Path.Combine(dir, "write_probe.tmp"));
                _logDir = dir;
            }
            catch
            {
                _logDir = Path.Combine(Path.GetTempPath(), "Resp2FavEditor_logs");
                try { Directory.CreateDirectory(_logDir); } catch { }
            }

            _logFile = Path.Combine(_logDir, "faveditor_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
        }

        Info("================ Resp2FavEditor 启动 ================");
        Info("exe 目录：" + AppContext.BaseDirectory);
        Info("日志文件：" + _logFile);
    }

    public static void Info(string message) => Write("INFO ", message);
    public static void Warn(string message) => Write("WARN ", message);

    public static void Error(string message, Exception ex = null)
        => Write("ERROR", ex == null ? message : message + Environment.NewLine + Describe(ex));

    public static string Describe(Exception ex)
    {
        if (ex == null) return "(无异常)";
        var sb = new StringBuilder();
        int depth = 0;
        for (var e = ex; e != null && depth < 8; e = e.InnerException, depth++)
        {
            sb.Append("  [").Append(depth).Append("] ").Append(e.GetType().FullName).Append(": ").Append(e.Message)
              .Append(Environment.NewLine).Append(e.StackTrace).Append(Environment.NewLine);
        }
        return sb.ToString();
    }

    /// <summary>读日志尾部若干行（给界面“查看日志”用）。</summary>
    public static string ReadTail(int maxLines = 300)
    {
        try
        {
            if (!string.IsNullOrEmpty(_logFile) && File.Exists(_logFile))
            {
                var lines = File.ReadAllLines(_logFile, Encoding.UTF8);
                int skip = Math.Max(0, lines.Length - maxLines);
                return string.Join(Environment.NewLine, lines.Skip(skip));
            }
        }
        catch (Exception ex)
        {
            return "(读取日志失败: " + ex.Message + ")";
        }
        return "(暂无日志)";
    }

    private static void Write(string level, string message)
    {
        if (!_initialized) Init();
        string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] [" + level + "] " + (message ?? string.Empty);
        lock (Gate)
        {
            try
            {
                if (!string.IsNullOrEmpty(_logFile))
                    File.AppendAllText(_logFile, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // 日志写不进去也不能让程序崩
            }
        }
    }
}
