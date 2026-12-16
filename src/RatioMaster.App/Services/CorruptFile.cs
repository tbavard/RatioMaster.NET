namespace RatioMaster.Services;

public static class CorruptFile
{
    /// <summary>
    /// Renames an unreadable data file so the next save does not overwrite it.
    /// Returns the new path, or null when the file could not be moved.
    /// </summary>
    public static string? MoveAside(string path)
    {
        try
        {
            var target = $"{path}.corrupt-{DateTime.Now:yyyyMMddHHmmss}";
            File.Move(path, target, overwrite: true);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
