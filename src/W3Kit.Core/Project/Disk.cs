namespace W3Kit.Project;

/// <summary>Переименования с повтором: антивирус и индексатор Windows на миг держат только что записанное, и первая попытка падает.</summary>
public static class Disk
{
    public static void MoveDirectory(string from, string to) => Retry(() => Directory.Move(from, to));
    public static void MoveFile(string from, string to) => Retry(() => File.Move(from, to, true));
    static void Retry(Action a)
    {
        for (int wait = 20; ; wait *= 2)
            try { a(); return; } catch (Exception e) when (e is IOException or UnauthorizedAccessException && wait <= 1300) { Thread.Sleep(wait); }
    }
}
