using System.Security.Cryptography;

namespace TruckYard.Security;

public sealed class FirstAccess(IWebHostEnvironment environment)
{
    private readonly string path = Path.Combine(environment.ContentRootPath, "data", "first-access.txt");

    public void Prepare(bool needsAdmin)
    {
        if (!needsAdmin)
        {
            Clear();
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, RandomNumberGenerator.GetHexString(24) + Environment.NewLine);
    }

    public bool Accepts(string code) =>
        File.Exists(path) && string.Equals(File.ReadAllText(path).Trim(), code.Trim(), StringComparison.Ordinal);

    public void Clear()
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
