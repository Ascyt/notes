namespace Notes.Tests.Common;

public static class TestDirectories
{
    /// <summary>
    /// Deletes the directory and everything in it, also files that are read-only: git writes its objects read-only (the history in <c>_/history</c>),
    /// which on Windows <see cref="Directory.Delete(string, bool)"/> refuses to delete. A commit of the history may still be under way (the
    /// last test moved the app's clock past its time): what it renames or adds meanwhile is waited out, a few times.
    /// </summary>
    public static void Delete(string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (!Directory.Exists(path))
                    return;
                foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                    }
                    // (A temporary file of git, renamed meanwhile)
                    catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
                    {
                    }
                }
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && attempt < 100)
            {
                Thread.Sleep(50);
            }
        }
    }
}
