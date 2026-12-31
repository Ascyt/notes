using System.Net;
using System.Text.RegularExpressions;

namespace Notes.Tests.Integration.Runner;

/// <summary>What a runner query leads to, read from the list the server answers with (<c>?runner=</c>).</summary>
/// <param name="Address">Where it goes: the first result.</param>
public sealed partial record RunnerAnswer(string Address, RunnerAnswer.Entry[] Results, bool More)
{
    public sealed record Entry(string Address, string Path, string Completion, string ShownName, string? Detail, string Icon, bool PasswordLocked, bool HasCard)
    {
        /// <summary>The name at the end of its path (<c>/</c> for the root).</summary>
        public string Name => Path == "/" ? "/" : Path[(Path.LastIndexOf('/') + 1)..];
    }

    [GeneratedRegex("""<a id="runner-result-\d+"[^>]* href="(?<address>[^"]*)"[^>]* data-path="(?<path>[^"]*)" data-completion="(?<completion>[^"]*)"\s+data-card-beside="(?<card>[^"]*)"><i class="(?<icon>[^"]*) runner-result-icon"></i><span\s+class="runner-result-name">(?<name>.*?)</span>(<span class="runner-result-file-name[^>]*>(?<detail>.*?)</span>)?(?<lock><i class="fa-solid fa-lock)?""",
        RegexOptions.Singleline)]
    private static partial Regex ResultPattern();

    public static async Task<RunnerAnswer> ReadAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        string html = await response.Content.ReadAsStringAsync(cancellation);
        Entry[] results = [.. ResultPattern().Matches(html).Select(match => new Entry(Of(match, "address")!, Of(match, "path")!, Of(match, "completion")!,
            Of(match, "name")!, Of(match, "detail"), Of(match, "icon")!, match.Groups["lock"].Success, Of(match, "card") == "true"))];
        Assert.NotEmpty(results);
        return new RunnerAnswer(results[0].Address, results, html.Contains("id=\"runner-more\""));
    }

    private static string? Of(Match match, string group) => match.Groups[group] is { Success: true } found ? WebUtility.HtmlDecode(found.Value) : null;
}
