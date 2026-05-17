using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SyncCity.Services;

/// <summary>
/// Securely stores and retrieves the OpenAI API key using DPAPI (ProtectedData).
/// The key is encrypted per-user and persisted to a local file.
/// </summary>
public static class ApiKeyStore
{
    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SyncCity", "apikey.dat");

    /// <summary>Saves the API key, encrypted with DPAPI.</summary>
    public static void Save(string apiKey)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        byte[] plainBytes = Encoding.UTF8.GetBytes(apiKey);
        byte[] encrypted = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(StorePath, encrypted);
    }

    /// <summary>Loads and decrypts the stored API key. Returns null if not found or corrupted.</summary>
    public static string? Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return null;
            byte[] encrypted = File.ReadAllBytes(StorePath);
            byte[] plainBytes = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Returns true if a stored key exists.</summary>
    public static bool HasKey() => File.Exists(StorePath);

    /// <summary>Deletes the stored key.</summary>
    public static void Clear()
    {
        try { if (File.Exists(StorePath)) File.Delete(StorePath); }
        catch { }
    }
}
