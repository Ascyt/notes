using System.Net;

namespace Notes.Host;

/// <summary>
/// Answers in place of the app while that gets ready (docs/administration/deployment.md, While the app starts): a server of its own, at the same
/// addresses, that only knows one page. The page says what is being done, and loads what was asked for once the app is there.
/// </summary>
public sealed class StartingPage : IAsyncDisposable
{
    private readonly WebApplication _server;
    private readonly string _title;
    private volatile string _step = "";

    private StartingPage(WebApplication server, string title)
    {
        _server = server;
        _title = title;
        _server.Run(AnswerAsync);
    }

    /// <param name="args">The arguments of the app, which may say where it listens.</param>
    public static async Task<StartingPage> ShowAsync(string[] args, string title)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        // (Its log would look like that of the app)
        _ = builder.Logging.ClearProviders();
        _ = builder.Services.AddSingleton<IHostLifetime, WithoutSignals>();
        _ = builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(2));
        StartingPage page = new(builder.Build(), title);
        await page._server.StartAsync();
        return page;
    }

    /// <summary>The addresses it answers at.</summary>
    public IEnumerable<string> Addresses => _server.Urls;

    /// <summary>What is being done from now on.</summary>
    public void Show(string step) => _step = step;

    /// <summary>Lets go of the addresses, so that the app can listen on them.</summary>
    public async ValueTask DisposeAsync()
    {
        await _server.StopAsync();
        await _server.DisposeAsync();
    }

    private Task AnswerAsync(HttpContext context)
    {
        HttpResponse response = context.Response;
        response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        response.Headers.RetryAfter = "5";
        response.Headers.CacheControl = "no-store";
        // (The app answers 503 too once it is shut down by the kill switch, so the page must be able to tell the two apart)
        response.Headers["X-Starting"] = "1";
        // (A script, also that of the page itself, gets only the step)
        if (!HttpMethods.IsGet(context.Request.Method) || !context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            response.ContentType = "text/plain; charset=utf-8";
            return response.WriteAsync(_step);
        }
        response.ContentType = "text/html; charset=utf-8";
        response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'self'";
        return response.WriteAsync(Html(WebUtility.HtmlEncode(_title), WebUtility.HtmlEncode(_step)));
    }

    // Everything is in the page, as nothing else is answered yet. It asks for the start of the site rather than for its own address, which may be
    // a download; while neither server listens, for a moment, it goes on asking.
    private static string Html(string title, string step) => $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{title}} is starting…</title>
            <noscript><meta http-equiv="refresh" content="5"></noscript>
            <style>
                :root { color-scheme: light dark; }
                body { font-family: system-ui, sans-serif; display: grid; place-content: center; min-height: 90vh; margin: 1rem; text-align: center; }
                h1 { font-size: 1.5rem; font-weight: 500; margin: 0 0 .5rem; }
                p { margin: 0; opacity: .7; }
                p::first-letter { text-transform: uppercase; }
            </style>
        </head>
        <body>
            <main>
                <h1>{{title}} is starting…</h1>
                <p id="step" aria-live="polite">{{step}}</p>
            </main>
            <script>
                async function look() {
                    try {
                        const answer = await fetch('/', { headers: { Accept: 'text/plain' }, cache: 'no-store', redirect: 'manual' });
                        if (answer.headers.has('X-Starting'))
                            document.getElementById('step').textContent = await answer.text();
                        else if (![502, 504].includes(answer.status) && answer.status < 520) // (those are of a proxy that reaches no server)
                            return location.reload();
                    } catch { }
                    setTimeout(look, 2000);
                }
                setTimeout(look, 2000);
            </script>
        </body>
        </html>
        """;

    /// <summary>Leaves stopping the process to what stops it without this server, which would only stop itself.</summary>
    private sealed class WithoutSignals : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
