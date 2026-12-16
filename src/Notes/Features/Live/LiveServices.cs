using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Addresses;
using Notes.Features.Components.Assets;
using Notes.Features.KillSwitch;

using Notes.Features.Fragments;

namespace Notes.Features.Live;

public static class LiveServices
{
    /// <summary>The live connections of the pages (<see cref="LiveHub"/>), which the features send through (<see cref="LiveConnections"/>).</summary>
    public static IServiceCollection AddLive(this IServiceCollection services)
    {
        // (Errors that reach the page say nothing of the server: SignalR's detailed errors stay off)
        _ = services.AddSignalR();
        // A page's change of a file it edits live may be all of a text pasted in: up to the longest text, with room for JSON's escapes
        _ = services.AddOptions<HubOptions>().Configure<Config>((options, config)
            => options.MaximumReceiveMessageSize = 2L * config.Limits.MaxTextBytes + 64 * 1024);
        _ = services.AddSingleton<LiveConnections>();
        // The list of open tabs, and closing one
        services.TryAddSingleton<Tabs.OpenTabsTexts>();
        _ = services.AddSingleton<Tabs.OpenTabs>();
        _ = services.AddHostedService(provider => provider.GetRequiredService<Tabs.OpenTabs>());
        _ = services.AddSingleton<Tabs.OpenTabsForPages>();
        _ = services.AddHostedService<Tabs.OpenTabsLiveUpdates>();
        _ = services.AddHostedService<Tabs.EntryViewersLiveUpdates>();
        return services.AddComponentStyles(Tabs._OpenTabs.Styles).AddFragment<Tabs.OpenTabsDialog>();
    }

    /// <summary>
    /// The address the pages connect to (<c>/_/Live</c>, at the address of the app's pages), for logged-in users only: everyone else gets the
    /// usual 404. Over a WebSocket where the browser and whatever is in between allow one, otherwise over SignalR's fallbacks (server-sent
    /// events, long polling).
    /// </summary>
    public static WebApplication MapLive(this WebApplication app)
    {
        string address = app.Services.GetRequiredService<AppAddresses>().Of(LiveHub.AddressName);
        _ = app.MapHub<LiveHub>(address)
            .RequireAuthorization()
            .WithMetadata(AppEndpoint.Instance);

        // Once the site is shut down, no page is told anything more (and connecting again is refused like every other request)
        LiveConnections connections = app.Services.GetRequiredService<LiveConnections>();
        app.Services.GetRequiredService<KillSwitchService>().Engaged += connections.CloseAll;
        return app;
    }
}
