using Microsoft.AspNetCore.Mvc;
using Notes.Features.EntryActions;

namespace Notes.Features.Components.Pinning;

/// <summary>Answers <c>POST ?pin=everyone|me</c>: pins what is selected in the directory (<see cref="SelectionPinner"/>).</summary>
public sealed class PinHandler(SelectionPinner pinner) : IEntryPostAction
{
    public string Parameter => "pin";
    public AccessNeeded Needs => AccessNeeded.Readable;

    public Task<IActionResult> PostAsync(EntryRequest request) => pinner.RunAsync(request, pins: true);
}

/// <summary>Answers <c>POST ?unpin=everyone|me</c>: unpins what is pinned of what is selected in the directory.</summary>
public sealed class UnpinHandler(SelectionPinner pinner) : IEntryPostAction
{
    public string Parameter => "unpin";
    public AccessNeeded Needs => AccessNeeded.Readable;

    public Task<IActionResult> PostAsync(EntryRequest request) => pinner.RunAsync(request, pins: false);
}
