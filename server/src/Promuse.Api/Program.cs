using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Promuse.Api.Auth;
using Promuse.Api.Infrastructure;
using System.Text.Json.Serialization;
using Promuse.Api.Economy;
using Promuse.Api.Events;
using Promuse.Api.Gacha;
using Promuse.Api.Leaderboards;
using Promuse.Api.LiveOps;
using Promuse.Api.Missions;
using Promuse.Api.Players;
using Promuse.Api.Runs;
using Promuse.Api.Stories;
using Promuse.Api.Mailbox;
using Promuse.Api.Notices;
using Promuse.Api.SignIn;
using Promuse.Api.Campaign;
using Promuse.Api.Characters;
using Promuse.Api.Content;
using Promuse.Api.Manufacture;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using Promuse.Persistence;

// 必须显式传 / WriteAsJsonAsync sets Content-Type itself and overwrites
// anything already on the response, so the media type has to be passed to it
// rather than assigned beforehand - and it is the FOURTH parameter, after
// JsonSerializerOptions. Without this every error left as
// application/json while the contract promises problem+json - which an
// integration test caught, and a reader of this file would not have.
const string ProblemJson = "application/problem+json";

var builder = WebApplication.CreateBuilder(args);

// The connection string is configuration, never a literal. Locally it comes
// from appsettings.Development.json; anywhere else from the environment, which
// is why there is no fallback here - a missing one should stop the process at
// startup rather than surface later as a confusing connection error.
var connectionString = builder.Configuration.GetConnectionString("Promuse")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:Promuse is not configured. For local development, copy " +
        "server/env.example to server/.env, start the database with " +
        "`docker compose -f server/docker-compose.yml up -d`, and check " +
        "appsettings.Development.json.");

builder.Services.AddDbContext<PromuseDbContext>(options =>
    options.UseNpgsql(connectionString)
           // Postgres is case-folding and snake_case by convention, so the
           // schema reads the same from psql as it does from here.
           .UseSnakeCaseNamingConvention());

// 启动就验证 / Validated at startup rather than on first use. A missing or
// too-short signing key is a security hole, and one that only appears the first
// time someone signs in is a hole that ships.
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

