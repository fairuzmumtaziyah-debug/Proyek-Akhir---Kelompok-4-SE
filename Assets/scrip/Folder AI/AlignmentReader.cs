
using System;
using UnityEngine;

// Layer 1: produces measurement data and tracking status.
// It does not reference the AI controller or UI.
public class AlignmentReader : MonoBehaviour
{
    [Header("Measurement References")]
    public Transform measuredTransform;
    public BoxCollider measurementCollider;
    public Transform referenceFrame;

    [Header("Reference Bounds")]
    public float referenceWidth = 2.9f;
    public float referenceLength = 5.8f;

    [Header("Latest Measurement")]
    public float offset_x;
    public float offset_z;
    public float angle_error;
    public bool boundary_violation;

    [Header("Tracking Settings")]
    [Range(0f, 1f)] public float degradedThreshold = 0.60f;
    [Range(0f, 1f)] public float recoveryThreshold = 0.80f;
    [Min(1)] public int lostReadingsRequired = 2;
    [Min(1)] public int recoveryReadingsRequired = 3;
    [Min(0.1f)] public float trackingSampleInterval = 0.5f;

    [Header("Tracking Result")]
    [Tooltip("Estimasi konsistensi gerakan Transform dan Rigidbody, bukan akurasi sensor.")]
    [Range(0f, 1f)] public float trackingReliability;

    public enum TrackingState
    {
        Stable,
        Degraded,
        Lost
    }

    public TrackingState CurrentTrackingState { get; private set; }

    public event Action<AlignmentReading> ReadingAvailable;
    public event Action<float, TrackingState> TrackingUpdated;
    public event Action<bool, bool> TrackingStatusChanged;

    private Vector3 previousPosition;
    private Quaternion previousRotation;

    private bool hasPreviousSample;
    private float previousSampleTime;
    private float nextTrackingSampleTime;

    private int lostReadings;
    private int recoveryReadings;

    private Rigidbody measuredRigidbody;

    private void Awake()
    {
        CurrentTrackingState = TrackingState.Lost;
        trackingReliability = 0f;
    }

    private void Start()
    {
        RefreshRigidbodyReference();

        nextTrackingSampleTime = Time.time;

        PublishTrackingUpdate();
        PublishTrackingStatus();
    }

    private void Update()
    {
        if (!ReferencesAreValid())
        {
            MarkTrackingLost();
            return;
        }

        if (Time.time >= nextTrackingSampleTime)
        {
            EvaluateTracking();

            nextTrackingSampleTime =
                Time.time + trackingSampleInterval;
        }

        if (CurrentTrackingState == TrackingState.Lost)
            return;

        CalculateMeasurement();
    }

    // ==========================================
    // REFERENCE VALIDATION
    // ==========================================

    private void RefreshRigidbodyReference()
    {
        measuredRigidbody = null;

        if (measuredTransform != null)
        {
            measuredRigidbody =
                measuredTransform.GetComponent<Rigidbody>();
        }
    }

    private bool ReferencesAreValid()
    {
        return measuredTransform != null &&
               measurementCollider != null &&
               referenceFrame != null &&
               measuredRigidbody != null &&
               measuredTransform.gameObject.activeInHierarchy &&
               measurementCollider.enabled &&
               measurementCollider.gameObject.activeInHierarchy &&
               referenceFrame.gameObject.activeInHierarchy &&
               referenceWidth > 0f &&
               referenceLength > 0f;
    }

    // ==========================================
    // MEASUREMENT CALCULATION
    // ==========================================

    private void CalculateMeasurement()
    {
        Vector3 centerWorld =
            measurementCollider.transform.TransformPoint(
                measurementCollider.center
            );

        Vector3 localPosition =
            referenceFrame.InverseTransformPoint(centerWorld);

        offset_x = localPosition.x;
        offset_z = localPosition.z;

        Vector3 measuredForward =
            Vector3.ProjectOnPlane(
                measuredTransform.forward,
                Vector3.up
            );

        Vector3 referenceForward =
            Vector3.ProjectOnPlane(
                referenceFrame.forward,
                Vector3.up
            );

        if (measuredForward.sqrMagnitude < 0.0001f ||
            referenceForward.sqrMagnitude < 0.0001f)
        {
            MarkTrackingLost();
            return;
        }

        // Arah depan dan belakang dianggap setara.
        float angle = Vector3.Angle(
            referenceForward,
            measuredForward
        );

        angle_error = Mathf.Min(
            angle,
            180f - angle
        );

        boundary_violation = CheckBoundary();

        ReadingAvailable?.Invoke(
            new AlignmentReading(
                offset_x,
                offset_z,
                angle_error,
                boundary_violation
            )
        );
    }

    // ==========================================
    // BOUNDARY CHECK
    // ==========================================

