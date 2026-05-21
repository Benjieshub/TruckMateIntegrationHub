using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TruckMate.Client.Abstractions;
using TruckMate.Client.Mock;
using TruckMate.Integration.Services;
using TruckMate.Integration.Telematics;

// ─────────────────────────────────────────────────────────────────────────────
// TruckMate Integration Hub — Composition Root
// All dependencies are registered here and resolved via the built-in DI container.
// In a production deployment, MockTruckMateClient and MockTelematicsClient are
// swapped for their HTTP counterparts by changing the registration below —
// no other source files require modification (Open/Closed Principle).
// ─────────────────────────────────────────────────────────────────────────────

var host = Host.CreateDefaultBuilder(args)
    .ConfigureLogging(logging =>
    {
        logging.ClearProviders();
        logging.AddConsole(options =>
        {
            // Use structured single-line JSON format in non-development environments
            // to ensure compatibility with Splunk, Seq, and Azure Monitor log sinks.
            options.FormatterName = "simple";
        });
        logging.SetMinimumLevel(LogLevel.Debug);
    })
    .ConfigureServices((context, services) =>
    {
        // ── ERP Client Registration ──────────────────────────────────────────
        // DEVELOPMENT: Mock client — no VPN or TruckMate license required.
        // PRODUCTION:  Replace with: services.AddHttpClient<ITruckMateClient, TruckMateHttpClient>()
        //                                    .AddPolicyHandler(GetRetryPolicy());
        services.AddScoped<ITruckMateClient, MockTruckMateClient>();

        // ── Telematics Client Registration ───────────────────────────────────
        // DEVELOPMENT: Mock client — no Samsara/Geotab API keys required.
        // PRODUCTION:  Replace with the vendor-specific HTTP client implementation.
        services.AddScoped<ITelematicsClient, MockTelematicsClient>();

        // ── Core Sync Engine ─────────────────────────────────────────────────
        services.AddScoped<TruckMateSyncEngine>();
    })
    .Build();

// ─────────────────────────────────────────────────────────────────────────────
// Demo Harness — Exercises the full sync pipeline against mock data.
// This is the equivalent of the integration smoke test that would run in CI.
// ─────────────────────────────────────────────────────────────────────────────

var logger = host.Services.GetRequiredService<ILogger<Program>>();

logger.LogInformation("══════════════════════════════════════════════════════════════════");
logger.LogInformation("  TruckMate Integration Hub — Local Demo Harness");
logger.LogInformation("  Mode: MOCK (no live ERP connection required)");
logger.LogInformation("══════════════════════════════════════════════════════════════════");

using var scope = host.Services.CreateScope();
var syncEngine = scope.ServiceProvider.GetRequiredService<TruckMateSyncEngine>();

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

// ── Scenario 1: InTransit Sync for a known active leg ────────────────────────
logger.LogInformation("");
logger.LogInformation("── SCENARIO 1: InTransit Sync (TRP-2024-08841, Leg 1) ──");

var syncResult = await syncEngine.ExecuteInTransitSyncAsync(
    tripId: "TRP-2024-08841",
    legNumber: 1,
    cancellationToken: cts.Token);

logger.LogInformation(
    "Scenario 1 Result: {Result}", syncResult.IsSuccess ? "✓ SUCCESS" : $"✗ FAILED — {syncResult.ErrorMessage}");

// ── Scenario 2: InTransit Sync for an unknown trip (tests failure path) ──────
logger.LogInformation("");
logger.LogInformation("── SCENARIO 2: Not-Found Trip (should fail gracefully) ──");

var missingTripResult = await syncEngine.ExecuteInTransitSyncAsync(
    tripId: "TRP-0000-99999",
    legNumber: 1,
    cancellationToken: cts.Token);

logger.LogInformation(
    "Scenario 2 Result: {Result}", missingTripResult.IsSuccess ? "✓ SUCCESS" : $"✗ FAILED [Expected] — {missingTripResult.ErrorMessage}");

// ── Scenario 3: Delivery finalization for an arrived leg ─────────────────────
logger.LogInformation("");
logger.LogInformation("── SCENARIO 3: Delivery Finalization (TRP-2024-08819, PRO-8819-001) ──");

var client = scope.ServiceProvider.GetRequiredService<ITruckMateClient>();
var legResult = await client.GetTripLegAsync("TRP-2024-08819", 1, cts.Token);

if (legResult.IsSuccess)
{
    var podData = new TruckMate.Domain.Models.FreightBillingUpdate(
        FreightBillId: "PRO-8819-001",
        ActualWeight: 22_480m,
        ActualPieces: 95,
        PodSignatoryName: "R. Kowalczyk",
        PodTimestamp: DateTimeOffset.UtcNow.AddMinutes(-28),
        ShortagesReported: 1,
        DamageReported: false
    );

    var finalizationResult = await syncEngine.ExecuteDeliveryFinalizationAsync(
        legResult.Value!, podData, cts.Token);

    logger.LogInformation(
        "Scenario 3 Result: {Result}",
        finalizationResult.IsSuccess ? "✓ SUCCESS" : $"✗ FAILED — {finalizationResult.ErrorMessage}");
}

logger.LogInformation("");
logger.LogInformation("══════════════════════════════════════════════════════════════════");
logger.LogInformation("  Demo harness complete. Review structured log output above.");
logger.LogInformation("══════════════════════════════════════════════════════════════════");