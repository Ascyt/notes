using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Notes.Features.Auth;

public static class AppAccess
{
    /// <summary>
    /// The policy of what only admins may reach as a whole (the Hangfire dashboard). What is done with the entries is decided per entry, see
    /// <see cref="IEntryAccess"/>.
    /// </summary>
    public const string AdminPolicyName = "Admin";

    public const string AdminRole = "admin";
}

/// <summary>The claims of a session that the app uses. Keycloak sends them under these names (see keycloak/notes-realm.json).</summary>
public static class UserClaims
{
    /// <summary>The name the user logs in with.</summary>
    public const string UserName = "preferred_username";

    /// <summary>The id Keycloak gives the user, which never changes.</summary>
    public const string UserId = "sub";

    /// <summary>The user's email address. Not every user has one.</summary>
    public const string Email = "email";

    /// <summary>The names of the groups the user is in.</summary>
    public const string Groups = "groups";

    /// <summary>The realm roles the user has (also those they have through their groups).</summary>
    public const string Roles = "roles";

    public static string? IdOf(ClaimsPrincipal? user) => user?.FindFirst(UserId)?.Value;

    /// <summary>The name the user is shown by to others: the one they log in with (the id, if they have none).</summary>
    public static string? NameOf(ClaimsPrincipal? user) => user?.FindFirst(UserName)?.Value ?? IdOf(user);
}

/// <summary>
/// Answers every failed authorization with the same 404 the page gives for a missing path, so
/// nobody without access can tell which files and directories exist. Applies to all [Authorize] endpoints.
/// </summary>
public sealed class NotFoundAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Succeeded)
        {
            await next(context);
            return;
        }

        // No body: the error page (status code pages) fills it in, identically to a missing path
        context.Response.StatusCode = StatusCodes.Status404NotFound;
    }
}
