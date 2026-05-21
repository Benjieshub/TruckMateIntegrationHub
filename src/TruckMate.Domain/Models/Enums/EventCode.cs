namespace TruckMate.Domain.Models.Enums;

/// <summary>
/// Standard TruckMate dispatch event codes transmitted on status updates.
/// These map directly to the ERP's EDI 214 Transportation Carrier Shipment Status Message equivalents.
/// </summary>
public enum EventCode
{
    /// <summary>Unit has arrived at the origin pick-up facility.</summary>
    ARRIVED_ORIGIN,

    /// <summary>Unit has departed the origin facility with freight loaded.</summary>
    DEPARTED_ORIGIN,

    /// <summary>Unit has arrived at an intermediate relay/drop point.</summary>
    ARRIVED_RELAY,

    /// <summary>Unit has departed an intermediate relay/drop point.</summary>
    DEPARTED_RELAY,

    /// <summary>Unit has arrived at the final destination consignee.</summary>
    ARRIVED_DESTINATION,

    /// <summary>Unit is actively en route between two waypoints.</summary>
    EN_ROUTE,

    /// <summary>Driver has reported an unexpected transit delay with cause.</summary>
    DELAY_REPORTED,

    /// <summary>Driver has reported a mechanical breakdown — triggers maintenance workflow.</summary>
    BREAKDOWN_REPORTED,

    /// <summary>Delivery is confirmed complete; proof of delivery (POD) is available.</summary>
    COMPLETED,

    /// <summary>Trip leg has been cancelled by dispatch before departure.</summary>
    CANCELLED
}

/// <summary>
/// Lifecycle state of a single trip leg within a TruckMate dispatch order.
/// </summary>
public enum TripLegStatus
{
    Scheduled,
    InTransit,
    ArrivedAtDestination,
    Completed,
    Cancelled,
    OnHold
}