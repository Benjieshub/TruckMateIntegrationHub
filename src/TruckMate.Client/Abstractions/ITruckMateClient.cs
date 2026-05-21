using TruckMate.Domain.Models;
using TruckMate.Domain.Common;

namespace TruckMate.Client.Abstractions;

/// <summary>
/// Defines the asynchronous contract for all outbound communication with the
/// TruckMate ERP REST API layer. Implementations must handle network faults,
/// authentication token refresh, and endpoint versioning transparently.
/// </summary>
/// <remarks>
/// All methods accept a <see cref="CancellationToken"/> to support graceful shutdown
/// of background worker services and ASP.NET request pipeline cancellation.
/// Implementations are expected to be registered as scoped or singleton services
/// in the DI container — never instantiated directly.
/// </remarks>
public interface ITruckMateClient
{
    // -------------------------------------------------------------------------
    // Driver Operations
    // -------------------------------------------------------------------------

    /// <summary>
    /// Retrieves all drivers currently marked Available at the specified terminal.
    /// Maps to: GET /api/v2/drivers?status=Available&terminal={terminalCode}
    /// </summary>
    /// <param name="terminalCode">
    ///     Optional three-letter terminal filter. If null, returns all Available
    ///     drivers across the carrier network.
    /// </param>
    Task<Result<IReadOnlyList<DriverProfile>>> GetAvailableDriversAsync(
        string? terminalCode = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the full profile for a single driver by their TruckMate identifier.
    /// Maps to: GET /api/v2/drivers/{driverId}
    /// Returns a failure result if the driver ID is not found (404) rather than throwing.
    /// </summary>
    Task<Result<DriverProfile>> GetDriverByIdAsync(
        string driverId,
        CancellationToken cancellationToken = default);

    // -------------------------------------------------------------------------
    // Trip Leg Operations
    // -------------------------------------------------------------------------

    /// <summary>
    /// Retrieves a specific leg of a dispatch order by trip ID and leg sequence number.
    /// Maps to: GET /api/v2/trips/{tripId}/legs/{legNumber}
    /// </summary>
    Task<Result<TripLeg>> GetTripLegAsync(
        string tripId,
        int legNumber,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all trip legs currently in InTransit status across the network,
    /// optionally filtered to a specific driver.
    /// Maps to: GET /api/v2/trips/legs?status=InTransit&driverId={driverId}
    /// </summary>
    Task<Result<IReadOnlyList<TripLeg>>> GetActiveTripleLegsAsync(
        string? driverId = null,
        CancellationToken cancellationToken = default);

    // -------------------------------------------------------------------------
    // Status & Billing Write Operations
    // -------------------------------------------------------------------------

    /// <summary>
    /// Pushes a real-time driver event to the TruckMate dispatch status endpoint.
    /// This is idempotent — duplicate posts with the same TripId + EventCode + Timestamp
    /// are safely deduplicated by the ERP's event log.
    /// Maps to: POST /api/v2/trips/{tripId}/status
    /// </summary>
    Task<Result> PushDispatchStatusUpdateAsync(
        DispatchStatusUpdate update,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finalizes freight billing for a completed delivery by patching the bill of lading
    /// with confirmed POD details and actual weights.
    /// Maps to: PATCH /api/v2/freightbills/{freightBillId}
    /// </summary>
    Task<Result> UpdateFreightBillingAsync(
        string freightBillId,
        FreightBillingUpdate update,
        CancellationToken cancellationToken = default);
}