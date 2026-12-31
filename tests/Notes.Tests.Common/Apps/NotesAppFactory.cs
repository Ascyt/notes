using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Notes.Features.Auth;
using Notes.Features.Configuration;

namespace Notes.Tests.Common.Apps;

/// <summary>
/// The whole app, as it runs in production (environment "Testing": the production pipeline, with its error pages), on a notes directory of
/// its own and with a clock the tests control. Users are signed in by <see cref="TestAuthentication"/> instead of Keycloak, and the
/// background jobs don't run by themselves (a test runs a job when it wants to).
/// </summary>
public class NotesAppFactory : WebApplicationFactory<Program>
{
    public NotesAppFactory()
    {
        string id = Guid.NewGuid().ToString("N");
        NotesDir = Path.Combine(Path.GetTempPath(), "notes-tests", id);
        _ = Directory.CreateDirectory(NotesDir);
        KillSwitchMarker = Path.Combine(Path.GetTempPath(), "notes-tests", id + ".killed");
        StorageOperationsOffMarker = Path.Combine(Path.GetTempPath(), "notes-tests", id + ".operations-off");
    }

    /// <summary>Where the kill switch of this app leaves its marker (by default it would be in the project's directory).</summary>
    public string KillSwitchMarker { get; }

    /// <summary>Where the switch for storage operations of this app leaves its marker.</summary>
    public string StorageOperationsOffMarker { get; }

    /// <summary>The notes directory of this app (physical).</summary>
    public string NotesDir { get; }

    /// <summary>
    /// The app's clock. Starts at the real time (the files on disk have real times), unless whoever makes the app sets another start, and
    /// only moves when a test moves it.
    /// </summary>
    public FakeTimeProvider Time { get; init; } = new(DateTimeOffset.UtcNow);

    /// <summary>Where the locked users are kept, in place of Keycloak.</summary>
    public TestUserLocks UserLocks { get; } = new();

    public NotesTree Tree => new(NotesDir, ConfigsChangedOnDisk, MarkdownChangedOnDisk);

    private IHost? _host;
    private IHostApplicationLifetime? _lifetime;

    protected override IHost CreateHost(IHostBuilder builder)
    {
        _host = base.CreateHost(builder);
        _lifetime = _host.Services.GetRequiredService<IHostApplicationLifetime>();
        return _host;
    }

    /// <summary>
    /// A test changed configuration files on disk, as someone on the server would: the app is told at once, rather than when its background
    /// job looks (only once it runs: when it starts, it looks anyway).
    /// </summary>
    public void ConfigsChangedOnDisk()
        => _host?.Services.GetRequiredService<Notes.Features.Configuration.FolderConfigStore>().Rescan();

    /// <summary>The users' preferences on disk were changed or removed by a test: the app reads all of them again (as a soft restart would).</summary>
    public void PreferencesChangedOnDisk()
        => _host?.Services.GetRequiredService<Notes.Features.Preferences.Users.UserPreferencesStore>().LoadAll();

    /// <summary>A test wrote markdown files on disk, as someone on the server would: the app reads their titles at once (as its background job would).</summary>
    public void MarkdownChangedOnDisk()
        => _host?.Services.GetRequiredService<Notes.Features.Markdown.Titles.MarkdownFileIndex>().WalkAll();

    /// <summary>Called (on the thread of the request) every time the app asks what a user may do with a physical path, before it is answered.</summary>
    public Action<ClaimsPrincipal, string>? BeforeAccessCheck { get; set; }

    private sealed class ObservedEntryAccess(EntryAccess inner, NotesAppFactory app) : IEntryAccess
    {
        public EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath)
        {
            app.BeforeAccessCheck?.Invoke(user, physicalPath);
            return inner.GetAccess(user, physicalPath);
        }

