using Microsoft.Extensions.Logging;
using TruckMate.Domain.Models;
using TruckMate.Domain.Common;

namespace TruckMate.Integration.Telematics;

/// <summary>
/// Mock implementation of <see cref="ITelematicsClient"/> simulating a Samsara/Geotab-style
/// REST API for GPS fleet tracking. Generates realistic telemetry data for known tractors
/// and simulates transient API errors to exercise fault-tolerant code paths.
/// </summary>
public sealed class MockTelematicsClient(ILogger<MockTelematicsClient> logger) : ITelematicsClient
{
    private readonly Random _rng = new(Environment.TickCount);

    // Simulated live positions for seeded tractors (loosely along I-94 Chicago → Milwaukee corridor)
    private static readonly Dictionary<string, VehicleTelemetry> _livePositions = new()
    {
        ["TRC-1188"] = new(
            TractorId: "TRC-1188",
            VendorAssetId: "sam-asset-a7f2c19e",
            Position: new GeoCoordinate(42.6512, -87.8541),   // ~Kenosha, WI (en route MKE)
            SpeedMph: 62.4,
            HeadingDegrees: 355.0,
            EngineOn: true,
            OdometerMiles: 487_221.3m,
            LastUpdatedUtc: DateTimeOffset.UtcNow.AddSeconds(-28)
        ),
        ["TRC-0977"] = new(
            TractorId: "TRC-0977",
            VendorAssetId: "sam-asset-b3d9a44f",
            Position: new GeoCoordinate(41.4993, -81.6944),   // Cleveland, OH terminal
            SpeedMph: 0.0,
            HeadingDegrees: 0.0,
            EngineOn: false,
            OdometerMiles: 612_004.8m,
            LastUpdatedUtc: DateTimeOffset.UtcNow.AddMinutes(-5)
        )
    };

    /// <inheritdoc/>
    public async Task<Result<VehicleTelemetry>> GetCurrentVehiclePositionAsync(
        string tractorId,
        CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "MockTelematicsClient: Requesting live position for TractorId={TractorId}", tractorId);

        await Task.Delay(_rng.Next(80, 450), cancellationToken);

        if (!_livePositions.TryGetValue(tractorId, out var telemetry))
        {
            logger.LogWarning(
                "MockTelematicsClient: No telemetry found for TractorId={TractorId}. " +
                "Asset may not be enrolled in the telematics platform, or the vendor asset " +
                "ID mapping table requires updating.",
                tractorId);

            return Result<VehicleTelemetry>.Failure(
                "TELEMETRY_ASSET_NOT_FOUND",
                $"Tractor '{tractorId}' has no active telemetry enrollment. " +
                "Contact the fleet telematics administrator to register this asset.");
        }

        // Simulate occasional GPS ping timeout (15% rate) — common in rural dead zones
        if (_rng.NextDouble() < 0.15)
        {
            logger.LogWarning(
                "MockTelematicsClient: GPS position ping timed out for TractorId={TractorId}. " +
                "Last known position was {LastUpdate:O}. Possible rural coverage gap.",
                tractorId, telemetry.LastUpdatedUtc);

            return Result<VehicleTelemetry>.Failure(
                "TELEMETRY_PING_TIMEOUT",
                $"Position ping timed out for tractor '{tractorId}'. " +
                "Last known location may be stale. Dispatcher should attempt radio contact.");
        }

        logger.LogInformation(
            "MockTelematicsClient: Live position acquired. TractorId={TractorId}, " +
            "Position={Position}, SpeedMph={Speed:F1}, EngineOn={EngineOn}",
            tractorId, telemetry.Position, telemetry.SpeedMph, telemetry.EngineOn);

        return Result<VehicleTelemetry>.Success(telemetry);
    }

    /// <inheritdoc/>
    public async Task<Result> RegisterArrivalGeofenceAsync(
        string tractorId,
        GeoCoordinate destinationCoordinate,
        double radiusMeters,
        string callbackTripId,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "MockTelematicsClient: Registering arrival geofence. TractorId={TractorId}, " +
            "Destination={Coordinate}, RadiusM={Radius}, TripId={TripId}",
            tractorId, destinationCoordinate, radiusMeters, callbackTripId);

        await Task.Delay(_rng.Next(120, 600), cancellationToken);

        logger.LogInformation(
            "MockTelematicsClient: Geofence registered. Webhook will fire when {TractorId} " +
            "enters {Radius}m of {Coordinate}.",
            tractorId, radiusMeters, destinationCoordinate);

        return Result.Success();
    }
}