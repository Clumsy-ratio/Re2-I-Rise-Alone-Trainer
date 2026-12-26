using System.Text;

namespace SaveCodec;

/// <summary>SaveData.dat 的读写入口。Load/Save 依赖 <see cref="SaveCrypto"/>。</summary>
public static class SaveFileCodec
{
    public static string DefaultSavePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        @"AppData\LocalLow\ProudmateEntertainment\重生2我独自逆袭\SaveData.dat");

    public static SaveDocument Load(string datPath)
    {
        var raw = File.ReadAllBytes(datPath);
        var json = SaveCrypto.Decrypt(raw);
        return SaveDocument.FromJson(json);
    }

    public static string Backup(string datPath)
    {
        var dir = Path.Combine(Path.GetDirectoryName(datPath)!, "FavEditorBackup");
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, "SaveData_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".dat");
        File.Copy(datPath, target, overwrite: false);
        return target;
    }

    public static void Save(SaveDocument doc, string datPath)
    {
        var raw = SaveCrypto.Encrypt(doc.ToJson());
        // 原子写：先写临时文件再替换，避免中途失败毁档
        var tmp = datPath + ".tmp";
        File.WriteAllBytes(tmp, raw);
        File.Move(tmp, datPath, overwrite: true);
    }

    public static bool IsGameRunning()
        => System.Diagnostics.Process.GetProcessesByName("重生2我独自逆袭").Length > 0;
}
