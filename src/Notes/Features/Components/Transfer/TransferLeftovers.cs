namespace Notes.Features.Components.Transfer;

/// <summary>
/// What a transfer that is done leaves in the app's data: the originals of what was moved or deleted. Deleted apart from it, as that takes long
/// for many files, and nothing needs to be locked for it. Failing to delete them doesn't fail the transfer.
/// </summary>
public sealed class TransferLeftovers(Action delete)
{
    public void Delete() => delete();
}
