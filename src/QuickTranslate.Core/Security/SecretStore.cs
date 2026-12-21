using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace QuickTranslate.Core.Security;

/// <summary>Nomes dos segredos guardados (chaves de API).</summary>
public static class SecretNames
{
    public const string DeepLApiKey = "deepl-api-key";
    public const string LibreTranslateApiKey = "libretranslate-api-key";
}

/// <summary>Armazenamento de segredos (chaves de API). Nunca grava em texto puro.</summary>
public interface ISecretStore
{
    void Set(string name, string value);
    string? Get(string name);
    void Remove(string name);
}

/// <summary>
/// Segredos protegidos com Windows DPAPI (escopo do usuário atual): só o mesmo usuário, na mesma
/// máquina, consegue descriptografar. O arquivo contém apenas dados criptografados (base64).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretStore : ISecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("QuickTranslate.SecretStore.v1");
    private readonly string _path;
    private readonly object _gate = new();

    public DpapiSecretStore(string path)
    {
        _path = path;
    }

    public void Set(string name, string value)
    {
        lock (_gate)
        {
            var all = ReadAll();
            var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser);
            all[name] = Convert.ToBase64String(protectedBytes);
            WriteAll(all);
        }
    }

    public string? Get(string name)
    {
        lock (_gate)
        {
            if (!ReadAll().TryGetValue(name, out var b64)) return null;
            try
            {
                var plain = ProtectedData.Unprotect(Convert.FromBase64String(b64), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }
            catch (CryptographicException)
            {
                return null; // Outro usuário/máquina, ou dado corrompido.
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }

    public void Remove(string name)
    {
        lock (_gate)
        {
            var all = ReadAll();
            if (all.Remove(name)) WriteAll(all);
        }
    }

    private Dictionary<string, string> ReadAll()
    {
        if (!File.Exists(_path)) return new Dictionary<string, string>();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_path)) ?? new();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }

    private void WriteAll(Dictionary<string, string> all)
    {
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(all));
        File.Move(tmp, _path, overwrite: true);
    }
}
