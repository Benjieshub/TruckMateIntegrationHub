using TruckMate.Domain.Models.Enums;

namespace TruckMate.Domain.Models;

/// <summary>
/// Represents a single leg within a multi-stop TruckMate dispatch order.
/// A TripLeg is the atomic unit of movement: one truck, one origin, one destination.
/// Maps to the TruckMate Trip Leg table (TRPLEG) in the SQL Server schema.
/// </summary>
/// <param name="TripId">Parent trip identifier linking all legs in the dispatch order.</param>
/// <param name="LegNumber">Ordinal sequence of this leg within the parent trip (1-based).</param>
/// <param name="Origin">
///     Origin location name or facility code (e.g., "CHICAGO-DC-01").
///     Should be cross-referenced against the terminal master table.
/// </param>
/// <param name="Destination">Destination consignee or relay terminal identifier.</param>
/// <param name="FreightBillId">
///     Unique freight bill (pro number) associated with this leg's cargo.
///     Used for rating, billing, and POD linkage.
/// </param>
/// <param name="Weight">Gross cargo weight in pounds as declared on the bill of lading.</param>
/// <param name="Pieces">Total piece count of the freight shipment.</param>
/// <param name="DriverId">Assigned driver identifier — correlates to <see cref="DriverProfile.DriverId"/>.</param>
/// <param name="TractorId">Power unit (tractor) identifier from the equipment master.</param>
/// <param name="TrailerId">Trailer identifier from the equipment master.</param>
/// <param name="ScheduledDeparture">Planned departure time in UTC as committed in the dispatch plan.</param>
/// <param name="ActualDeparture">Recorded departure time from ELD integration, null if not yet departed.</param>
/// <param name="ActualArrival">Recorded arrival time from ELD integration, null if not yet arrived.</param>
/// <param name="Status">Current lifecycle status of this leg.</param>
public record TripLeg(
    string TripId,
    int LegNumber,
    string Origin,
    string Destination,
    string FreightBillId,
    decimal Weight,
    int Pieces,
    string DriverId,
    string TractorId,
    string TrailerId,
    DateTimeOffset ScheduledDeparture,
    DateTimeOffset? ActualDeparture,
    DateTimeOffset? ActualArrival,
    TripLegStatus Status
)
{
    /// <summary>
    /// Unique composite key for this leg, suitable for use as a cache key or idempotency token.
    /// </summary>
    public string CompositeKey => $"{TripId}:LEG-{LegNumber:D2}";

    /// <summary>
    /// Indicates whether the leg has departed origin and has not yet been marked complete.
    /// Used to filter legs requiring active telematics tracking.
    /// </summary>
    public bool RequiresActiveTracking =>
        Status is TripLegStatus.InTransit &&
        ActualDeparture.HasValue &&
        ActualArrival is null;

    /// <summary>
    /// Computes the on-time performance delta in minutes. Positive means early; negative means late.
    /// Returns null if the leg has not yet arrived.
    /// </summary>
    public double? OnTimePerformanceMinutes =>
        ActualArrival.HasValue
            ? (ScheduledDeparture - ActualArrival.Value).TotalMinutes
            : null;
}