// 枚举用字符串 / Enums cross the wire as their names. An ordinal silently
// remaps every stored and in-flight value when someone reorders an enum, and a
// contract that says `"tab": 0` is a contract nobody can read. Configured once
// here; the idempotency filter reads these same options so a replayed response
// is byte-identical to the original.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddOptions<MissionOptions>()
    .Bind(builder.Configuration.GetSection(MissionOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddOptions<StaminaOptions>()
    .Bind(builder.Configuration.GetSection(StaminaOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

// 只有开发环境能加速 / A Manufacture that runs faster than real time is for trying the screens
// locally. Anywhere else it would hand out the economy many times over, so the server refuses to
// start rather than run that way.
builder.Services.AddOptions<ManufactureOptions>()
    .Bind(builder.Configuration.GetSection(ManufactureOptions.SectionName))
    .ValidateDataAnnotations()
    .Validate(o => ManufactureOptions.Allows(o.TimeScale, builder.Environment.IsDevelopment()),
        "Manufacture:TimeScale runs the stations faster than real time, which only a Development server may do.")
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PromuseMetrics>();

// 指标送出去 / Metrics leave the process only when there is somewhere to send them. The deploy
// sets OTEL_EXPORTER_OTLP_ENDPOINT - the collector - and the exporter reads it and the rest of the
// standard OTEL_* variables (protocol, OTEL_RESOURCE_ATTRIBUTES for the environment) itself.
// Development and the tests set nothing and run exactly as before; PromuseMetrics still counts,
// with no one listening.
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService("promuse-api"))
        .WithMetrics(metrics => metrics
            // The game's own: sign-ins, runs and their verdicts, headhunting, the shop.
            .AddMeter(PromuseMetrics.MeterName)

            // 框架自带 / Published by the framework and libraries themselves, so no
            // instrumentation package is needed: requests and their duration by route and
            // status, connections, the rate limiter, outgoing HTTP, the GC and thread pool, and
            // the database connection pool.
            .AddMeter(
                "Microsoft.AspNetCore.Hosting",
                "Microsoft.AspNetCore.Server.Kestrel",
                "Microsoft.AspNetCore.Routing",
                "Microsoft.AspNetCore.Diagnostics",
                "Microsoft.AspNetCore.RateLimiting",
                "System.Net.Http",
                "System.Runtime",
                "Npgsql")
            .AddOtlpExporter());
}
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<PlayerService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<SignatureModerationService>();
builder.Services.AddScoped<SignatureReportService>();
builder.Services.AddScoped<FlaggedRunService>();
builder.Services.AddScoped<CharacterService>();
builder.Services.AddScoped<EconomyService>();
builder.Services.AddScoped<RunService>();
builder.Services.AddScoped<Inventory>();
builder.Services.AddScoped<MissionService>();
builder.Services.AddSingleton<MissionPeriod>();
builder.Services.AddScoped<LeaderboardService>();
builder.Services.AddScoped<GachaService>();
builder.Services.AddSingleton<IGachaDice, SecureGachaDice>();
builder.Services.AddSingleton<RemoteConfigStore>();
builder.Services.AddScoped<RemoteConfigService>();
builder.Services.AddScoped<EventProgress>();
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<EventAdminService>();
builder.Services.AddScoped<StoryPatchService>();
builder.Services.AddScoped<MailService>();
builder.Services.AddScoped<NoticeService>();
builder.Services.AddScoped<SignInService>();
builder.Services.AddScoped<CampaignService>();
builder.Services.AddScoped<ManufactureService>();

// 首通的听众 / The campaign pays and guards what its listeners pay on a first clear. The same
// scoped instance answers as BlueprintGrants, for the backfill, and as a listener.
builder.Services.AddScoped<BlueprintGrants>();
builder.Services.AddScoped<ICampaignClearListener>(sp => sp.GetRequiredService<BlueprintGrants>());
builder.Services.AddScoped<PlayerLevels>();
builder.Services.AddOptions<NoticeOptions>().Bind(builder.Configuration.GetSection(NoticeOptions.SectionName));

// 下载内容 / Content releases: the files a device downloads instead of finding them in its APK.
builder.Services.AddOptions<ContentOptions>().Bind(builder.Configuration.GetSection(ContentOptions.SectionName));
builder.Services.AddSingleton<ContentStore>();
builder.Services.AddScoped<ContentService>();
builder.Services.AddHostedService<ContentStartupCheck>();

// 过期的幂等记录 / Idempotency records past their 24 hours, deleted every hour. The filter already
// ignores an expired one; this keeps the table from holding every key ever sent. Not run by
// `--migrate`, which exits before the host starts.
builder.Services.AddHostedService<IdempotencySweep>();

builder.Services.AddOptions<GameDataOptions>()
    .Bind(builder.Configuration.GetSection(GameDataOptions.SectionName));

// 规则和谱面 / The ruleset and charts a result is checked against. Resolved once right after
// Build below, so a file that does not load stops the server before it takes a request.
builder.Services.AddSingleton(sp =>
{
    string? configured = sp.GetRequiredService<IOptions<GameDataOptions>>().Value.Root;
    string root = string.IsNullOrWhiteSpace(configured)
        ? Path.Combine(AppContext.BaseDirectory, "gamedata")
        : configured;

    return GameData.Load(root, sp.GetRequiredService<ILoggerFactory>().CreateLogger<GameData>());
});

var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException($"Configuration section '{JwtOptions.SectionName}' is missing.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Keeps `sub` as `sub`. Left on, the handler rewrites it to a long
        // ClaimTypes URI and every lookup has to know that happened.
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),

            // The default is five minutes, which would let an expired token keep
            // working for five more. Access tokens here are fifteen minutes, so
            // that default is a third of their whole lifetime.
            ClockSkew = TimeSpan.FromSeconds(30),
        };

        options.Events = new JwtBearerEvents
        {
            // Without this the framework answers 401 with an empty body, and a
            // client that parses one error shape everywhere would find nothing
            // to parse.
            OnChallenge = async context =>
            {
                context.HandleResponse();

                context.Response.StatusCode = 401;
                await context.Response.WriteAsJsonAsync(
                    ApiProblems.Unauthorized(), options: null, contentType: ProblemJson);
            },
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    // 可配置是故意的 / Configurable because the right number is an operational
    // decision, not a compile-time one - and because the integration tests raise
    // it to run a hundred requests without tripping a limiter they are not
    // testing.
    int permitPerMinute = builder.Configuration.GetValue("RateLimit:AuthPermitPerMinute", 20);

    options.AddPolicy(RateLimitPolicies.Auth, http =>
        RateLimitPartition.GetFixedWindowLimiter(
            // Per caller, not global: one abusive address must not be able to
            // lock every player out of signing in. Deployed behind the reverse
            // proxy, ASPNETCORE_FORWARDEDHEADERS_ENABLED makes this the client's
            // address from X-Forwarded-For rather than the proxy's own
            // (ForwardedHeadersTests).
            partitionKey: http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));

    int contentPerMinute = builder.Configuration.GetValue("RateLimit:ContentPermitPerMinute", 600);

    options.AddPolicy(RateLimitPolicies.Content, http =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = contentPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));

    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.StatusCode = 429;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)retryAfter.TotalSeconds).ToString();
        }

        await context.HttpContext.Response.WriteAsJsonAsync(
            ApiProblems.RateLimited(), options: null, contentType: ProblemJson, cancellationToken: ct);
    };
});

