
using UnityEngine;

// Integration bridge between Layer 1 (Producer)
// and Layer 2 (Consumer).
public class AssessmentBridge : MonoBehaviour
{
    [Header("Layer 1")]
    public AlignmentReader dataSource;

    [Header("Layer 2")]
    public ParkingAssessmentController assessmentController;

    private AlignmentReader subscribedSource;

    private void OnEnable()
    {
        SubscribeToDataSource();
    }

    private void Start()
    {
        // Retry subscription in case the source was not ready
        // when OnEnable was called.
        SubscribeToDataSource();

        if (dataSource == null)
        {
            Debug.LogWarning(
                "[AssessmentBridge] AlignmentReader belum dihubungkan.",
                this
            );
            return;
        }

        if (assessmentController == null)
        {
            Debug.LogWarning(
                "[AssessmentBridge] ParkingAssessmentController belum dihubungkan.",
                this
            );
            return;
        }

        // Synchronize the initial tracking state.
        SyncTrackingStatus();
    }

    private void OnDisable()
    {
        UnsubscribeFromDataSource();
    }

    private void SubscribeToDataSource()
    {
        if (dataSource == null)
        {
            UnsubscribeFromDataSource();
            return;
        }

        // Avoid duplicate subscriptions.
        if (subscribedSource == dataSource)
            return;

        UnsubscribeFromDataSource();

        subscribedSource = dataSource;

        subscribedSource.ReadingAvailable += HandleReading;
        subscribedSource.TrackingStatusChanged += HandleTrackingStatus;
    }

    private void UnsubscribeFromDataSource()
    {
        if (subscribedSource == null)
            return;

        subscribedSource.ReadingAvailable -= HandleReading;
        subscribedSource.TrackingStatusChanged -= HandleTrackingStatus;

        subscribedSource = null;
    }

    private void SyncTrackingStatus()
    {
        if (dataSource == null || assessmentController == null)
            return;

        AlignmentReader.TrackingState currentState =
            dataSource.CurrentTrackingState;

        bool available =
            currentState != AlignmentReader.TrackingState.Lost;

        bool degraded =
            currentState == AlignmentReader.TrackingState.Degraded;

        assessmentController.SetTrackingStatus(
            available,
            degraded
        );
    }

    private void HandleReading(AlignmentReading reading)
    {
        if (assessmentController == null)
            return;

        // Forward only the values required by Layer 2.
        assessmentController.ProcessReading(
            reading.offsetX,
            reading.offsetZ,
            reading.angleError,
            reading.boundaryViolation
        );
    }

    private void HandleTrackingStatus(bool available, bool degraded)
    {
        if (assessmentController == null)
            return;

        assessmentController.SetTrackingStatus(
            available,
            degraded
        );
    }
}