using TruckMate.Domain.Models;
using TruckMate.Domain.Common;

namespace TruckMate.Integration.Telematics;

/// <summary>
/// Defines the contract for outbound communication with a third-party telematics
/// or GPS fleet tracking provider (e.g., Samsara, Geotab, KeepTruckin).
///
/// <para>
/// This abstraction decouples the sync engine from any specific telematics vendor,
/// allowing carrier operations to switch GPS providers without modifying core
/// orchestration logic. The concrete implementation behind this interface handles
/// vendor-specific OAuth2, webhook registration, and asset ID mapping.
/// </para>
/// </summary>
public interface ITelematicsClient
{
    /// <summary>
    /// Retrieves the last-known GPS position and vehicle telemetry for a given asset.
    /// </summary>
    /// <param name="tractorId">The carrier's internal tractor ID, which the implementation maps to the vendor's asset identifier.</param>
    Task<Result<VehicleTelemetry>> GetCurrentVehiclePositionAsync(
        string tractorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers a geofence alert at the destination coordinates of a trip leg.
    /// When the vehicle enters the geofence radius, the telematics provider will
    /// post an event to the integration hub's webhook endpoint.
    /// </summary>
    Task<Result> RegisterArrivalGeofenceAsync(
        string tractorId,
        GeoCoordinate destinationCoordinate,
        double radiusMeters,
        string callbackTripId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Real-time vehicle telemetry snapshot from the telematics provider.
/// </summary>
/// <param name="TractorId">Carrier's internal tractor identifier.</param>
/// <param name="VendorAssetId">The telematics vendor's own asset identifier (e.g., Samsara vehicle UUID).</param>
/// <param name="Position">Current WGS-84 GPS coordinate.</param>
/// <param name="SpeedMph">Current ground speed in miles per hour.</param>
/// <param name="HeadingDegrees">Compass heading in degrees (0 = North, 90 = East).</param>
/// <param name="EngineOn">True if the engine is currently running per the ELD connection.</param>
/// <param name="OdometerMiles">Current odometer reading in miles from the ELD.</param>
/// <param name="LastUpdatedUtc">UTC timestamp of this telemetry snapshot.</param>
public record VehicleTelemetry(
    string TractorId,
    string VendorAssetId,
    GeoCoordinate Position,
    double SpeedMph,
    double HeadingDegrees,
    bool EngineOn,
    decimal OdometerMiles,
    DateTimeOffset LastUpdatedUtc
);