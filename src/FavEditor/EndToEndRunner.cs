using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using SaveCodec;

namespace Resp2FavEditor;

/// <summary>
/// --e2e "&lt;存档路径&gt;"：命令行静默端到端验收。
/// 只把源存档当只读输入：复制到 exe 目录的 e2e_work 副本上完成 读→改→写→校验→还原，
/// 并用 SHA-256 前后对比，证明源存档一个字节都没被改。
/// 退出码 0=通过，1=失败；详细结果写 e2e_report.txt。
/// </summary>
internal static class EndToEndRunner
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    public static int Run(string sourcePath)
    {
        var report = new StringBuilder();
        string full = null;
        string before = null;
        string after = null;
        string detail = "";
        bool ok = false;

        report.Append("Resp2FavEditor 端到端验收报告  ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(Environment.NewLine);
        report.Append(new string('-', 72)).Append(Environment.NewLine);

        try
        {
            if (string.IsNullOrWhiteSpace(sourcePath)) sourcePath = SaveFileCodec.DefaultSavePath;
            full = Path.GetFullPath(sourcePath.Trim().Trim('"'));
            report.Append("源存档：").Append(full).Append(Environment.NewLine);
            if (!File.Exists(full)) throw new FileNotFoundException("源存档不存在：" + full, full);

            AppLog.Info("======== 端到端验收开始：源 " + full + " ========");
            before = Hash(full);

            detail = SelfTest.RunEndToEndOnCopy(full);

            after = Hash(full);
            ok = string.Equals(before, after, StringComparison.OrdinalIgnoreCase);
            if (!ok) detail += "；警告：源存档哈希发生变化！";
        }
        catch (Exception ex)
        {
            AppLog.Error("端到端验收失败", ex);
            detail = ex.GetType().Name + ": " + ex.Message;
            ok = false;
            try { if (full != null) after = Hash(full); } catch { }
        }
        finally
        {
            SelfTest.CleanupWorkCopy();
        }

        report.Append("源存档 SHA-256（前）：").Append(before ?? "(未计算)").Append(Environment.NewLine);
        report.Append("源存档 SHA-256（后）：").Append(after ?? "(未计算)").Append(Environment.NewLine);
        report.Append("源存档是否未被改动：").Append(string.Equals(before, after, StringComparison.OrdinalIgnoreCase) ? "是" : "否 —— 请检查！").Append(Environment.NewLine);
        report.Append(new string('-', 72)).Append(Environment.NewLine);
        report.Append("结果：").Append(ok ? "通过" : "失败").Append(Environment.NewLine);
        report.Append("详情：").Append(detail).Append(Environment.NewLine);
        report.Append(new string('-', 72)).Append(Environment.NewLine);
        report.Append("日志文件：").Append(AppLog.LogFile).Append(Environment.NewLine);

        string reportPath = Path.Combine(AppContext.BaseDirectory, "e2e_report.txt");
        try { File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false)); }
        catch (Exception ex) { AppLog.Error("写端到端报告失败", ex); }

        AttachConsoleSafe();
        try
        {
            Console.WriteLine("e2e: " + (ok ? "PASS" : "FAIL"));
            Console.WriteLine("source: " + (full ?? "(无)"));
            Console.WriteLine("sourceUnchanged: " + (string.Equals(before, after, StringComparison.OrdinalIgnoreCase) ? "yes" : "no"));
            Console.WriteLine("report: " + reportPath);
            Console.WriteLine("log: " + AppLog.LogFile);
        }
        catch { }

        AppLog.Info("======== 端到端验收结束：" + (ok ? "通过" : "失败") + " ========");
        return ok ? 0 : 1;
    }

    private static void AttachConsoleSafe()
    {
        try
        {
            AttachConsole(-1);
            var stdout = Console.OpenStandardOutput();
            if (stdout != null)
            {
                var writer = new StreamWriter(stdout, new UTF8Encoding(false));
                writer.AutoFlush = true;
                Console.SetOut(writer);
            }
        }
        catch { }
    }

    private static string Hash(string path)
    {
        try
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                var hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (var b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("计算哈希失败：" + ex.Message);
            return "(哈希失败)";
        }
    }
}
