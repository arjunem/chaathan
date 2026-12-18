using System.IO;
using System.Security.Cryptography;
using System.Text;
using Google.Apis.Json;
using Google.Apis.Util.Store;

namespace Chaathan.App;

/// <summary>
/// Keeps the Google sign-in token on disk encrypted with Windows DPAPI, so only your Windows
/// account on this PC can read it. (The SDK's own FileDataStore writes it as plain JSON.)
/// </summary>
internal sealed class DpapiDataStore(string folder) : IDataStore
{
    // Extra entropy so other apps running as you can't decrypt it by guessing it is plain DPAPI.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Chaathan.GoogleToken.v1");

    public string Folder { get; } = folder;

    public Task StoreAsync<T>(string key, T value)
    {
        Directory.CreateDirectory(Folder);
        var json = Encoding.UTF8.GetBytes(NewtonsoftJsonSerializer.Instance.Serialize(value));
        var sealedBytes = ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser);
        var path = PathFor<T>(key);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, sealedBytes);
        File.Move(temp, path, overwrite: true);
        return Task.CompletedTask;
    }

    public Task<T> GetAsync<T>(string key)
    {
        var path = PathFor<T>(key);
        if (!File.Exists(path)) return Task.FromResult<T>(default!);
        try
        {
            var json = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
            return Task.FromResult(NewtonsoftJsonSerializer.Instance.Deserialize<T>(Encoding.UTF8.GetString(json)));
        }
        catch (CryptographicException)
        {
            // Copied from another PC or user, or damaged: treat it as signed out.
            File.Delete(path);
            return Task.FromResult<T>(default!);
        }
    }

    public Task DeleteAsync<T>(string key)
    {
        var path = PathFor<T>(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        if (Directory.Exists(Folder))
            foreach (var file in Directory.GetFiles(Folder, "*.bin"))
                File.Delete(file);
        return Task.CompletedTask;
    }

    private string PathFor<T>(string key)
    {
        var name = $"{typeof(T).Name}-{key}";
        foreach (var bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
        return Path.Combine(Folder, name + ".bin");
    }
}
