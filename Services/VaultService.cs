using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Centik.Services;

public static class VaultService
{
    private static readonly byte[] Salt = Encoding.UTF8.GetBytes("CentikDynamicIsland_VaultSalt_v1");

    public static string HashPin(string pin)
    {
        byte[] bytes = Encoding.UTF8.GetBytes("CENTIK_PIN:" + pin.Trim());
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public static string EncryptSecret(string plainText, string pin)
    {
        if (string.IsNullOrEmpty(plainText)) return "";
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(pin.Trim(), Salt, 40_000, HashAlgorithmName.SHA256, 32);
        using var aes = Aes.Create();
        aes.Key = key;
        aes.GenerateIV();

        using var ms = new MemoryStream();
        ms.Write(aes.IV, 0, aes.IV.Length);
        using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
        using (var sw = new StreamWriter(cs, Encoding.UTF8))
        {
            sw.Write(plainText);
        }

        byte[] aesCipher = ms.ToArray();
        byte[] dpapiProtected = ProtectedData.Protect(aesCipher, Salt, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(dpapiProtected);
    }

    public static string? DecryptSecret(string encryptedBase64, string pin)
    {
        if (string.IsNullOrWhiteSpace(encryptedBase64)) return "";
        try
        {
            byte[] dpapiBytes = Convert.FromBase64String(encryptedBase64);
            byte[] aesCipher = ProtectedData.Unprotect(dpapiBytes, Salt, DataProtectionScope.CurrentUser);
            if (aesCipher.Length < 16) return "";

            byte[] key = Rfc2898DeriveBytes.Pbkdf2(pin.Trim(), Salt, 40_000, HashAlgorithmName.SHA256, 32);
            using var aes = Aes.Create();
            aes.Key = key;
            byte[] iv = new byte[16];
            Buffer.BlockCopy(aesCipher, 0, iv, 0, 16);
            aes.IV = iv;

            using var ms = new MemoryStream(aesCipher, 16, aesCipher.Length - 16);
            using var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read);
            using var sr = new StreamReader(cs, Encoding.UTF8);
            return sr.ReadToEnd();
        }
        catch
        {
            return null;
        }
    }
}
