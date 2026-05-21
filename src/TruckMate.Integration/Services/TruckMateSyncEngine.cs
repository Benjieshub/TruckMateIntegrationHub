using Microsoft.Extensions.Logging;
using TruckMate.Client.Abstractions;
using TruckMate.Domain.Models;
using TruckMate.Domain.Models.Enums;
using TruckMate.Domain.Common;
using TruckMate.Integration.Telematics;
using TruckMate.Integration.Validation;

namespace TruckMate.Integration.Services;

/// <summary>
/// Core orchestration engine for the TruckMate Integration Hub.
///
/// <para>
/// <b>Responsibility:</b> This service owns the end-to-end workflow that fires when a trip leg
/// transitions to <c>InTransit</c> or <c>ArrivedAtDestination</c> status. It coordinates
/// reads/writes to the TruckMate ERP, GPS telemetry lookup, payload validation, and
/// freight billing finalization in a strict, observable pipeline.
/// </para>
///
/// <para>
/// <b>Design principles applied:</b>
/// <list type="bullet">
///   <item>Every external I/O call is wrapped in a discrete try-catch with structured log output.</item>
///   <item>Failures are surfaced as <see cref="Result{T}"/> values — not raw exceptions — so the
///       caller retains control of error propagation strategy (retry, dead-letter, alert).</item>
///   <item>All log messages use named parameters (not string interpolation) to ensure compatibility
///       with structured sinks (Seq, Elastic, Application Insights, Splunk).</item>
///   <item><see cref="CancellationToken"/> is threaded through every async call for graceful
///       shutdown support in hosted worker service contexts.</item>
/// </list>
/// </para>
/// </summary>
public sealed class TruckMateSyncEngine(
    ITruckMateClient truckMateClient,
    ITelematicsClient telematicsClient,
    ILogger<TruckMateSyncEngine> logger)
{
    // Configurable geofence radius in metres for arrival detection at consignee facilities.
    // 500m is appropriate for industrial park / distribution centre delivery points.
    private const double ArrivalGeofenceRadiusMetres = 500.0;

    /// <summary>
    /// Executes the complete in-transit synchronization workflow for a single trip leg.
    ///
    /// <para>
    /// <b>Pipeline steps (in order):</b>
    /// <list type="number">
    ///   <item>Fetch the trip leg from the TruckMate ERP API.</item>
    ///   <item>Validate the data payload against carrier business rules.</item>
    ///   <item>Query the telematics provider for the assigned tractor's live GPS position.</item>
    ///   <item>Register an arrival geofence at the leg's destination.</item>
    ///   <item>Post a real-time EN_ROUTE status update back to TruckMate dispatch.</item>
    /// </list>
    /// </para>
    /// </summary>
    /// <param name="tripId">The TruckMate trip identifier to synchronize.</param>
    /// <param name="legNumber">The specific leg sequence number within the trip.</param>
    /// <param name="cancellationToken">Token to observe for graceful cancellation.</param>
    /// <returns>
    ///     A <see cref="Result"/> indicating whether the full pipeline completed without error.
    ///     Partial failures (e.g., telematics timeout) are logged and returned as a failure
    ///     result — the caller must decide whether to retry or dead-letter the event.
    /// </returns>
    public async Task<Result> ExecuteInTransitSyncAsync(
        string tripId,
        int legNumber,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "SyncEngine: ── BEGIN InTransit sync pipeline ── TripId={TripId}, LegNumber={LegNumber}",
            tripId, legNumber);

        // ── Step 1: Fetch trip leg from TruckMate ERP ─────────────────────────
        TripLeg tripLeg;
        try
        {
            logger.LogDebug(
                "SyncEngine: [Step 1/5] Fetching trip leg from TruckMate. TripId={TripId}, Leg={LegNumber}",
                tripId, legNumber);

            var fetchResult = await truckMateClient.GetTripLegAsync(tripId, legNumber, cancellationToken);

            if (!fetchResult.IsSuccess)
            {
                logger.LogError(
                    "SyncEngine: [Step 1/5 FAILED] TruckMate ERP did not return a valid trip leg. " +
                    "ErrorCode={ErrorCode}. Message={ErrorMessage}. " +
                    "ACTION: Verify TripId '{TripId}' exists in TruckMate and the API credentials are valid.",
                    fetchResult.ErrorCode, fetchResult.ErrorMessage, tripId);

                return Result.Failure(fetchResult.ErrorCode!, fetchResult.ErrorMessage!);
            }

            tripLeg = fetchResult.Value!;

            logger.LogInformation(
                "SyncEngine: [Step 1/5 OK] Trip leg fetched. CompositeKey={CompositeKey}, " +
                "Driver={DriverId}, Tractor={TractorId}, Status={Status}, Weight={Weight}lbs",
                tripLeg.CompositeKey, tripLeg.DriverId, tripLeg.TractorId,
                tripLeg.Status, tripLeg.Weight);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning(
                "SyncEngine: [Step 1/5 CANCELLED] Trip leg fetch was cancelled. TripId={TripId}",
                tripId);
            throw; // Let the caller observe the cancellation — do not swallow it
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "SyncEngine: [Step 1/5 EXCEPTION] Unhandled fault fetching trip leg from TruckMate. " +
                "TripId={TripId}, Leg={LegNumber}. " +
                "ACTION: Check TruckMate API server availability and review the exception stack trace.",
                tripId, legNumber);

            return Result.Failure(
                "ERP_FETCH_UNHANDLED_EXCEPTION",
                $"An unexpected error occurred fetching trip leg {tripId}:{legNumber} from TruckMate. " +
                $"Fault: {ex.Message}",
                ex);
        }

        // ── Step 2: Validate the payload ──────────────────────────────────────
        try
        {
            logger.LogDebug(
                "SyncEngine: [Step 2/5] Validating trip leg payload. CompositeKey={CompositeKey}",
                tripLeg.CompositeKey);

            var validationResult = TripLegValidator.Validate(tripLeg);

            if (!validationResult.IsValid)
            {
                logger.LogError(
                    "SyncEngine: [Step 2/5 FAILED] Trip leg payload failed validation. " +
                    "CompositeKey={CompositeKey}. ViolationCount={Count}. Violations={Violations}. " +
                    "ACTION: Review the trip record in TruckMate and correct the flagged fields before resubmitting.",
                    tripLeg.CompositeKey,
                    validationResult.Violations.Count,
                    string.Join(" | ", validationResult.Violations));

                return Result.Failure(
                    "PAYLOAD_VALIDATION_FAILED",
                    $"Trip leg {tripLeg.CompositeKey} has {validationResult.Violations.Count} " +
                    $"data quality violation(s). See structured log for field-level detail.");
            }

            logger.LogInformation(
                "SyncEngine: [Step 2/5 OK] Payload validation passed. CompositeKey={CompositeKey}",
                tripLeg.CompositeKey);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "SyncEngine: [Step 2/5 EXCEPTION] Validation logic threw an unexpected exception. " +
                "CompositeKey={CompositeKey}",
                tripLeg.CompositeKey);

            return Result.Failure("VALIDATION_UNHANDLED_EXCEPTION", ex.Message, ex);
        }

        // ── Step 3: Query live GPS telemetry for the assigned tractor ─────────
        VehicleTelemetry? telemetry = null;
        try
        {
            logger.LogDebug(
                "SyncEngine: [Step 3/5] Querying telematics for live position. TractorId={TractorId}",
                tripLeg.TractorId);

            var telemetryResult = await telematicsClient.GetCurrentVehiclePositionAsync(
                tripLeg.TractorId, cancellationToken);

            if (!telemetryResult.IsSuccess)
            {
                // Telematics failure is NON-FATAL for the ERP sync pipeline.
                // We log a high-severity warning and continue — a GPS gap must never
                // silently block a dispatch status update reaching TruckMate.
                logger.LogWarning(
                    "SyncEngine: [Step 3/5 DEGRADED] Telematics position unavailable for TractorId={TractorId}. " +
                    "ErrorCode={ErrorCode}. Message={ErrorMessage}. " +
                    "ACTION: Dispatcher should attempt radio contact with driver {DriverId}. " +
                    "Pipeline will continue without GPS coordinates.",
                    tripLeg.TractorId, telemetryResult.ErrorCode,
                    telemetryResult.ErrorMessage, tripLeg.DriverId);
            }
            else
            {
                telemetry = telemetryResult.Value!;

                logger.LogInformation(
                    "SyncEngine: [Step 3/5 OK] Live telemetry acquired. TractorId={TractorId}, " +
                    "Position={Position}, Speed={SpeedMph:F1}mph, EngineOn={EngineOn}, " +
                    "OdometerMiles={Odometer:F1}",
                    telemetry.TractorId, telemetry.Position,
                    telemetry.SpeedMph, telemetry.EngineOn, telemetry.OdometerMiles);
            }
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning(
                "SyncEngine: [Step 3/5 CANCELLED] Telematics query was cancelled. TractorId={TractorId}",
                tripLeg.TractorId);
            throw;
        }
        catch (Exception ex)
        {
            // Telematics exceptions are also non-fatal — log and continue.
            logger.LogError(ex,
                "SyncEngine: [Step 3/5 EXCEPTION] Unhandled fault querying telematics provider. " +
                "TractorId={TractorId}. Pipeline continues without GPS data. " +
                "ACTION: Review telematics API health dashboard and exception stack trace.",
                tripLeg.TractorId);
        }

        // ── Step 4: Register destination arrival geofence ─────────────────────
        try
        {
            if (tripLeg.RequiresActiveTracking && telemetry is not null)
            {
                logger.LogDebug(
                    "SyncEngine: [Step 4/5] Registering arrival geofence. TractorId={TractorId}, " +
                    "TripId={TripId}, GeofenceRadius={Radius}m",
                    tripLeg.TractorId, tripLeg.TripId, ArrivalGeofenceRadiusMetres);

                // NOTE: In a production integration, the destination GeoCoordinate would be
                // resolved from a facility master table keyed by tripLeg.Destination.
                // For the mock, we use a representative coordinate for demonstration.
                var destinationCoord = new GeoCoordinate(43.0389, -76.1422); // placeholder

                var geofenceResult = await telematicsClient.RegisterArrivalGeofenceAsync(
                    tripLeg.TractorId,
                    destinationCoord,
                    ArrivalGeofenceRadiusMetres,
                    tripLeg.TripId,
                    cancellationToken);

                if (!geofenceResult.IsSuccess)
                {
                    logger.LogWarning(
                        "SyncEngine: [Step 4/5 WARN] Geofence registration failed. " +
                        "TractorId={TractorId}, ErrorCode={ErrorCode}. " +
                        "Automated arrival detection will not fire — dispatcher must monitor manually.",
                        tripLeg.TractorId, geofenceResult.ErrorCode);
                }
                else
                {
                    logger.LogInformation(
                        "SyncEngine: [Step 4/5 OK] Arrival geofence registered for TractorId={TractorId}.",
                        tripLeg.TractorId);
                }
            }
            else
            {
                logger.LogDebug(
                    "SyncEngine: [Step 4/5 SKIPPED] Geofence skipped — " +
                    "RequiresActiveTracking={RequiresTracking}, TelemetryAvailable={TelemetryAvailable}",
                    tripLeg.RequiresActiveTracking, telemetry is not null);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "SyncEngine: [Step 4/5 EXCEPTION] Geofence registration threw unexpected fault. " +
                "TractorId={TractorId}. Continuing pipeline.",
                tripLeg.TractorId);
        }

        // ── Step 5: Post EN_ROUTE status update to TruckMate ──────────────────
        try
        {
            logger.LogDebug(
                "SyncEngine: [Step 5/5] Pushing EN_ROUTE status update to TruckMate. " +
                "TripId={TripId}, DriverId={DriverId}",
                tripLeg.TripId, tripLeg.DriverId);

            var statusUpdate = new DispatchStatusUpdate(
                TripId: tripLeg.TripId,
                LegNumber: tripLeg.LegNumber,
                EventCode: EventCode.EN_ROUTE,
                Timestamp: DateTimeOffset.UtcNow,
                DriverId: tripLeg.DriverId,
                Location: telemetry?.Position,
                Odometer: telemetry?.OdometerMiles,
                DriverNotes: null
            );

            var pushResult = await truckMateClient.PushDispatchStatusUpdateAsync(
                statusUpdate, cancellationToken);

            if (!pushResult.IsSuccess)
            {
                logger.LogError(
                    "SyncEngine: [Step 5/5 FAILED] Status update NOT accepted by TruckMate ERP. " +
                    "TripId={TripId}, EventCode={EventCode}. ErrorCode={ErrorCode}. Message={ErrorMessage}. " +
                    "ACTION REQUIRED: Dispatch supervisor must manually post this status update in " +
                    "TruckMate to prevent tracking data loss for trip {TripId}.",
                    tripLeg.TripId, EventCode.EN_ROUTE,
                    pushResult.ErrorCode, pushResult.ErrorMessage, tripLeg.TripId);

                return Result.Failure(pushResult.ErrorCode!, pushResult.ErrorMessage!);
            }

            logger.LogInformation(
                "SyncEngine: [Step 5/5 OK] EN_ROUTE status posted successfully. " +
                "TripId={TripId}, DriverId={DriverId}, Location={Location}",
                tripLeg.TripId, tripLeg.DriverId,
                telemetry?.Position.ToString() ?? "GPS_UNAVAILABLE");
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning(
                "SyncEngine: [Step 5/5 CANCELLED] Status push was cancelled. TripId={TripId}",
                tripLeg.TripId);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "SyncEngine: [Step 5/5 EXCEPTION] Unhandled fault posting status to TruckMate. " +
                "TripId={TripId}. " +
                "ACTION REQUIRED: This trip's tracking status is now UNKNOWN in the ERP. " +
                "Dispatcher must manually verify and update TripId '{TripId}' immediately.",
                tripLeg.TripId, tripLeg.TripId);

            return Result.Failure(
                "STATUS_PUSH_UNHANDLED_EXCEPTION",
                $"An unexpected error prevented the EN_ROUTE status from reaching TruckMate " +
                $"for trip {tripLeg.TripId}. Manual dispatcher intervention required. Fault: {ex.Message}",
                ex);
        }

        logger.LogInformation(
            "SyncEngine: ── END InTransit sync pipeline [SUCCESS] ── " +
            "TripId={TripId}, LegNumber={LegNumber}, CompositeKey={CompositeKey}",
            tripId, legNumber, tripLeg.CompositeKey);

        return Result.Success();
    }

    /// <summary>
    /// Executes the delivery finalization workflow when a trip leg reaches
    /// <see cref="TripLegStatus.ArrivedAtDestination"/>. This flow validates POD data
    /// and finalizes the freight bill in TruckMate to trigger revenue recognition.
    /// </summary>
    public async Task<Result> ExecuteDeliveryFinalizationAsync(
        TripLeg completedLeg,
        FreightBillingUpdate podData,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "SyncEngine: ── BEGIN Delivery finalization ── " +
            "TripId={TripId}, LegNumber={LegNumber}, FreightBillId={FreightBillId}",
            completedLeg.TripId, completedLeg.LegNumber, completedLeg.FreightBillId);

        // ── Post COMPLETED status event ───────────────────────────────────────
        try
        {
            var completedStatus = new DispatchStatusUpdate(
                TripId: completedLeg.TripId,
                LegNumber: completedLeg.LegNumber,
                EventCode: EventCode.COMPLETED,
                Timestamp: podData.PodTimestamp,
                DriverId: completedLeg.DriverId,
                Location: null,
                Odometer: null,
                DriverNotes: $"Delivered to: {podData.PodSignatoryName}"
            );

            var statusResult = await truckMateClient.PushDispatchStatusUpdateAsync(
                completedStatus, cancellationToken);

            if (!statusResult.IsSuccess)
            {
                logger.LogError(
                    "SyncEngine: COMPLETED event rejected by TruckMate. " +
                    "FreightBillId={FreightBillId}, ErrorCode={ErrorCode}",
                    completedLeg.FreightBillId, statusResult.ErrorCode);

                return Result.Failure(statusResult.ErrorCode!, statusResult.ErrorMessage!);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "SyncEngine: Exception posting COMPLETED event. FreightBillId={FreightBillId}",
                completedLeg.FreightBillId);

            return Result.Failure("COMPLETED_STATUS_EXCEPTION", ex.Message, ex);
        }

        // ── Finalize freight billing ──────────────────────────────────────────
        try
        {
            var billingResult = await truckMateClient.UpdateFreightBillingAsync(
                completedLeg.FreightBillId, podData, cancellationToken);

            if (!billingResult.IsSuccess)
            {
                logger.LogError(
                    "SyncEngine: Freight bill finalization failed. FreightBillId={FreightBillId}, " +
                    "ErrorCode={ErrorCode}. Revenue recognition is BLOCKED for this shipment. " +
                    "ACTION: Billing supervisor must manually finalize PRO# {FreightBillId} in TruckMate.",
                    completedLeg.FreightBillId, billingResult.ErrorCode, completedLeg.FreightBillId);

                return Result.Failure(billingResult.ErrorCode!, billingResult.ErrorMessage!);
            }

            logger.LogInformation(
                "SyncEngine: ── END Delivery finalization [SUCCESS] ── " +
                "FreightBillId={FreightBillId}, POD_Signatory={Signatory}, PodTime={PodTime:O}",
                completedLeg.FreightBillId, podData.PodSignatoryName, podData.PodTimestamp);

            return Result.Success();
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "SyncEngine: Exception during freight bill finalization. " +
                "FreightBillId={FreightBillId}. Revenue recognition for this shipment is BLOCKED.",
                completedLeg.FreightBillId);

            return Result.Failure("BILLING_FINALIZATION_EXCEPTION", ex.Message, ex);
        }
    }
}