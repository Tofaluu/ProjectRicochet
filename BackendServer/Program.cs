using BackendServer.Hubs;
using BackendServer.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SharedLogic;

if (args.Contains("--make-push-keys"))
{
    // A new key pair for notifications (see ReminderOptions): paste both lines into the server's db.env.
    (string publicKey, string privateKey) = WebPushSender.MakeKeys();
    Console.WriteLine($"Reminders__PushPublicKey={publicKey}\nReminders__PushPrivateKey={privateKey}");
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR(options => options.AddFilter<LimitFilter>());
builder.Services.Configure<LimitOptions>(builder.Configuration.GetSection("Limits"));
builder.Services.AddSingleton<ClientLimits>();
builder.Services.AddSingleton<LimitFilter>();
builder.Services.Configure<GameOptions>(builder.Configuration.GetSection("Game"));
builder.Services.Configure<DailyOptions>(builder.Configuration.GetSection("Daily"));
builder.Services.Configure<UsageOptions>(builder.Configuration.GetSection("Usage"));
builder.Services.Configure<AccountOptions>(builder.Configuration.GetSection("Accounts"));
builder.Services.Configure<RatingOptions>(builder.Configuration.GetSection("Rating"));
builder.Services.Configure<ReminderOptions>(builder.Configuration.GetSection("Reminders"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LobbyManager>();

// Daily puzzle results live in PostgreSQL (connection string "Daily", from the server's environment, never the
// repo). Without one (local runs) they're kept in memory and lost on restart.
string? dailyDatabase = builder.Configuration.GetConnectionString("Daily");
if (!string.IsNullOrWhiteSpace(dailyDatabase))
{
    builder.Services.AddDbContextFactory<DailyDbContext>(options => options.UseNpgsql(dailyDatabase));
    builder.Services.AddSingleton<IDailyStore, EfDailyStore>();
    builder.Services.AddSingleton<IUsageStore, EfUsageStore>();
    builder.Services.AddSingleton<IAccountStore, EfAccountStore>();
    builder.Services.AddSingleton<IRatingStore, EfRatingStore>();
    builder.Services.AddSingleton<IMiniStore, EfMiniStore>();
    builder.Services.AddSingleton<IReminderStore, EfReminderStore>();
    builder.Services.AddSingleton<IFeedbackStore, EfFeedbackStore>();
}
else
{
    builder.Services.AddSingleton<IDailyStore, InMemoryDailyStore>();
    builder.Services.AddSingleton<IUsageStore, InMemoryUsageStore>();
    builder.Services.AddSingleton<IAccountStore, InMemoryAccountStore>();
    builder.Services.AddSingleton<IRatingStore, InMemoryRatingStore>();
    builder.Services.AddSingleton<IMiniStore, InMemoryMiniStore>();
    builder.Services.AddSingleton<IReminderStore, InMemoryReminderStore>();
    builder.Services.AddSingleton<IFeedbackStore, InMemoryFeedbackStore>();
}
builder.Services.AddSingleton<IGuestStore>(services => services.GetRequiredService<IRatingStore>());
builder.Services.AddSingleton<IGuestStore>(services => services.GetRequiredService<IMiniStore>());
builder.Services.AddSingleton<IGuestStore>(services => services.GetRequiredService<IReminderStore>());
builder.Services.AddSingleton<IGuestStore>(services => services.GetRequiredService<IFeedbackStore>());
builder.Services.AddSingleton<UsageService>();
builder.Services.AddSingleton<FeedbackService>();
builder.Services.AddSingleton<DailyService>();
builder.Services.AddSingleton<MiniService>();
builder.Services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();
builder.Services.AddHttpClient(nameof(AccountMail), client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHttpClient(nameof(PasswordBreachCheck), client =>
{
    client.BaseAddress = new Uri("https://api.pwnedpasswords.com/");
    client.Timeout = TimeSpan.FromSeconds(3);
    client.MaxResponseContentBufferSize = 128 * 1024;
}).RemoveAllLoggers();
builder.Services.AddSingleton<IPasswordBreachCheck>(services =>
    new PasswordBreachCheck(services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(PasswordBreachCheck))));
builder.Services.AddSingleton<AccountMail>();
builder.Services.AddSingleton<IAccountMail>(services => services.GetRequiredService<AccountMail>());
builder.Services.AddHostedService(services => services.GetRequiredService<AccountMail>());
builder.Services.AddSingleton<AccountService>();
builder.Services.AddSingleton<MoveService>();
builder.Services.AddHostedService<DailyPrepareService>();
builder.Services.AddSingleton<RatedBoardPool>();
builder.Services.AddHostedService(services => services.GetRequiredService<RatedBoardPool>());
builder.Services.AddSingleton<RatingService>();
builder.Services.AddSingleton<PuzzleStats>();
// Its request lines hold players' push addresses, which are private: no logs.
builder.Services.AddHttpClient(nameof(WebPushSender), client => client.Timeout = TimeSpan.FromSeconds(10)).RemoveAllLoggers();
builder.Services.AddSingleton<IPushSender, WebPushSender>();
builder.Services.AddSingleton<IReminderMail>(services => services.GetRequiredService<AccountMail>());
builder.Services.AddSingleton<ReminderService>();
builder.Services.AddHostedService<ReminderSender>();

// Only browser clients (e.g. a future WebGL build) need CORS; the Unity desktop client doesn't.
// Wide open for local development only.
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .AllowAnyHeader()
        .AllowAnyMethod()
        .SetIsOriginAllowed(_ => true)
        .AllowCredentials()));
}

