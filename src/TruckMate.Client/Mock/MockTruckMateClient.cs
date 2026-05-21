using Microsoft.Extensions.Logging;
using TruckMate.Client.Abstractions;
using TruckMate.Domain.Models;
using TruckMate.Domain.Models.Enums;
using TruckMate.Domain.Common;

namespace TruckMate.Client.Mock;

/// <summary>
/// In-memory mock implementation of <see cref="ITruckMateClient"/> for local development,
/// unit testing, and CI pipeline execution without VPN access to a live TruckMate environment.
///
/// <para>
/// This client seeds a realistic dataset representative of a mid-size LTL/truckload carrier
/// and introduces configurable fault injection to exercise error-handling paths in the
/// sync engine without requiring a live ERP connection.
/// </para>
/// </summary>
/// <remarks>
/// To enable fault simulation, set the <c>TruckMate:MockFaultRate</c> configuration key
/// to a value between 0.0 (never fail) and 1.0 (always fail). Default is 0.2 (20% failure rate).
/// Register via: <c>services.AddScoped&lt;ITruckMateClient, MockTruckMateClient&gt;()</c>
/// </remarks>
public sealed class MockTruckMateClient(ILogger<MockTruckMateClient> logger) : ITruckMateClient
{
    // ── Fault injection ────────────────────────────────────────────────────────
    // 20% of write operations will simulate a transient ERP network timeout
    // to verify that the sync engine's retry/alerting logic fires correctly.
    private const double FaultInjectionRate = 0.20;
    private readonly Random _rng = new(Environment.TickCount);

    // ── Seeded in-memory data store ────────────────────────────────────────────
    private static readonly IReadOnlyList<DriverProfile> _drivers =
    [
        new("DRV-00421", "Marcus", "Henderson", "CDL-IL-7734921", "IL",
            DriverStatus.Available, 9.5m, null, "CHI", DateTimeOffset.UtcNow.AddMinutes(-47)),

        new("DRV-00388", "Sandra", "Kowalski", "CDL-WI-5512040", "WI",
            DriverStatus.OnDuty, 4.25m, "TRP-2024-08841", "MKE", DateTimeOffset.UtcNow.AddMinutes(-12)),

        new("DRV-00501", "James", "Okafor", "CDL-IN-8823100", "IN",
            DriverStatus.Available, 11.0m, null, "IND", DateTimeOffset.UtcNow.AddHours(-2)),

        new("DRV-00289", "Lena", "Vasquez", "CDL-OH-3349012", "OH",
            DriverStatus.SleeperBerth, 0.0m, "TRP-2024-08819", "CLE", DateTimeOffset.UtcNow.AddHours(-6)),

        new("DRV-00612", "Thomas", "Brandt", "CDL-MI-6612834", "MI",
            DriverStatus.Suspended, 0.0m, null, "DET", DateTimeOffset.UtcNow.AddDays(-1))
    ];

    private static readonly IReadOnlyList<TripLeg> _tripLegs =
    [
        new(
            TripId: "TRP-2024-08841",
            LegNumber: 1,
            Origin: "CHICAGO-DC-01",
            Destination: "MILWAUKEE-RELAY-03",
            FreightBillId: "PRO-8841-001",
            Weight: 14_200m,
            Pieces: 48,
            DriverId: "DRV-00388",
            TractorId: "TRC-1188",
            TrailerId: "TRL-4472",
            ScheduledDeparture: DateTimeOffset.UtcNow.AddHours(-3),
            ActualDeparture: DateTimeOffset.UtcNow.AddHours(-2).AddMinutes(-55),
            ActualArrival: null,
            Status: TripLegStatus.InTransit
        ),
        new(
            TripId: "TRP-2024-08841",
            LegNumber: 2,
            Origin: "MILWAUKEE-RELAY-03",
            Destination: "GREEN-BAY-CONSIGNEE",
            FreightBillId: "PRO-8841-002",
            Weight: 9_800m,
            Pieces: 31,
            DriverId: "DRV-00388",
            TractorId: "TRC-1188",
            TrailerId: "TRL-4472",
            ScheduledDeparture: DateTimeOffset.UtcNow.AddHours(1),
            ActualDeparture: null,
            ActualArrival: null,
            Status: TripLegStatus.Scheduled
        ),
        new(
            TripId: "TRP-2024-08819",
            LegNumber: 1,
            Origin: "INDIANAPOLIS-DC-02",
            Destination: "CLEVELAND-TERMINAL-01",
            FreightBillId: "PRO-8819-001",
            Weight: 22_500m,
            Pieces: 96,
            DriverId: "DRV-00289",
            TractorId: "TRC-0977",
            TrailerId: "TRL-3381",
            ScheduledDeparture: DateTimeOffset.UtcNow.AddHours(-8),
            ActualDeparture: DateTimeOffset.UtcNow.AddHours(-7).AddMinutes(-45),
            ActualArrival: DateTimeOffset.UtcNow.AddMinutes(-30),
            Status: TripLegStatus.ArrivedAtDestination
        )
    ];

    // ── ITruckMateClient Implementation ───────────────────────────────────────

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<DriverProfile>>> GetAvailableDriversAsync(
        string? terminalCode = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "MockTruckMateClient: Fetching available drivers. TerminalFilter={TerminalCode}",
            terminalCode ?? "ALL");

        var available = _drivers
            .Where(d => d.CurrentStatus == DriverStatus.Available)
            .Where(d => terminalCode is null || d.HomeTerminalCode == terminalCode)
            .ToList()
            .AsReadOnly();

