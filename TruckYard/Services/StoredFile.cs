namespace TruckYard.Services;

internal static class StoredFile
{
    public static string Resolve(string folder, string name)
    {
        if (name is "" or "." or ".." || name != Path.GetFileName(name) || name.Contains('\\') ||
            name.Contains(':') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException("Nome de arquivo inválido.");
        var path = Path.Combine(folder, name);
        if (new DirectoryInfo(folder).LinkTarget != null || new FileInfo(path).LinkTarget != null)
            throw new InvalidDataException("O arquivo deve pertencer ao armazenamento local.");
        return path;
    }
}
