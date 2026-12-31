using Microsoft.AspNetCore.HttpOverrides;
using Notes;
using Notes.Host;

// The site of the app as it is deployed (docs/administration/deployment.md): nothing but the app, with its defaults, behind a
// reverse proxy. How another site uses them is described in docs/library.md.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.AddNotes();

// The app is only reachable through the reverse proxy (the container publishes no port), so its forwarded headers can be trusted
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

WebApplication app = builder.Build();

// Getting the entries ready can take minutes, in which the app doesn't answer yet
StartingPage? startingPage = app.Configuration.GetValue("StartingPage", true)
    ? await StartingPage.ShowAsync(args, app.Services.GetRequiredService<Config>().Title)
    : null;

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    // The error page of the app, which says nothing about how the site is run (docs/development/principles.md, 4)
    app.UseExceptionHandler(app.NotesErrorPage());
    app.UseHsts();
}
app.UseHttpsRedirection();

app.UseNotes(onStartupStep: step => startingPage?.Show(step));

app.MapStaticAssets();
app.MapNotes();

if (startingPage is not null)
    await startingPage.DisposeAsync();
await app.RunAsync();
