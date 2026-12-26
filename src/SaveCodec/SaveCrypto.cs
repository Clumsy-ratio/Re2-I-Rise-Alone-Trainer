using System.Security.Cryptography;
using System.Text;

namespace SaveCodec;

/// <summary>
/// SaveData.dat 加解密。逆向自 FrameWork.Tool.Decrypt/Encrypt(byte[], string key)：
///   key   = Convert.FromBase64String(GameDataKey)   // "kujs1kkdlo4454GG00105sajuklmbkdl" -> 24 字节
///   RijndaelManaged { Mode = ECB, Padding = PKCS7, Key = key }（不设 IV）
///   明文为 UTF-8 JSON 文本。
/// </summary>
public static class SaveCrypto
{
    private const string GameDataKey = "kujs1kkdlo4454GG00105sajuklmbkdl";

    private static readonly byte[] KeyBytes = Convert.FromBase64String(GameDataKey);

    public static string Decrypt(byte[] cipher)
    {
        using var aes = Aes.Create();
        aes.Key = KeyBytes;
        aes.Mode = CipherMode.ECB;
        aes.Padding = PaddingMode.PKCS7;
        using var dec = aes.CreateDecryptor();
        var plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
        return Encoding.UTF8.GetString(plain);
    }

    public static byte[] Encrypt(string json)
    {
        using var aes = Aes.Create();
        aes.Key = KeyBytes;
        aes.Mode = CipherMode.ECB;
        aes.Padding = PaddingMode.PKCS7;
        using var enc = aes.CreateEncryptor();
        var data = Encoding.UTF8.GetBytes(json);
        return enc.TransformFinalBlock(data, 0, data.Length);
    }
}
