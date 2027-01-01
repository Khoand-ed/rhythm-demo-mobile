using Microsoft.Extensions.Options;
using Promuse.Api.Infrastructure;
using Promuse.Contracts.Content;

namespace Promuse.Api.Content;

/// <summary>
/// 开机对一遍 / Compares the live releases with this build once, as it starts: a deploy that changed a chart
/// or an operator leaves the release before it live, and from then on honest runs are refused.
///
/// 只说, 不拦 / It says so - in the log, a metric and the admin page - and no more. Refusing to start, or to
/// be ready, would roll the deploy back over content an administrator can put right in a minute.
/// </summary>
public sealed class ContentStartupCheck(
    IServiceScopeFactory scopes, ContentStore store, TimeProvider clock, PromuseMetrics metrics,
    IOptions<ContentOptions> options, ILogger<ContentStartupCheck> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Off the startup path, so a slow database does not hold the first request back.
        await Task.Yield();

        if (!options.Value.CdnUrlIsUsable())
        {
            log.LogError("Content:CdnUrl '{CdnUrl}' is not used: it must be an https address such as " +
                         "https://cdn.example/content/, or \"off\". Devices download from this server.", options.Value.CdnUrl);
        }

        try
        {
            int abandoned = store.RemoveAbandoned(clock.GetUtcNow());
            if (abandoned > 0) log.LogInformation("Deleted {Count} content upload(s) that were never finished.", abandoned);

            using IServiceScope scope = scopes.CreateScope();
            IReadOnlyList<ContentWarning> warnings =
                await scope.ServiceProvider.GetRequiredService<ContentService>().WarningsAsync(stoppingToken);

            foreach (ContentWarning warning in warnings)
            {
                log.LogWarning("The live content release {ReleaseId} does not match this server: {Problems}",
                    warning.ReleaseId, string.Join(" ", warning.Problems));
            }

            metrics.ContentCompared(warnings.Count == 0);
        }
        catch (Exception e) when (!stoppingToken.IsCancellationRequested)
        {
            // An exception leaving a background service stops the host. The database may not be migrated yet.
            log.LogWarning("The live content releases could not be checked: {Message}", e.Message);
        }
    }
}
