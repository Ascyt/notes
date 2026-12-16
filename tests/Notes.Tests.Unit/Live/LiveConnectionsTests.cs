using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Live;

namespace Notes.Tests.Unit.Live;

/// <summary>
/// A page that doesn't take what it is sent never holds up the sender for long: it is closed instead (it connects again, and is told what is
/// current), so that nothing the sender holds meanwhile (the gate of a file edited live) stays held.
/// </summary>
public sealed class LiveConnectionsTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task A_page_that_takes_nothing_is_closed_after_the_timeout()
    {
        FakeHub hub = new(takes: false);
        LiveConnections connections = new(hub, TimeProvider.System, NullLogger<LiveConnections>.Instance) { SendTimeout = Timeout };
        bool closed = false;
        LiveConnection connection = new("c1", new ClaimsPrincipal(), _ => false, () => closed = true);

        Task send = connections.SendAsync(connection, "edit", null, TestContext.Current.CancellationToken);

        // (Well within the time a test may take, but much longer than the timeout)
        Task first = await Task.WhenAny(send, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Same(send, first);
        _ = await Assert.ThrowsAsync<TimeoutException>(() => send);
        Assert.True(closed);
    }

    [Fact]
    public async Task A_page_that_takes_it_is_not_closed()
    {
        LiveConnections connections = new(new FakeHub(takes: true), TimeProvider.System, NullLogger<LiveConnections>.Instance) { SendTimeout = Timeout };
        bool closed = false;
        LiveConnection connection = new("c1", new ClaimsPrincipal(), _ => false, () => closed = true);

        await connections.SendAsync(connection, "edit", null, TestContext.Current.CancellationToken);

        Assert.False(closed);
    }

    [Fact]
    public async Task A_send_the_caller_cancels_is_no_timeout()
    {
        LiveConnections connections = new(new FakeHub(takes: false), TimeProvider.System, NullLogger<LiveConnections>.Instance)
        {
            SendTimeout = TimeSpan.FromMinutes(1),
        };
        bool closed = false;
        LiveConnection connection = new("c1", new ClaimsPrincipal(), _ => false, () => closed = true);
        using CancellationTokenSource cancel = new(Timeout);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connections.SendAsync(connection, "edit", null, cancel.Token));

        Assert.False(closed);
    }

    /// <summary>A hub whose pages take every message (<c>takes</c>), or none: the send waits until it is cancelled.</summary>
    private sealed class FakeHub(bool takes) : IHubContext<LiveHub>, IHubClients, IClientProxy
    {
        IHubClients IHubContext<LiveHub>.Clients => this;
        IGroupManager IHubContext<LiveHub>.Groups => throw new NotSupportedException();

        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            => takes ? Task.CompletedTask : Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);

        IClientProxy IHubClients<IClientProxy>.All => this;
        IClientProxy IHubClients<IClientProxy>.AllExcept(IReadOnlyList<string> excludedConnectionIds) => this;
        IClientProxy IHubClients<IClientProxy>.Client(string connectionId) => this;
        IClientProxy IHubClients<IClientProxy>.Clients(IReadOnlyList<string> connectionIds) => this;
        IClientProxy IHubClients<IClientProxy>.Group(string groupName) => this;
        IClientProxy IHubClients<IClientProxy>.GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => this;
        IClientProxy IHubClients<IClientProxy>.Groups(IReadOnlyList<string> groupNames) => this;
        IClientProxy IHubClients<IClientProxy>.User(string userId) => this;
        IClientProxy IHubClients<IClientProxy>.Users(IReadOnlyList<string> userIds) => this;
    }
}
