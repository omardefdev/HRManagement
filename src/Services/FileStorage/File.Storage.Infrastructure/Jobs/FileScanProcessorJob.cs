using HRManagement.ServiceDefaults.Tenancy;
using File.Storage.Infrastructure.Services;
using HRManagement.ServiceDefaults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace File.Storage.Infrastructure.Jobs;

public sealed class FileScanProcessorJob(
    IServiceScopeFactory scopeFactory,
    ILogger<FileScanProcessorJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            using var activity = JobActivitySource.Source.StartActivity("FileScanProcessor");
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<File.Storage.Infrastructure.Data.FileStorageDbContext>();
                await AdvisoryLeaderElection.TryRunAsLeaderAsync(
                    db,
                    AdvisoryLockKeys.FileScanProcessor,
                    async ct =>
                    {
                        // PLAN-69 (P-5): the leader lock once; each known agency's queue inside that agency and a scope of its own
                        // (before, the queue was read through a bypass that row-level security makes empty: no upload was scanned).
                        var completed = 0;
                        await TenantScope.RunForEachAsync(scopeFactory, "file-scan",
                            async (sp, _, c) => completed += await sp.GetRequiredService<FilePlatformService>().ProcessScanQueueAsync(c),
                            ct, logger, includeInactive: true);
                        activity?.SetTag("files.scanned", completed);
                        JobActivitySource.Cycles.Add(1, new KeyValuePair<string, object?>("job", "file-scan"));
                        if (completed > 0)
                            logger.LogInformation("File scan processor completed {Count} scan work items.", completed);
                    },
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                JobActivitySource.Failures.Add(1, new KeyValuePair<string, object?>("job", "file-scan"));
                activity?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, ex.Message);
                logger.LogError(ex, "File scan processor failed.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