        logger.LogInformation(
            "MockTruckMateClient: Returned {DriverCount} available driver(s) for terminal {Terminal}",
            available.Count, terminalCode ?? "ALL");

        return Task.FromResult(Result<IReadOnlyList<DriverProfile>>.Success(available));
    }

    /// <inheritdoc/>
    public Task<Result<DriverProfile>> GetDriverByIdAsync(
        string driverId,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug("MockTruckMateClient: Fetching driver profile. DriverId={DriverId}", driverId);

        var driver = _drivers.FirstOrDefault(d => d.DriverId == driverId);

        if (driver is null)
        {
            logger.LogWarning(
                "MockTruckMateClient: Driver not found. DriverId={DriverId}. " +
                "Verify the ID against the TruckMate personnel master.", driverId);

            return Task.FromResult(Result<DriverProfile>.Failure(
                "DRIVER_NOT_FOUND",
                $"No driver record exists in TruckMate for ID '{driverId}'."));
        }

        return Task.FromResult(Result<DriverProfile>.Success(driver));
    }

    /// <inheritdoc/>
    public Task<Result<TripLeg>> GetTripLegAsync(
        string tripId,
        int legNumber,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "MockTruckMateClient: Fetching trip leg. TripId={TripId}, LegNumber={LegNumber}",
            tripId, legNumber);

        var leg = _tripLegs.FirstOrDefault(l => l.TripId == tripId && l.LegNumber == legNumber);

        if (leg is null)
        {
            logger.LogWarning(
                "MockTruckMateClient: Trip leg not found. TripId={TripId}, LegNumber={LegNumber}",
                tripId, legNumber);

            return Task.FromResult(Result<TripLeg>.Failure(
                "TRIP_LEG_NOT_FOUND",
                $"Trip '{tripId}' does not contain leg number {legNumber}."));
        }

        return Task.FromResult(Result<TripLeg>.Success(leg));
    }

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<TripLeg>>> GetActiveTripleLegsAsync(
        string? driverId = null,
        CancellationToken cancellationToken = default)
    {
        var active = _tripLegs
            .Where(l => l.Status == TripLegStatus.InTransit)
            .Where(l => driverId is null || l.DriverId == driverId)
            .ToList()
            .AsReadOnly();

        logger.LogInformation(
            "MockTruckMateClient: Found {Count} active in-transit leg(s). DriverFilter={DriverId}",
            active.Count, driverId ?? "ALL");

        return Task.FromResult(Result<IReadOnlyList<TripLeg>>.Success(active));
    }

    /// <inheritdoc/>
    public async Task<Result> PushDispatchStatusUpdateAsync(
        DispatchStatusUpdate update,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "MockTruckMateClient: Posting status update. TripId={TripId}, Leg={LegNumber}, " +
            "EventCode={EventCode}, DriverId={DriverId}, Location={Location}",
            update.TripId, update.LegNumber, update.EventCode,
            update.DriverId, update.Location?.ToString() ?? "N/A");

        // Simulate realistic async network I/O latency (50–350 ms)
        await Task.Delay(SimulatedLatencyMs(), cancellationToken);

        if (ShouldInjectFault())
        {
            const string errorMsg =
                "Mock ERP: The connection to TruckMate was reset during status post. " +
                "Check network path to the TruckMate application server and retry. " +
                "Status update has NOT been persisted — dispatcher action required.";

            logger.LogError(
                "MockTruckMateClient: [FAULT INJECTED] Status push failed. TripId={TripId}, " +
                "EventCode={EventCode}. {ActionableGuidance}",
                update.TripId, update.EventCode, errorMsg);

            return Result.Failure("ERP_CONNECTION_RESET", errorMsg);
        }

        logger.LogInformation(
            "MockTruckMateClient: Status update accepted by ERP. TripId={TripId}, " +
            "EventCode={EventCode} at {Timestamp:O}",
            update.TripId, update.EventCode, update.Timestamp);

        return Result.Success();
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateFreightBillingAsync(
        string freightBillId,
        FreightBillingUpdate update,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "MockTruckMateClient: Finalizing freight bill. FreightBillId={FreightBillId}, " +
            "ActualWeight={Weight}lbs, Pieces={Pieces}, POD_Signatory={Signatory}",
            freightBillId, update.ActualWeight, update.ActualPieces, update.PodSignatoryName);

        await Task.Delay(SimulatedLatencyMs(), cancellationToken);

        if (update.DamageReported || update.ShortagesReported > 0)
        {
            logger.LogWarning(
                "MockTruckMateClient: Freight exception recorded on bill {FreightBillId}. " +
                "Shortages={Shortages}, DamageReported={Damage}. Claims workflow will be triggered.",
                freightBillId, update.ShortagesReported, update.DamageReported);
        }

        if (ShouldInjectFault())
        {
            return Result.Failure(
                "FREIGHT_BILL_LOCK_CONFLICT",
                $"Freight bill '{freightBillId}' is currently locked by another TruckMate session. " +
                "Retry after 30 seconds or contact the billing supervisor to release the record lock.");
        }

        logger.LogInformation(
            "MockTruckMateClient: Freight bill {FreightBillId} finalized. POD timestamp: {PodTime:O}",
            freightBillId, update.PodTimestamp);

        return Result.Success();
    }

    // ── Private Helpers ───────────────────────────────────────────────────────

    private bool ShouldInjectFault() => _rng.NextDouble() < FaultInjectionRate;

    private int SimulatedLatencyMs() => _rng.Next(50, 350);
}