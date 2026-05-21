using TruckMate.Domain.Models.Enums;

namespace TruckMate.Domain.Models;

/// <summary>
/// Immutable representation of a TruckMate driver record as returned by the
/// /api/v2/drivers/{driverId} endpoint. Reflects the canonical ERP data contract.
/// </summary>
/// <param name="DriverId">TruckMate internal driver identifier (e.g., "DRV-00421").</param>
/// <param name="FirstName">Driver's legal first name from carrier personnel file.</param>
/// <param name="LastName">Driver's legal last name from carrier personnel file.</param>
/// <param name="LicenseNumber">CDL license number, used for HOS audit trail.</param>
/// <param name="LicenseState">Issuing state or province of the commercial driver's license.</param>
/// <param name="CurrentStatus">Real-time FMCSA HOS duty-status classification.</param>
/// <param name="HoursOfServiceRemaining">
///     Remaining drive-time hours available in the current 70-hour/8-day cycle.
///     A value of 0.0 must block dispatch — regulatory violation prevention is mandatory.
/// </param>
/// <param name="CurrentTripId">Active TruckMate trip assignment, or null if unassigned.</param>
/// <param name="HomeTerminalCode">Three-letter terminal code for the driver's domicile terminal.</param>
/// <param name="LastStatusUpdate">UTC timestamp of the most recent ELD log event for this driver.</param>
public record DriverProfile(
    string DriverId,
    string FirstName,
    string LastName,
    string LicenseNumber,
    string LicenseState,
    DriverStatus CurrentStatus,
    decimal HoursOfServiceRemaining,
    string? CurrentTripId,
    string HomeTerminalCode,
    DateTimeOffset LastStatusUpdate
)
{
    /// <summary>
    /// Returns the driver's full display name, formatted as "Last, First".
    /// Used in dispatch board and automated report headers.
    /// </summary>
    public string FullName => $"{LastName}, {FirstName}";

    /// <summary>
    /// Indicates whether this driver is legally eligible for dispatch assignment.
    /// A driver must be Available with HOS hours remaining and no active trip.
    /// </summary>
    public bool IsDispatchEligible =>
        CurrentStatus == DriverStatus.Available &&
        HoursOfServiceRemaining > 0m &&
        CurrentTripId is null;
}