var app = builder.Build();

if (!string.IsNullOrWhiteSpace(dailyDatabase))
{
    // Bring the database's tables up to date (EF Core migrations in BackendServer/Migrations).
    await using DailyDbContext db = await app.Services.GetRequiredService<IDbContextFactory<DailyDbContext>>().CreateDbContextAsync();
    await db.Database.MigrateAsync();
}
else
{
    app.Logger.LogWarning("No \"Daily\" connection string: daily puzzle results are kept in memory only");
}

if (app.Environment.IsDevelopment())
    app.UseCors();

app.MapHub<GameHub>(HubMethods.HubPath);
app.MapGet("/", () => "The game server is running!");

// Usage tracking (Services/Usage): the game reports events; the stats page needs the key from the server's environment.
app.MapPost("/api/events", async (UsageEventRequest request, UsageService usage, ClientLimits limits, HttpContext http) =>
    UnderLimits(limits, http, request.GuestId) && await usage.RecordAsync(request) ? Results.NoContent() : Results.BadRequest());
app.MapPost("/api/online", async (OnlinePingRequest request, UsageService usage, ClientLimits limits, HttpContext http) =>
    UnderLimits(limits, http, request.GuestId) && await usage.PingAsync(request) ? Results.NoContent() : Results.BadRequest());
app.MapGet("/api/stats", async (string? key, UsageService usage, FeedbackService feedback, DailyService daily, PuzzleStats puzzles) =>
{
    if (!usage.StatsKeyMatches(key))
        return Results.NotFound();
    UsageSummary summary = await usage.SummaryAsync();
    IReadOnlyDictionary<string, string> names = await daily.ListedNamesAsync(summary.Visits.Select(v => v.GuestId));
    return Results.Content(UsagePage.Render(summary, await feedback.LatestAsync(), names: names, puzzles: await puzzles.SummaryAsync(summary.Days.Count),
        blocked: await daily.BlockedNamesAsync(), key: key), "text/html");
});
// The page's own form: takes a name off the leaderboards for good, or allows it again.
app.MapPost("/api/stats/names", async (HttpRequest request, UsageService usage, DailyService daily) =>
{
    if (!request.HasFormContentType)
        return Results.NotFound();
    IFormCollection form = await request.ReadFormAsync();
    string? key = form["key"];
    if (!usage.StatsKeyMatches(key))
        return Results.NotFound();
    if (form.ContainsKey("allow"))
        await daily.AllowNameAsync(form["allow"].ToString());
    else
        await daily.BlockNameAsync(form["block"].ToString());
    return Results.Redirect("/api/stats?key=" + Uri.EscapeDataString(key!) + "#names");
});
app.MapPost("/api/feedback", async (FeedbackRequest request, FeedbackService feedback, ClientLimits limits, HttpContext http) =>
    !limits.Feedback(limits.NetworkOf(http)) ? Results.StatusCode(StatusCodes.Status429TooManyRequests) : await feedback.SendAsync(request) switch
{
    FeedbackOutcome.Saved => Results.NoContent(),
    FeedbackOutcome.TooMany => Results.StatusCode(StatusCodes.Status429TooManyRequests),
    _ => Results.BadRequest(),
});

// Moving to the game's new address (move.html and carry.js in the web page's files).
app.MapPost("/api/move", (MoveRequest request, MoveService moves, ClientLimits limits, HttpContext http) =>
    limits.Event(limits.NetworkOf(http)) && moves.Leave(request) is { } code ? Results.Json(new { code }) : Results.BadRequest())
    .WithMetadata(new RequestSizeLimitAttribute(2 * MoveService.MaxLength));
app.MapPost("/api/move/take", async (MoveTakeRequest request, MoveService moves, ClientLimits limits, HttpContext http) =>
    limits.Event(limits.NetworkOf(http)) && await moves.TakeAsync(request) is { } result ? Results.Json(result) : Results.NotFound())
    .WithMetadata(new RequestSizeLimitAttribute(2 * MoveService.MaxLength));

// The "stop" link in reminder emails. Opening it only asks (mail scanners open links too); the button, and mail apps' own
// unsubscribe button, post.
app.MapGet("/api/reminders/stop", (string? token) => Results.Content(ReminderPage.Ask(token), "text/html"));
app.MapPost("/api/reminders/stop", async (string? token, ReminderService reminders) =>
    Results.Content(ReminderPage.Done(await reminders.StopAsync(token)), "text/html"));

app.Run();

static bool UnderLimits(ClientLimits limits, HttpContext http, string? guestId)
{
    string network = limits.NetworkOf(http);
    return limits.Event(network) && limits.Guest(network, guestId);
}
