using System.Windows.Forms;

namespace Resp2FavEditor;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try { AppLog.Init(); } catch { }

        var argv = args ?? Array.Empty<string>();
        AppLog.Info("命令行参数：" + (argv.Length == 0 ? "(无)" : string.Join(" ", argv)));
        try { AppLog.Info("系统信息：" + Environment.NewLine + SysInfo.Describe()); }
        catch (Exception ex) { AppLog.Warn("系统信息采集失败：" + ex.Message); }

        if (HasFlag(argv, "--selftest")) return SelfTest.Run();

        // --e2e "<存档路径>"：命令行静默端到端验收（源存档只读，全程在副本上做）
        string e2eArg = ArgValue(argv, "--e2e");
        if (HasFlag(argv, "--e2e") || e2eArg != null)
        {
            string target = string.IsNullOrEmpty(e2eArg) ? ArgValue(argv, "--dat") : e2eArg;
            return EndToEndRunner.Run(target);
        }

        try { Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); } catch { }
        Application.EnableVisualStyles();
        try { Application.SetCompatibleTextRenderingDefault(false); } catch { }
        try { Application.SetDefaultFont(new Font("Microsoft YaHei UI", 9F)); } catch { }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += OnThreadException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

        try { CharacterCatalog.Reload(true); } catch (Exception ex) { AppLog.Warn("角色表加载失败：" + ex.Message); }

        string datPath = ArgValue(argv, "--dat");

        if (HasFlag(argv, "--smoke")) return SmokeTest.Run(datPath);

        try
        {
            Application.Run(new MainForm(datPath));
        }
        catch (Exception ex)
        {
            AppLog.Error("主窗口异常退出", ex);
            MessageBox.Show(ErrorText.For(ex, "程序运行") + Environment.NewLine + Environment.NewLine + "日志：" + AppLog.LogFile,
                "程序错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 3;
        }

        AppLog.Info("程序正常退出");
        return 0;
    }

    private static void OnThreadException(object sender, System.Threading.ThreadExceptionEventArgs e)
    {
        AppLog.Error("界面线程未处理异常", e.Exception);
        try
        {
            MessageBox.Show(ErrorText.For(e.Exception, "程序运行") + Environment.NewLine + Environment.NewLine + "日志：" + AppLog.LogFile,
                "程序错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        AppLog.Error("后台线程未处理异常", e.ExceptionObject as Exception);
    }

    private static bool HasFlag(string[] argv, string flag)
    {
        foreach (var a in argv)
            if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string ArgValue(string[] argv, string name)
    {
        for (int i = 0; i < argv.Length; i++)
        {
            var a = argv[i];
            if (a.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
                return a.Substring(name.Length + 1).Trim().Trim('"');
            if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase) && i + 1 < argv.Length)
                return argv[i + 1].Trim().Trim('"');
        }
        return null;
    }
}

/// <summary>无人值守冒烟：真的建窗口、走启动载入，2.5 秒后写状态文件并退出。</summary>
internal static class SmokeTest
{
    public static int Run(string datPath)
    {
        int exit = 0;
        var form = new MainForm(datPath);
        form.ShowInTaskbar = false;
        form.WindowState = FormWindowState.Minimized;

        var timer = new System.Windows.Forms.Timer();
        timer.Interval = 2500;
        timer.Tick += delegate
        {
            timer.Stop();
            try
            {
                string state = form.DescribeState();
                string report = Path.Combine(AppContext.BaseDirectory, "smoke_report.txt");
                File.WriteAllText(report, state + Environment.NewLine, new System.Text.UTF8Encoding(false));
                AppLog.Info("冒烟测试状态：" + state);
            }
            catch (Exception ex)
            {
                exit = 4;
                AppLog.Error("冒烟测试写状态失败", ex);
            }
            finally
            {
                form.Close();
            }
        };

        form.Shown += delegate { timer.Start(); };
        Application.Run(form);
        AppLog.Info("冒烟测试结束，退出码 " + exit);
        return exit;
    }
}