        // Passed on as it is: the app asks this way for what it has just listed, and must not look at the disk again here either
        public EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath, bool isDirectory)
        {
            app.BeforeAccessCheck?.Invoke(user, physicalPath);
            return inner.GetAccess(user, physicalPath, isDirectory);
        }

        public EntryAccessInfo GetAccess(ClaimsPrincipal user, string physicalPath, IConfigSnapshot snapshot)
        {
            app.BeforeAccessCheck?.Invoke(user, physicalPath);
            return inner.GetAccess(user, physicalPath, snapshot);
        }

        public bool CanManageConfiguration(ClaimsPrincipal user) => inner.CanManageConfiguration(user);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // The scripts and styles from the project (as in Development), as the tests don't run on a published app
        builder.UseStaticWebAssets();
        // Settings (not ConfigureAppConfiguration), as Program reads the configuration before the app is built
        builder.UseSetting("Config:Dir", NotesDir);
        // (It would listen on the port of a real site)
        builder.UseSetting("StartingPage", "false");
        builder.UseSetting("Config:Title", "Notes");
        builder.UseSetting("Config:KillSwitchMarker", KillSwitchMarker);
        builder.UseSetting("Config:StorageOperationsOffMarker", StorageOperationsOffMarker);
        builder.UseSetting("Config:Auth:Authority", "https://auth.invalid/realms/notes");
        builder.UseSetting("Config:Auth:ClientId", "notes-web");
        builder.UseSetting("Config:Auth:ClientSecret", "test-secret");
        // Hashing a password as slowly as a site does is for guessing, not for tests
        builder.UseSetting("Config:Passwords:WorkFactor", "4");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<IStartupFilter, TestAuthentication>();
            services.RemoveAll<Notes.Features.Auth.Locking.IUserLockStore>();
            services.AddSingleton<Notes.Features.Auth.Locking.IUserLockStore>(UserLocks);
            // The app's own permissions, with a way for a test to step in whenever they are asked (to pause an operation half way)
            services.RemoveAll<IEntryAccess>();
            services.AddSingleton<EntryAccess>();
            services.AddSingleton<IEntryAccess>(provider => new ObservedEntryAccess(provider.GetRequiredService<EntryAccess>(), this));

            // Nothing of a test belongs into the event log of the computer (which is also the only logger that throws once it is disposed)
            foreach (ServiceDescriptor eventLog in services.Where(service => service.ImplementationType == typeof(EventLogLoggerProvider)).ToList())
                _ = services.Remove(eventLog);

            // Hangfire's server would run the stale-uploads job by the real clock, whenever the hour is full
            foreach (ServiceDescriptor hangfireServer in services.Where(IsHangfireServer).ToList())
                _ = services.Remove(hangfireServer);
        });
    }

    private static bool IsHangfireServer(ServiceDescriptor descriptor)
        => descriptor.ServiceType == typeof(IHostedService)
           && (descriptor.ImplementationType ?? descriptor.ImplementationFactory?.Method.DeclaringType ?? descriptor.ImplementationInstance?.GetType())
           ?.Assembly.GetName().Name?.StartsWith("Hangfire", StringComparison.Ordinal) == true;

    /// <summary>Empties the data directory (also the temp files of uploads and transfers).</summary>
    public void ResetNotes()
    {
        foreach (string directory in Directory.EnumerateDirectories(NotesDir))
            TestDirectories.Delete(directory);
        foreach (string file in Directory.EnumerateFiles(NotesDir))
            File.Delete(file);
        ConfigsChangedOnDisk();
        MarkdownChangedOnDisk();
        PreferencesChangedOnDisk();
    }

    /// <summary>
    /// What a page would give a script of the user to send along with a POST or DELETE: the antiforgery cookie and the request token.
    /// Made directly by the app's antiforgery service, so that also users without any page they may open can be tested.
    /// </summary>
    public AntiforgeryTokens TokensFor(TestUser user)
    {
        using IServiceScope scope = Services.CreateScope();
        DefaultHttpContext context = new() { RequestServices = scope.ServiceProvider, User = user.ToPrincipal() };
        AntiforgeryTokenSet set = scope.ServiceProvider.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
        string cookieName = scope.ServiceProvider.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.Cookie.Name!;
        return new AntiforgeryTokens(cookieName, set.CookieToken!, set.HeaderName!, set.RequestToken!);
    }

    /// <summary>
    /// Stops the app before it is disposed. Otherwise it would be stopped twice at the same time, by the factory and by the end of its own
    /// Run(), and whichever is done first disposes the services while they still stop for the other.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        if (_lifetime is { } lifetime)
        {
            TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await using CancellationTokenRegistration registration = lifetime.ApplicationStopped.Register(stopped.SetResult);
            lifetime.StopApplication();
            await stopped.Task.WaitAsync(TimeSpan.FromMinutes(1));
        }
        await base.DisposeAsync();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try
        {
            TestDirectories.Delete(NotesDir);
            File.Delete(KillSwitchMarker);
            File.Delete(StorageOperationsOffMarker);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A file still open; it is in the temp folder anyway
        }
    }
}

public sealed record AntiforgeryTokens(string CookieName, string CookieToken, string HeaderName, string RequestToken)
{
    public string Cookie => $"{CookieName}={CookieToken}";
}
