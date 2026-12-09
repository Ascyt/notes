namespace Notes.Features.Markdown.Titles;

/// <summary>
/// Brings the titles of the markdown files in line with the disk (<see cref="MarkdownTitleIndex.WalkAll"/>): a file added, changed or deleted on
/// the server by hand shows its title once this found it. Walks every location, but only reads the files that changed. A run that comes while
/// the last one still walks is left out.
/// </summary>
public sealed class RescanMarkdownTitlesJob(MarkdownTitleIndex titles, ILogger<RescanMarkdownTitlesJob> logger)
{
    public const string Id = "rescan-markdown-titles";

    private static int _running;

    public void Run()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
            return;
        try
        {
            System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
            titles.WalkAll();
            logger.LogDebug("Looked through the titles of the markdown files in {milliseconds} ms", took.ElapsedMilliseconds);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }
}
