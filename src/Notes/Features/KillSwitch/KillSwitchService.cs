using System.Net.Http.Json;
using System.Text.Encodings.Web;
using Notes.Features.Auth;

namespace Notes.Features.KillSwitch;

/// <summary>
/// Shuts the app down when an admin pulls the kill switch: the app answers every request of its own with a "shut down" page from then on, also
/// after a
/// restart, and the Keycloak realm is disabled so that nobody can log in or renew a session. Keycloak itself keeps running, so that the realm
/// can be enabled again from its admin console. See docs/administration/kill-switch.md for how to bring the site back.
/// </summary>
/// <remarks>
/// The process keeps running: Docker would only start it again. The app can't stop the containers either, as that would need the Docker
/// socket, which is control over the whole host. The marker file is what keeps the site down across restarts.
/// </remarks>
public sealed class KillSwitchService
{
    private readonly Config _config;
    private readonly KeycloakAdmin _keycloak;
    private readonly TimeProvider _time;
    private readonly ILogger<KillSwitchService> _logger;
    private volatile bool _isEngaged;

    public KillSwitchService(Config config, IWebHostEnvironment environment, KeycloakAdmin keycloak,
        TimeProvider time, ILogger<KillSwitchService> logger)
    {
        _config = config;
        _keycloak = keycloak;
        _time = time;
        _logger = logger;
        // Next to the data protection keys, as that is the volume of the app's own state (the keys are only read from *.xml files)
        MarkerPath = config.KillSwitchMarker ?? Path.Combine(config.KeysDir ?? environment.ContentRootPath, "killed");
        _isEngaged = File.Exists(MarkerPath);
        if (_isEngaged)
            _logger.LogWarning("The kill switch was pulled ({marker} exists), so the site only answers that it is shut down", MarkerPath);
    }

    /// <summary>The file whose existence keeps the site shut down. Deleting it (and restarting the app) brings the site back.</summary>
    public string MarkerPath { get; }

    public bool IsEngaged => _isEngaged;

    /// <summary>The kill switch was pulled: what stays open beyond a request (the live connections of the pages) is closed.</summary>
    public event Action? Engaged;

    /// <summary>
    /// Shuts the site down. Never fails: whatever can't be done is only logged (nothing of it reaches the browser), and the site is shut down
    /// regardless.
    /// </summary>
    public async Task EngageAsync(string adminName)
    {
        _isEngaged = true;
        _logger.LogWarning("The kill switch was pulled by {admin}", adminName);
        try
        {
            Engaged?.Invoke();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not close what stays open beyond a request");
        }

        try
        {
            await File.WriteAllTextAsync(MarkerPath, $"Shut down by {adminName} at {_time.GetUtcNow():o}\n");
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not write {marker}, so the site will be back up after a restart. Stop the container", MarkerPath);
        }

        try
        {
            await DisableRealmAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not disable the Keycloak realm. Disable it in the admin console");
        }
    }

    /// <summary>Through the admin API of Keycloak, as the service account of the app's own client (it has the realm's manage-realm role).</summary>
    private async Task DisableRealmAsync()
    {
        HttpResponseMessage response;
        try
        {
            response = await _keycloak.SendAsync(HttpMethod.Put, "", JsonContent.Create(new { enabled = false }));
        }
        catch (KeycloakAdminException e)
        {
            _logger.LogError("{problem} So the realm is not disabled: disable it in the admin console", e.Message);
            return;
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Keycloak answered {status} when asked to disable the realm (the service account needs manage-realm). {hint}",
                    (int)response.StatusCode, KeycloakAdmin.SetUpHint);
                return;
            }
        }

        _logger.LogWarning("The Keycloak realm is disabled");
    }

    /// <summary>
    /// The page shown instead of anything else once the site is shut down. Self-contained, as nothing else of the app is served anymore, and
    /// vague on purpose: why the site is down is nobody's business but the admins'.
    /// </summary>
    public static string ShutdownPage(KillSwitchTexts texts) => $$"""
           <!DOCTYPE html>
           <html lang="en">
           <head>
               <meta charset="utf-8"/>
               <meta name="viewport" content="width=device-width, initial-scale=1.0"/>
               <title>{{HtmlEncoder.Default.Encode(texts.ShutDownTitle)}}</title>
               <style>
                   body { font-family: system-ui,
                       sans-serif; max-width: 36rem; margin: 4rem auto; padding: 0 1rem; color: #212529; background: #fff; }
                   @media (prefers-color-scheme: dark) { body { color: #dee2e6; background: #212529; } }
               </style>
           </head>
           <body>
               <h1>{{HtmlEncoder.Default.Encode(texts.ShutDownTitle)}}</h1>
               <p>{{HtmlEncoder.Default.Encode(texts.ShutDownMessage)}}</p>
           </body>
           </html>
           """;
}

public static class KillSwitchExtensions
{
    /// <summary>
    /// Answers every request it gets with the shutdown page once the kill switch was pulled. Goes before everything else of the app, and only
    /// gets the app's own requests (<see cref="Addresses.AppRequests"/>): the site's own pages stay up.
    /// </summary>
    public static IApplicationBuilder UseKillSwitch(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            if (!context.RequestServices.GetRequiredService<KillSwitchService>().IsEngaged)
            {
                await next(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsync(KillSwitchService.ShutdownPage(context.RequestServices.GetRequiredService<KillSwitchTexts>()));
        });
}
