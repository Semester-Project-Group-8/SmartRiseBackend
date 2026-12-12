using Backend.Services;

namespace Backend.Workers
{
    public class DeskSyncWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<DeskSyncWorker> _logger;

        public DeskSyncWorker(IServiceScopeFactory scopeFactory, ILogger<DeskSyncWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();

                    var deskService = scope.ServiceProvider.GetRequiredService<DeskService>();

                    var count = await deskService.SyncDesksAsync();

                    _logger.LogInformation($"Desk sync completed. Synced {count} desks.");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Desk sync failed.");
                }
                await Task.Delay(TimeSpan.FromMinutes(1), cancellationToken);
            }
        }
    }
}
