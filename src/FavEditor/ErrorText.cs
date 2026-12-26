namespace Resp2FavEditor;

/// <summary>把异常翻译成用户看得懂的中文提示（原始堆栈仍然写日志）。</summary>
public static class ErrorText
{
    public static string For(Exception ex, string action)
    {
        string head = string.IsNullOrEmpty(action) ? "操作失败。" : action + "失败。";
        if (ex == null) return head + "（未知错误，详情见日志）";

        if (ex is NotSupportedException)
        {
            return head + Environment.NewLine + Environment.NewLine +
                   "当前版本还无法加解密这份存档（存档加解密模块 SaveCrypto 尚未实现）。" + Environment.NewLine +
                   "这不是你的操作问题：解密结论补齐后，重新编译的版本就能正常读取/写入。" + Environment.NewLine + Environment.NewLine +
                   "技术信息：" + ex.Message + Environment.NewLine +
                   "（完整堆栈已写入日志）";
        }

        if (ex is System.IO.FileNotFoundException || ex is System.IO.DirectoryNotFoundException)
        {
            return head + Environment.NewLine + Environment.NewLine +
                   "找不到存档文件：" + ex.Message + Environment.NewLine +
                   "请确认路径正确，或先在游戏里存一次档再试。";
        }

        if (ex is UnauthorizedAccessException)
        {
            return head + Environment.NewLine + Environment.NewLine +
                   "没有权限访问该文件：" + ex.Message + Environment.NewLine +
                   "请把存档路径指向你有读写权限的文件夹，或右键以管理员身份运行本工具。";
        }

        if (ex is IOException)
        {
            return head + Environment.NewLine + Environment.NewLine +
                   "文件读写失败（可能被占用）：" + ex.Message + Environment.NewLine +
                   "请确认游戏已完全退出（包括后台的启动器进程），再重试。";
        }

        if (ex is System.Text.Json.JsonException)
        {
            return head + Environment.NewLine + Environment.NewLine +
                   "解密后的内容不是合法 JSON：" + ex.Message + Environment.NewLine +
                   "这份存档可能与当前工具支持的版本不一致。";
        }

        if (ex is ArgumentException)
        {
            return head + Environment.NewLine + Environment.NewLine + ex.Message;
        }

        return head + Environment.NewLine + Environment.NewLine +
               "发生未预期的错误：" + ex.GetType().Name + "：" + ex.Message + Environment.NewLine + Environment.NewLine +
               "完整堆栈已写入日志文件，可把日志发给开发者排查。";
    }
}
