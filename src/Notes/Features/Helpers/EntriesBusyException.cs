namespace Notes.Features.Helpers;

/// <summary>
/// What a request asked for needs entries that something else holds for longer than a request waits (<see cref="EntryLocks.EnterOrRefuseAsync"/>).
/// Answered with 409, by the page that has the request carried out.
/// </summary>
/// <param name="heldById">The operation that holds them, if it is one.</param>
public sealed class EntriesBusyException(Guid? heldById) : Exception("The entries are held by another operation.")
{
    public Guid? HeldById { get; } = heldById;
}
