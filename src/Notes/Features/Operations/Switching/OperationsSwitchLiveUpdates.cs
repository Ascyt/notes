using Notes.Features.Live;
using Notes.Features.Passwords;

namespace Notes.Features.Operations.Switching;

/// <summary>
/// Tells each page whether storage operations are switched on (the message <see cref="MessageName"/>, <c>{ "on": true }</c>), for the button of
/// the navbar, its dialog, and the switch itself (_Operations.ts).
/// </summary>
public sealed class OperationsSwitchLiveUpdates(StorageOperationsSwitch storageSwitch, LiveConnections connections, PasswordLocks locks,
    TimeProvider time, ILogger<OperationsSwitchLiveUpdates> logger) : LiveUpdates(connections, locks, time, logger)
{
    public const string MessageName = "operationsSwitch";

    protected override string Message => MessageName;

    protected override bool IsMoving => false;

    protected override IDisposable ListenToChanges(Action wake) => All(
        Listening(() => storageSwitch.SwitchedOff += wake, () => storageSwitch.SwitchedOff -= wake),
        Listening(() => storageSwitch.SwitchedOn += wake, () => storageSwitch.SwitchedOn -= wake));

    protected override object DataFor(LiveConnection connection) => new { on = storageSwitch.IsOn };
}