builder.Services.AddHealthChecks()
    // Tagged so the two endpoints below can select different sets. A liveness
    // probe that also checks the database is a restart loop waiting to happen:
    // the database going away restarts every instance, which fixes nothing and
    // removes the capacity that would have served cached reads.
    .AddDbContextCheck<PromuseDbContext>("database", tags: ["ready"]);

var app = builder.Build();

// 部署时迁移 / `--migrate`: bring the database up to this build's schema and exit. A deploy runs
// it once, before the new version takes traffic - the API itself never migrates as it starts,
// because two instances starting together would both try to alter the same tables. Needs only
// the connection string: nothing below runs, so neither the signing key nor the game data does.
if (args.Contains("--migrate"))
{
    using IServiceScope scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PromuseDbContext>();

    List<string> pending = [.. await db.Database.GetPendingMigrationsAsync()];
    app.Logger.LogInformation("Applying {Count} migration(s): {Migrations}",
        pending.Count, pending.Count == 0 ? "none" : string.Join(", ", pending));

    await db.Database.MigrateAsync();

    app.Logger.LogInformation("The database is at {Migration}.",
        (await db.Database.GetAppliedMigrationsAsync()).LastOrDefault() ?? "no migration");
    return;
}

// 现在就读 / Now, not on the first submitted run: an unreadable ruleset or chart is a reason not
// to start at all.
app.Services.GetRequiredService<GameData>();

// 指标从零开始 / The counters' fixed series reported at zero once the host - and with it the exporter -
// has started, before the first request (PromuseMetrics.StartAtZero).
app.Lifetime.ApplicationStarted.Register(app.Services.GetRequiredService<PromuseMetrics>().StartAtZero);

// 所有失败一个形状 / Every failure leaves as the same problem+json shape,
// including the ones nobody planned for. The trace id is the only part of a 500
// that is safe to show and the only part worth asking a player to quote.
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var feature = context.Features.Get<IExceptionHandlerFeature>();
    string traceId = context.TraceIdentifier;

    app.Logger.LogError(feature?.Error, "Unhandled exception. TraceId {TraceId}", traceId);

    context.Response.StatusCode = 500;
    await context.Response.WriteAsJsonAsync(
        ApiProblems.Internal(traceId), options: null, contentType: ProblemJson);
}));

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// 维护和版本 / After authentication, so an administrator can be recognised and let through
// maintenance; before the endpoints, so a refused request never reaches a handler.
app.UseMiddleware<LiveOpsGate>();

// Liveness: the process is running and can answer. Nothing else - by design.
app.MapHealthChecks("/health/live", new()
{
    Predicate = _ => false,
});

// Readiness: this instance can actually serve, database included. This is the
// one an orchestrator should gate traffic on.
app.MapHealthChecks("/health/ready", new()
{
    Predicate = check => check.Tags.Contains("ready"),
});

app.MapGet("/", () => Results.Ok(new
{
    service = "promuse-api",
    // Deliberately not the assembly version or the commit: an unauthenticated
    // root endpoint should not tell a stranger which build is deployed and
    // therefore which advisories apply to it.
    status = "ok",
}));

app.MapAuthEndpoints();
app.MapPlayerEndpoints();
app.MapSignatureModerationEndpoints();
app.MapFlaggedRunEndpoints();
app.MapCharacterEndpoints();
app.MapEconomyEndpoints();
app.MapRunEndpoints();
app.MapMissionEndpoints();
app.MapLeaderboardEndpoints();
app.MapGachaEndpoints();
app.MapRemoteConfigEndpoints();
app.MapEventEndpoints();
app.MapStoryEndpoints();
app.MapMailEndpoints();
app.MapNoticeEndpoints();
app.MapSignInEndpoints();
app.MapCampaignEndpoints();
app.MapManufactureEndpoints();
app.MapContentEndpoints();


app.Run();

/// <summary>
/// Named so WebApplicationFactory can find the entry point. A top-level program
/// compiles to an internal Program class, which the test host cannot reach.
/// </summary>
public partial class Program;
