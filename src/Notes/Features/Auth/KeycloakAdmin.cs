using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Notes.Features.Auth;

/// <summary>
/// The admin API of the Keycloak realm, as the service account of the app's own client (docs/administration/kill-switch.md#keycloak):
/// for the kill switch, which disables the realm, and for locking users, which gives and takes their role <see cref="Locking.LockedUsers.RoleName"/>.
/// </summary>
public sealed class KeycloakAdmin(Config config, IOptionsMonitor<OpenIdConnectOptions> oidcOptions)
{
    /// <summary>
    /// Sends a request to the admin API of the realm (<paramref name="path"/> after <c>…/admin/realms/{realm}</c>, "" for the realm itself).
    /// Throws <see cref="KeycloakAdminException"/> if no token of the service account can be had, saying why.
    /// </summary>
    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null,
        CancellationToken cancellation = default)
    {
        OpenIdConnectOptions options = oidcOptions.Get(OpenIdConnectDefaults.AuthenticationScheme);
        string accessToken = await TokenAsync(options, cancellation);

        using HttpRequestMessage request = new(method, AdminRealmUrl(config.Auth.MetadataAddress ?? config.Auth.Authority) + path)
        {
            Content = content
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await options.Backchannel.SendAsync(request, cancellation);
    }

    /// <summary>What to do about a realm that isn't set up for the app: the same for every problem with the service account.</summary>
    public const string SetUpHint = "Run keycloak/update-realm.sh (docs/administration/deployment.md#a-realm-that-was-imported-before)";

    // A token of the service account, by the client's own id and secret (client credentials)
    private async Task<string> TokenAsync(OpenIdConnectOptions options, CancellationToken cancellation)
    {
        OpenIdConnectConfiguration configuration = await options.ConfigurationManager!.GetConfigurationAsync(cancellation);
        using HttpRequestMessage tokenRequest = new(HttpMethod.Post, configuration.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = config.Auth.ClientId,
                ["client_secret"] = config.Auth.ClientSecret
            })
        };
        using HttpResponseMessage tokenResponse = await options.Backchannel.SendAsync(tokenRequest, cancellation);
        string body = await tokenResponse.Content.ReadAsStringAsync(cancellation);
        if (!tokenResponse.IsSuccessStatusCode)
        {
            // Keycloak says why (OAuth's error codes): the two that setting up the realm puts right are named
            string? error = null;
            try
            {
                using JsonDocument problem = JsonDocument.Parse(body);
                error = problem.RootElement.TryGetProperty("error", out JsonElement code) ? code.GetString() : null;
            }
            catch (JsonException)
            {
            }
            throw new KeycloakAdminException(error switch
            {
                "unauthorized_client" => $"The client {config.Auth.ClientId} has no service account in Keycloak (Service accounts roles is off). {SetUpHint}.",
                "invalid_client" => $"Keycloak refused the secret of the client {config.Auth.ClientId}: it isn't the one in Keycloak (NOTES_CLIENT_SECRET).",
                _ => $"Keycloak answered {(int)tokenResponse.StatusCode} ({error ?? "no reason"}) when asked for a token of the app's service account."
            });
        }

        using JsonDocument tokens = JsonDocument.Parse(body);
        return tokens.RootElement.TryGetProperty("access_token", out JsonElement token) && token.GetString() is { } accessToken
            ? accessToken
            : throw new KeycloakAdminException("Keycloak sent no access token for the app's service account.");
    }

    /// <summary>
    /// The admin API address of the realm, from an address within it (e.g. http://keycloak:8080/realms/notes/.well-known/openid-configuration).
    /// </summary>
    public static string AdminRealmUrl(string realmAddress)
    {
        const string realmsSegment = "/realms/";
        int realmsAt = realmAddress.IndexOf(realmsSegment, StringComparison.Ordinal);
        if (realmsAt < 0)
            throw new InvalidOperationException($"No realm in the address {realmAddress}");

        string server = realmAddress[..realmsAt];
        string realm = realmAddress[(realmsAt + realmsSegment.Length)..].Split('/')[0];
        return $"{server}/admin{realmsSegment}{realm}";
    }
}

/// <summary>The app's service account can't use Keycloak's admin API; the message says why, and what to do about it.</summary>
public sealed class KeycloakAdminException(string message) : Exception(message);
