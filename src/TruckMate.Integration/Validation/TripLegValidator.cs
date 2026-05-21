using TruckMate.Domain.Models;
using TruckMate.Domain.Models.Enums;

namespace TruckMate.Integration.Validation;

/// <summary>
/// Encapsulates business-rule validation for a <see cref="TripLeg"/> payload
/// prior to downstream processing in the sync engine pipeline.
///
/// <para>
/// Validation is intentionally kept pure (no I/O) and returns a structured
/// <see cref="ValidationResult"/> rather than throwing exceptions, which allows
/// the caller to log all violations atomically and make a dispatch decision.
/// </para>
/// </summary>
public static class TripLegValidator
{
    private const decimal MaxLegalGrossWeightLbs = 80_000m; // FHWA federal bridge limit
    private const decimal MinWeightLbs = 1m;
    private const int MaxPieces = 10_000;

    /// <summary>
    /// Validates all business rules applicable to a trip leg before the sync engine
    /// processes it for telematics enrollment and billing finalization.
    /// </summary>
    public static ValidationResult Validate(TripLeg leg)
    {
        var violations = new List<string>();

        if (string.IsNullOrWhiteSpace(leg.TripId))
            violations.Add("TripId is null or empty — record is not addressable.");

        if (string.IsNullOrWhiteSpace(leg.FreightBillId))
            violations.Add("FreightBillId is missing — billing cannot be finalized without a pro number.");

        if (string.IsNullOrWhiteSpace(leg.DriverId))
            violations.Add("DriverId is not assigned — trip leg cannot be tracked without a driver.");

        if (string.IsNullOrWhiteSpace(leg.TractorId))
            violations.Add("TractorId is not assigned — telematics lookup requires a power unit ID.");

        if (leg.Weight < MinWeightLbs)
            violations.Add($"Weight ({leg.Weight} lbs) is below the minimum acceptable value of {MinWeightLbs} lbs.");

        if (leg.Weight > MaxLegalGrossWeightLbs)
            violations.Add(
                $"Weight ({leg.Weight} lbs) exceeds the federal gross vehicle weight limit of " +
                $"{MaxLegalGrossWeightLbs:N0} lbs. A permit or overweight waiver may be required.");

        if (leg.Pieces <= 0)
            violations.Add($"Piece count ({leg.Pieces}) must be a positive integer.");

        if (leg.Pieces > MaxPieces)
            violations.Add($"Piece count ({leg.Pieces}) exceeds the maximum allowed ({MaxPieces:N0}) for a single leg.");

        if (leg.LegNumber <= 0)
            violations.Add($"LegNumber ({leg.LegNumber}) must be 1 or greater.");

        if (leg.Origin.Equals(leg.Destination, StringComparison.OrdinalIgnoreCase))
            violations.Add($"Origin and Destination are identical ('{leg.Origin}') — this is not a valid routing.");

        if (leg.Status == TripLegStatus.Completed && leg.ActualArrival is null)
            violations.Add("Leg is marked Completed but ActualArrival is not recorded — POD data is incomplete.");

        return violations.Count == 0
            ? ValidationResult.Valid()
            : ValidationResult.Invalid(violations);
    }
}

/// <summary>
/// Structured result of a domain validation check, containing all violations found.
/// </summary>
public sealed record ValidationResult
{
    public bool IsValid { get; private init; }
    public IReadOnlyList<string> Violations { get; private init; } = [];

    private ValidationResult() { }

    public static ValidationResult Valid() => new() { IsValid = true };

    public static ValidationResult Invalid(IEnumerable<string> violations) =>
        new()
        {
            IsValid = false,
            Violations = violations.ToList().AsReadOnly()
        };

    public override string ToString() =>
        IsValid
            ? "VALID"
            : $"INVALID ({Violations.Count} violation(s)): {string.Join(" | ", Violations)}";
}