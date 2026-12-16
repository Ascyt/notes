using Notes.Features.Fragments;

namespace Notes.Features.RecentlyOpened;

public static class RecentlyOpenedServices
{
    /// <summary>What each user recently opened: kept (<see cref="TabSessions"/>), and told to the pages of the directories above it.</summary>
    public static IServiceCollection AddRecentlyOpened(this IServiceCollection services)
    {
        _ = services.AddSingleton<TabSessions>();
        _ = services.AddHostedService(provider => provider.GetRequiredService<TabSessions>());
        _ = services.AddSingleton<RecentlyOpenedEntries>();
        return services.AddHostedService<RecentlyOpenedLiveUpdates>().AddFragment<RecentlyOpenedFragment>();
    }
}
