
using TMPro;
using UnityEngine;

// Presentation component: displays Producer data.
// It does not calculate measurements or make AI decisions.
public class AlignmentReadoutView : MonoBehaviour
{
    [Header("Data Source")]
    public AlignmentReader dataSource;

    [Header("Measurement UI")]
    public TMP_Text offsetXText;
    public TMP_Text offsetZText;
    public TMP_Text angleText;
    public TMP_Text boundaryText;

    [Header("Tracking UI")]
    public TMP_Text trackingReliabilityText;
    public TMP_Text trackingStatusText;

    private AlignmentReader subscribedSource;

    private void OnEnable()
    {
        SubscribeToDataSource();
    }

    private void Start()
    {
        // Retry in case the source was not available during OnEnable.
        SubscribeToDataSource();

        if (dataSource == null)
        {
            Debug.LogWarning(
                "[AlignmentReadoutView] AlignmentReader belum dihubungkan.",
                this
            );
            return;
        }

        // Display the latest available values.
        UpdateMeasurement(new AlignmentReading(
            dataSource.offset_x,
            dataSource.offset_z,
            dataSource.angle_error,
            dataSource.boundary_violation
        ));

        UpdateTracking(
            dataSource.trackingReliability,
            dataSource.CurrentTrackingState
        );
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

        // Prevent duplicate event subscriptions.
        if (subscribedSource == dataSource)
            return;

        UnsubscribeFromDataSource();

        subscribedSource = dataSource;

        subscribedSource.ReadingAvailable += UpdateMeasurement;
        subscribedSource.TrackingUpdated += UpdateTracking;
    }

    private void UnsubscribeFromDataSource()
    {
        if (subscribedSource == null)
            return;

        subscribedSource.ReadingAvailable -= UpdateMeasurement;
        subscribedSource.TrackingUpdated -= UpdateTracking;

        subscribedSource = null;
    }

    private void UpdateMeasurement(AlignmentReading reading)
    {
        if (offsetXText != null)
            offsetXText.text = $"OFFSET X : {reading.offsetX:F2} m";

        if (offsetZText != null)
            offsetZText.text = $"OFFSET Z : {reading.offsetZ:F2} m";

        if (angleText != null)
            angleText.text = $"ANGLE ERROR : {reading.angleError:F2}°";

        if (boundaryText != null)
        {
            boundaryText.text = reading.boundaryViolation
                ? "BOUNDARY : TERLEWATI"
                : "BOUNDARY : AMAN";

            boundaryText.color = reading.boundaryViolation
                ? Color.red
                : Color.green;
        }
    }

    private void UpdateTracking(
        float reliability,
        AlignmentReader.TrackingState state)
    {
        if (trackingReliabilityText != null)
        {
            if (float.IsNaN(reliability) ||
                float.IsInfinity(reliability))
            {
                trackingReliabilityText.text =
                    "TRACKING RELIABILITY: N/A";
            }
            else
            {
                float safeReliability = Mathf.Clamp01(reliability);

                trackingReliabilityText.text =
                    "TRACKING RELIABILITY: " +
                    (safeReliability * 100f).ToString("F1") + "%";
            }
        }

        if (trackingStatusText == null)
            return;

        switch (state)
        {
            case AlignmentReader.TrackingState.Stable:
                trackingStatusText.text = "TRACKING: STABLE";
                trackingStatusText.color = Color.green;
                break;

            case AlignmentReader.TrackingState.Degraded:
                trackingStatusText.text = "TRACKING: DEGRADED";
                trackingStatusText.color = Color.yellow;
                break;

            case AlignmentReader.TrackingState.Lost:
                trackingStatusText.text = "TRACKING: LOST";
                trackingStatusText.color = Color.red;
                break;

            default:
                trackingStatusText.text = "TRACKING: UNKNOWN";
                trackingStatusText.color = Color.gray;
                break;
        }
    }
}