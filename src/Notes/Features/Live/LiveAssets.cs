namespace Notes.Features.Live;

/// <summary>
/// The script of the live connection, in the head of every layout (<c>_Head</c>, after SignalR's client from <c>wwwroot/lib</c> for logged-in
/// users), by its path in the library.
/// </summary>
public static class LiveAssets
{
    /// <summary>Connects the page, and gives the other scripts <c>live.on</c>.</summary>
    public const string Script = "Features/Live/live.js";
}
