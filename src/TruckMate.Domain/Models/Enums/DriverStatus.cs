namespace TruckMate.Domain.Models.Enums;

/// <summary>
/// Represents the real-time duty status of a commercial driver,
/// aligned with FMCSA Hours-of-Service (HOS) regulatory categories.
/// </summary>
public enum DriverStatus
{
    /// <summary>Driver is unassigned and eligible for dispatch.</summary>
    Available,

    /// <summary>Driver is actively operating a commercial motor vehicle.</summary>
    OnDuty,

    /// <summary>Driver has logged off duty per FMCSA 49 CFR Part 395 regulations.</summary>
    OffDuty,

    /// <summary>Driver is in a sleeper berth rest period.</summary>
    SleeperBerth,

    /// <summary>Driver is on a personal conveyance movement.</summary>
    PersonalConveyance,

    /// <summary>Account is flagged or suspended — driver must not be dispatched.</summary>
    Suspended,

    /// <summary>Driver status cannot be determined from the TruckMate endpoint response.</summary>
    Unknown
}