using TruckMate.Domain.Models.Enums;

namespace TruckMate.Domain.Models;

/// <summary>
/// A real-time event payload pushed to TruckMate's dispatch status endpoint.
/// Represents a driver or system-generated state transition for a specific trip leg.
/// This record is the primary data contract for the POST /api/v2/trips/{tripId}/status endpoint.
/// </summary>
/// <param name="TripId">Parent trip identifier the event belongs to.</param>
/// <param name="LegNumber">Leg number within the trip this event specifically targets.</param>
/// <param name="EventCode">
///     The standardized dispatch event code. Drives workflow automation rules
///     within TruckMate (e.g., COMPLETED triggers freight billing finalization).
/// </param>
/// <param name="Timestamp">UTC timestamp at which the event physically occurred.</param>
/// <param name="DriverId">Identifier of the reporting driver; used for audit trail.</param>
/// <param name="Location">
///     GPS coordinate at the time of the event. Required for ARRIVED_* and DEPARTED_* codes.
///     Null is permissible only for administrative status overrides (CANCELLED, ON_HOLD).
/// </param>
/// <param name="Odometer">Odometer reading in miles at time of event, sourced from ELD.</param>
/// <param name="DriverNotes">
///     Free-text note from the driver, capped at 500 characters by the ERP validation layer.
///     Required when EventCode is DELAY_REPORTED or BREAKDOWN_REPORTED.
/// </param>
public record DispatchStatusUpdate(
    string TripId,
    int LegNumber,
    EventCode EventCode,
    DateTimeOffset Timestamp,
    string DriverId,
    GeoCoordinate? Location,
    decimal? Odometer,
    string? DriverNotes
)
{
    /// <summary>
    /// Validates that location data is present for event codes that require it.
    /// The TruckMate API will reject ARRIVED_* and DEPARTED_* events without a coordinate.
    /// </summary>
    public bool HasRequiredLocation =>
        EventCode is not (EventCode.COMPLETED or EventCode.CANCELLED) || Location is not null;
}

/// <summary>
/// Immutable WGS-84 geographic coordinate pair for GPS position reporting.
/// </summary>
/// <param name="Latitude">Decimal latitude in degrees (-90.0 to +90.0).</param>
/// <param name="Longitude">Decimal longitude in degrees (-180.0 to +180.0).</param>
public record GeoCoordinate(double Latitude, double Longitude)
{
    /// <summary>
    /// Provides a human-readable representation suitable for logging and dispatch board display.
    /// </summary>
    public override string ToString() => $"({Latitude:F5}, {Longitude:F5})";
}

/// <summary>
/// Update payload for finalizing freight billing data on a completed trip leg.
/// Maps to the POST /api/v2/freightbills/{freightBillId}/finalize endpoint.
/// </summary>
/// <param name="FreightBillId">Pro number of the freight bill being updated.</param>
/// <param name="ActualWeight">Confirmed delivery weight in pounds (may differ from rated weight).</param>
/// <param name="ActualPieces">Confirmed piece count at delivery.</param>
/// <param name="PodSignatoryName">Name of the consignee representative who signed the POD.</param>
/// <param name="PodTimestamp">UTC timestamp when the proof of delivery signature was captured.</param>
/// <param name="ShortagesReported">Number of freight pieces not delivered, if any.</param>
/// <param name="DamageReported">Flag indicating whether freight damage was noted on the delivery receipt.</param>
public record FreightBillingUpdate(
    string FreightBillId,
    decimal ActualWeight,
    int ActualPieces,
    string PodSignatoryName,
    DateTimeOffset PodTimestamp,
    int ShortagesReported = 0,
    bool DamageReported = false
);