    private bool CheckBoundary()
    {
        Vector3 halfSize =
            measurementCollider.size * 0.5f;

        Vector3 center =
            measurementCollider.center;

        for (int x = -1; x <= 1; x += 2)
        {
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner =
                    center + new Vector3(
                        halfSize.x * x,
                        0f,
                        halfSize.z * z
                    );

                Vector3 worldCorner =
                    measurementCollider.transform.TransformPoint(
                        corner
                    );

                Vector3 localCorner =
                    referenceFrame.InverseTransformPoint(
                        worldCorner
                    );

                if (Mathf.Abs(localCorner.x) >
                        referenceWidth / 2f ||
                    Mathf.Abs(localCorner.z) >
                        referenceLength / 2f)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // ==========================================
    // TRACKING EVALUATION
    // ==========================================

    private void EvaluateTracking()
    {
        Vector3 currentPosition =
            measuredTransform.position;

        Quaternion currentRotation =
            measuredTransform.rotation;

        float currentTime = Time.time;

        if (!IsFinite(currentPosition) ||
            !IsFinite(currentRotation))
        {
            MarkTrackingLost();
            return;
        }

        if (!hasPreviousSample)
        {
            previousPosition = currentPosition;
            previousRotation = currentRotation;
            previousSampleTime = currentTime;

            hasPreviousSample = true;

            trackingReliability = 1f;
            recoveryReadings = 1;

            UpdateTrackingState();
            return;
        }

        float deltaTime = Mathf.Max(
            currentTime - previousSampleTime,
            0.0001f
        );

        Vector3 observedVelocity =
            (currentPosition - previousPosition) /
            deltaTime;

        Vector3 physicsVelocity =
            measuredRigidbody.linearVelocity;

        float positionDifference =
            Vector3.Distance(
                observedVelocity,
                physicsVelocity
            );

        float observedAngularSpeed =
            Quaternion.Angle(
                previousRotation,
                currentRotation
            ) / deltaTime;

        float physicsAngularSpeed =
            measuredRigidbody.angularVelocity.magnitude *
            Mathf.Rad2Deg;

        float rotationDifference =
            Mathf.Abs(
                observedAngularSpeed -
                physicsAngularSpeed
            );

        float positionScore =
            Mathf.Clamp01(
                1f - positionDifference / 2f
            );

        float rotationScore =
            Mathf.Clamp01(
                1f - rotationDifference / 90f
            );

        trackingReliability =
            (positionScore + rotationScore) / 2f;

        previousPosition = currentPosition;
        previousRotation = currentRotation;
        previousSampleTime = currentTime;

        UpdateTrackingState();
    }

    // ==========================================
    // TRACKING STATE MANAGEMENT
    // ==========================================

    private void UpdateTrackingState()
    {
        TrackingState previousState =
            CurrentTrackingState;

        if (trackingReliability < degradedThreshold)
        {
            recoveryReadings = 0;
            lostReadings++;

            CurrentTrackingState =
                lostReadings >= lostReadingsRequired
                ? TrackingState.Lost
                : TrackingState.Degraded;
        }
        else if (trackingReliability >= recoveryThreshold)
        {
            lostReadings = 0;
            recoveryReadings++;

            if (recoveryReadings >= recoveryReadingsRequired)
            {
                CurrentTrackingState =
                    TrackingState.Stable;
            }
        }
        else
        {
            lostReadings = 0;
            recoveryReadings = 0;

            if (CurrentTrackingState == TrackingState.Stable)
            {
                CurrentTrackingState =
                    TrackingState.Degraded;
            }
        }

        PublishTrackingUpdate();

        if (previousState != CurrentTrackingState)
        {
            PublishTrackingStatus();
        }
    }

    // ==========================================
    // TRACKING LOST
    // ==========================================

    private void MarkTrackingLost()
    {
        bool stateChanged =
            CurrentTrackingState != TrackingState.Lost;

        trackingReliability = 0f;

        CurrentTrackingState =
            TrackingState.Lost;

        hasPreviousSample = false;

        lostReadings = 0;
        recoveryReadings = 0;

        PublishTrackingUpdate();

        if (stateChanged)
        {
            PublishTrackingStatus();
        }
    }

    // ==========================================
    // EVENT PUBLISHING
    // ==========================================

    private void PublishTrackingUpdate()
    {
        TrackingUpdated?.Invoke(
            trackingReliability,
            CurrentTrackingState
        );
    }

    private void PublishTrackingStatus()
    {
        bool available =
            CurrentTrackingState != TrackingState.Lost;

        bool degraded =
            CurrentTrackingState == TrackingState.Degraded;

        TrackingStatusChanged?.Invoke(
            available,
            degraded
        );
    }

    // ==========================================
    // FINITE VALUE VALIDATION
    // ==========================================

    private bool IsFinite(Vector3 v)
    {
        return IsFinite(v.x) &&
               IsFinite(v.y) &&
               IsFinite(v.z);
    }

    private bool IsFinite(Quaternion q)
    {
        return IsFinite(q.x) &&
               IsFinite(q.y) &&
               IsFinite(q.z) &&
               IsFinite(q.w);
    }

    private bool IsFinite(float v)
    {
        return !float.IsNaN(v) &&
               !float.IsInfinity(v);
    }
}