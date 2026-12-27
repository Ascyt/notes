using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Operations;

/// <summary>
/// The marks of the entries of a listing that a storage operation works on: a bar after the name of each, and above the entries those that are
/// on their way into the directory (docs/development/storage-operations.md, Where it is shown). <see cref="Script"/> makes them.
/// </summary>
public class _EntriesInWork : PageModel
{
    public const string Script = "Features/Operations/_EntriesInWork.js";
    public const string Styles = "Features/Operations/_EntriesInWork.css";
}
