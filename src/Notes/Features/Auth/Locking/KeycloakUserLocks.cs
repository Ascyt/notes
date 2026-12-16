using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Notes.Features.Auth.Locking;

/// <summary>
/// Keeps the locked users in Keycloak: they are the users with the realm role <see cref="LockedUsers.RoleName"/>, given to them directly (not
/// through a group). The role is made the first time someone is locked, if the realm doesn't have it yet. Needs the service account's
/// <c>manage-users</c>, <c>view-users</c> and <c>manage-realm</c> (docs/administration/locked-users.md#keycloak).
/// </summary>
/// <remarks>
/// The users are read every minute: a problem with Keycloak is logged as an error the first time, and again only once it is a different one
/// (or after it was gone), not every minute.
/// </remarks>
public sealed class KeycloakUserLocks(KeycloakAdmin keycloak, ILogger<KeycloakUserLocks> logger) : IUserLockStore
{
    // How many users one request lists
    private const int PageSize = 500;

    private static readonly string RolePath = "/roles/" + Uri.EscapeDataString(LockedUsers.RoleName);

    // The problem the last reading had, if any
    private string? _readProblem;

    public async Task<IReadOnlySet<string>?> LoadAsync(CancellationToken cancellation)
    {
        try
        {
            HashSet<string> locked = [];
            for (int first = 0; ; first += PageSize)
            {
                using HttpResponseMessage response = await keycloak.SendAsync(HttpMethod.Get,
                    $"{RolePath}/users?first={first}&max={PageSize}&briefRepresentation=true", cancellation: cancellation);
                // No such role yet: nobody was ever locked
                if (response.StatusCode == HttpStatusCode.NotFound)
                    return Read(locked);
                if (!response.IsSuccessStatusCode)
                    return ReadFailed(ProblemOf(response, "read who has the role " + LockedUsers.RoleName, "view-users"));

                using JsonDocument users = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
                int count = 0;
                foreach (JsonElement user in users.RootElement.EnumerateArray())
                {
                    count++;
                    if (user.TryGetProperty("id", out JsonElement id) && id.GetString() is { } userId)
                        _ = locked.Add(userId);
                }
                if (count < PageSize)
                    return Read(locked);
            }
        }
        catch (KeycloakAdminException e)
        {
            return ReadFailed(e.Message);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or JsonException or InvalidOperationException
            && !cancellation.IsCancellationRequested)
        {
            return ReadFailed($"Could not ask Keycloak who is locked: {e.Message}");
        }
    }

    private IReadOnlySet<string> Read(HashSet<string> locked)
    {
        if (_readProblem is not null)
            logger.LogInformation("Keycloak tells who is locked again");
        _readProblem = null;
        return locked;
    }

    private IReadOnlySet<string>? ReadFailed(string problem)
    {
        if (problem != _readProblem)
            logger.LogError("{problem} Locking users only holds until the app restarts meanwhile", problem);
        else
            logger.LogDebug("{problem}", problem);
        _readProblem = problem;
        return null;
    }

    public async Task<bool> SetAsync(string userId, bool locked, CancellationToken cancellation)
    {
        string change = locked ? "lock" : "unlock";
        try
        {
            if (await RoleAsync(cancellation) is not { } role)
                return false;
            using HttpResponseMessage response = await keycloak.SendAsync(locked ? HttpMethod.Post : HttpMethod.Delete,
                $"/users/{Uri.EscapeDataString(userId)}/role-mappings/realm", JsonContent.Create(new[] { role }), cancellation);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("{problem}", ProblemOf(response, change + " a user", "manage-users"));
                return false;
            }
            return true;
        }
        catch (KeycloakAdminException e)
        {
            logger.LogError("{problem} So the user's {change} only holds until the app restarts", e.Message, change);
            return false;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or JsonException or InvalidOperationException
            && !cancellation.IsCancellationRequested)
        {
            logger.LogError(e, "Could not {change} a user in Keycloak", change);
            return false;
        }
    }

    // The role as Keycloak describes it (its id and name, which a role mapping names), made first if the realm doesn't have it
    private async Task<JsonElement?> RoleAsync(CancellationToken cancellation)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using HttpResponseMessage response = await keycloak.SendAsync(HttpMethod.Get, RolePath, cancellation: cancellation);
            if (response.IsSuccessStatusCode)
            {
                using JsonDocument role = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
                return role.RootElement.Clone();
            }
            if (response.StatusCode != HttpStatusCode.NotFound || attempt > 0)
            {
                logger.LogError("{problem}", ProblemOf(response, "find the role " + LockedUsers.RoleName, "manage-realm"));
                return null;
            }

            using HttpResponseMessage created = await keycloak.SendAsync(HttpMethod.Post, "/roles",
                JsonContent.Create(new { name = LockedUsers.RoleName, description = LockedUsers.RoleDescription }), cancellation);
            // (Conflict: made meanwhile, which is as good)
            if (!created.IsSuccessStatusCode && created.StatusCode != HttpStatusCode.Conflict)
            {
                logger.LogError("{problem}", ProblemOf(created, "make the role " + LockedUsers.RoleName, "manage-realm"));
                return null;
            }
            logger.LogInformation("Made the realm role {role} for locked users", LockedUsers.RoleName);
        }
        return null;
    }

    // What went wrong, and for a refusal which role of realm-management the service account lacks
    private static string ProblemOf(HttpResponseMessage response, string what, string role)
        => response.StatusCode == HttpStatusCode.Forbidden
            ? $"The app's service account may not {what} in Keycloak: it needs realm-management's {role}. {KeycloakAdmin.SetUpHint}."
            : $"Keycloak answered {(int)response.StatusCode} when the app tried to {what}.";
}
