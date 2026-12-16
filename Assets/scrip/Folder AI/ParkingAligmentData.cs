
using UnityEngine;
using TMPro;

public class ParkingAlignmentData : MonoBehaviour
{
    [Header("Referensi Mobil")]
    public Transform carRoot;
    public BoxCollider bodyCollider;

    [Header("Referensi Slot Parkir")]
    public Transform parkingSlot;

    [Header("Referensi AI Controller")]
    public ParkingAssessmentController assessmentController;

    [Header("Referensi UI Dashboard")]
    public TMP_Text offsetXText;
    public TMP_Text offsetZText;
    public TMP_Text angleText;
    public TMP_Text boundaryText;

    [Header("UI Tracking")]
    public TMP_Text trackingReliabilityText;
    public TMP_Text trackingStatusText;

    [Header("Ukuran Slot")]
    public float slotWidth = 2.9f;
    public float slotLength = 5.8f;

    [Header("Hasil Pembacaan")]
    public float offset_x;
    public float offset_z;
    public float angle_error;
    public bool boundary_violation;

    [Header("Tracking Settings")]
    [Range(0f, 1f)]
    public float degradedThreshold = 0.60f;

    [Range(0f, 1f)]
    public float recoveryThreshold = 0.80f;

    [Min(1)]
    public int lostReadingsRequired = 2;

    [Min(1)]
    public int recoveryReadingsRequired = 3;

    [Min(0.1f)]
    public float trackingSampleInterval = 0.5f;

    [Header("Tracking Result")]
    [Range(0f, 1f)]
    public float trackingReliability;

    public enum TrackingState
    {
        Stable,
        Degraded,
        Lost
    }

    public TrackingState CurrentTrackingState { get; private set; }

    private Vector3 previousPosition;
    private Quaternion previousRotation;

    private bool hasPreviousSample;
    private float nextTrackingSampleTime;

    private int lostReadings;
    private int recoveryReadings;

    private float nextLogTime;

    private Rigidbody carRigidbody;

    // ==========================================
    // START
    // ==========================================

    void Start()
    {
        if (carRoot != null)
        {
            carRigidbody = carRoot.GetComponent<Rigidbody>();
        }

        CurrentTrackingState = TrackingState.Lost;
        trackingReliability = 0f;

        UpdateTrackingDashboard();

        // Beri tahu controller bahwa tracking belum tersedia.
        NotifyControllerTrackingState();
    }

    // ==========================================
    // UPDATE
    // ==========================================

    void Update()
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

        // Menghitung posisi pusat mobil.
        Vector3 carCenterWorld =
            bodyCollider.transform.TransformPoint(
                bodyCollider.center
            );

        Vector3 localPosition =
            parkingSlot.InverseTransformPoint(carCenterWorld);

        offset_x = localPosition.x;
        offset_z = localPosition.z;

        // Menghitung sudut mobil.
        Vector3 carForward = Vector3.ProjectOnPlane(
            carRoot.forward,
            Vector3.up
        );

        Vector3 slotForward = Vector3.ProjectOnPlane(
            parkingSlot.forward,
            Vector3.up
        );

        if (carForward.sqrMagnitude < 0.0001f ||
            slotForward.sqrMagnitude < 0.0001f)
        {
            MarkTrackingLost();
            return;
        }

        float angle = Vector3.Angle(
            carForward,
            slotForward
        );

        angle_error = Mathf.Min(angle, 180f - angle);

        // Memeriksa batas parkir.
        boundary_violation = CheckBoundary();

        // Memperbarui dashboard.
        UpdateDashboard();
        UpdateTrackingDashboard();

        // Mengirim data ke controller.
        if (assessmentController != null)
        {
            assessmentController.ProcessReading(
                offset_x,
                offset_z,
                angle_error,
                boundary_violation
            );
        }

        // Debug log.
        if (Time.time >= nextLogTime)
        {
            Debug.Log(
                $"OFFSET X: {offset_x:F2} | " +
                $"OFFSET Z: {offset_z:F2} | " +
                $"ANGLE: {angle_error:F2} | " +
                $"BOUNDARY: {boundary_violation} | " +
                $"TRACKING: {trackingReliability * 100f:F1}%"
            );

            nextLogTime = Time.time + 1f;
        }
    }

    // ==========================================
    // VALIDASI REFERENSI
    // ==========================================

    bool ReferencesAreValid()
    {
        return carRoot != null &&
               bodyCollider != null &&
               parkingSlot != null &&
               carRigidbody != null &&
               carRoot.gameObject.activeInHierarchy &&
               bodyCollider.enabled &&
               parkingSlot.gameObject.activeInHierarchy;
    }

    // ==========================================
    // TRACKING EVALUATION
    // ==========================================

    void EvaluateTracking()
    {
        Vector3 currentPosition = carRoot.position;
        Quaternion currentRotation = carRoot.rotation;

        if (!IsFinite(currentPosition) ||
            !IsFinite(currentRotation))
        {
            MarkTrackingLost();
            return;
        }

        // Pembacaan pertama.
        if (!hasPreviousSample)
        {
            previousPosition = currentPosition;
            previousRotation = currentRotation;

            hasPreviousSample = true;
            trackingReliability = 1f;

            recoveryReadings++;

            UpdateTrackingState();

            return;
        }

        float deltaTime = trackingSampleInterval;

        // Kecepatan berdasarkan perubahan Transform.
        Vector3 observedVelocity =
            (currentPosition - previousPosition) / deltaTime;

        // Kecepatan berdasarkan Rigidbody.
        Vector3 physicsVelocity = carRigidbody.linearVelocity;

        float positionDifference =
            Vector3.Distance(
                observedVelocity,
                physicsVelocity
            );

        // Kecepatan sudut berdasarkan perubahan rotasi.
        float observedAngularSpeed =
            Quaternion.Angle(
                previousRotation,
                currentRotation
            ) / deltaTime;

        // Kecepatan sudut berdasarkan Rigidbody.
        float physicsAngularSpeed =
            carRigidbody.angularVelocity.magnitude *
            Mathf.Rad2Deg;

        float rotationDifference = Mathf.Abs(
            observedAngularSpeed - physicsAngularSpeed
        );

        // Menghitung skor konsistensi.
        float positionScore =
            Mathf.Clamp01(1f - positionDifference / 2f);

        float rotationScore =
            Mathf.Clamp01(1f - rotationDifference / 90f);

        trackingReliability =
            (positionScore + rotationScore) / 2f;

        previousPosition = currentPosition;
        previousRotation = currentRotation;

        UpdateTrackingState();
    }

    // ==========================================
    // HYSTERESIS
    // ==========================================

    void UpdateTrackingState()
    {
        TrackingState previousState = CurrentTrackingState;

        if (trackingReliability < degradedThreshold)
        {
            recoveryReadings = 0;
            lostReadings++;

            if (lostReadings >= lostReadingsRequired)
            {
                CurrentTrackingState = TrackingState.Lost;
            }
            else
            {
                CurrentTrackingState = TrackingState.Degraded;
            }
        }
        else if (trackingReliability >= recoveryThreshold)
        {
            lostReadings = 0;
            recoveryReadings++;

            if (recoveryReadings >= recoveryReadingsRequired)
            {
                CurrentTrackingState = TrackingState.Stable;
            }
        }
        else
        {
            lostReadings = 0;
            recoveryReadings = 0;

            if (CurrentTrackingState == TrackingState.Stable)
            {
                CurrentTrackingState = TrackingState.Degraded;
            }
        }

        UpdateTrackingDashboard();

        // Kirim pemberitahuan jika status berubah.
        if (previousState != CurrentTrackingState)
        {
            NotifyControllerTrackingState();
        }
    }

    // ==========================================
    // TRACKING LOST
    // ==========================================

    void MarkTrackingLost()
    {
        bool wasNotLost =
            CurrentTrackingState != TrackingState.Lost;

        trackingReliability = 0f;
        CurrentTrackingState = TrackingState.Lost;

        hasPreviousSample = false;
        lostReadings = 0;
        recoveryReadings = 0;

        UpdateTrackingDashboard();

        if (wasNotLost)
        {
            NotifyControllerTrackingState();
        }
    }

    // ==========================================
    // NOTIFY CONTROLLER
    // ==========================================

    void NotifyControllerTrackingState()
    {
        if (assessmentController == null)
            return;

        bool available =
            CurrentTrackingState != TrackingState.Lost;

        bool degraded =
            CurrentTrackingState == TrackingState.Degraded;

        assessmentController.SetTrackingStatus(
            available,
            degraded
        );
    }

    // ==========================================
    // TRACKING DASHBOARD
    // ==========================================

    void UpdateTrackingDashboard()
    {
        if (trackingReliabilityText != null)
        {
            trackingReliabilityText.text =
                "TRACKING RELIABILITY: " +
                (trackingReliability * 100f).ToString("F1") + "%";
        }

        if (trackingStatusText != null)
        {
            switch (CurrentTrackingState)
            {
                case TrackingState.Stable:

                    trackingStatusText.text = "TRACKING: STABLE";
                    trackingStatusText.color = Color.green;

                    break;

                case TrackingState.Degraded:

                    trackingStatusText.text = "TRACKING: DEGRADED";
                    trackingStatusText.color = Color.yellow;

                    break;

                case TrackingState.Lost:

                    trackingStatusText.text = "TRACKING: LOST";
                    trackingStatusText.color = Color.red;

                    break;
            }
        }
    }

    // ==========================================
    // VALIDASI ANGKA
    // ==========================================

    bool IsFinite(Vector3 value)
    {
        return IsFinite(value.x) &&
               IsFinite(value.y) &&
               IsFinite(value.z);
    }

    bool IsFinite(Quaternion value)
    {
        return IsFinite(value.x) &&
               IsFinite(value.y) &&
               IsFinite(value.z) &&
               IsFinite(value.w);
    }

    bool IsFinite(float value)
    {
        return !float.IsNaN(value) &&
               !float.IsInfinity(value);
    }

    // ==========================================
    // UPDATE PARKING DASHBOARD
    // ==========================================

    void UpdateDashboard()
    {
        if (offsetXText != null)
        {
            offsetXText.text =
                $"OFFSET X : {offset_x:F2} m";
        }

        if (offsetZText != null)
        {
            offsetZText.text =
                $"OFFSET Z : {offset_z:F2} m";
        }

        if (angleText != null)
        {
            angleText.text =
                $"ANGLE ERROR : {angle_error:F2}°";
        }

        if (boundaryText != null)
        {
            boundaryText.text = boundary_violation
                ? "BOUNDARY : TERLEWATI"
                : "BOUNDARY : AMAN";

            boundaryText.color = boundary_violation
                ? Color.red
                : Color.green;
        }
    }

    // ==========================================
    // CHECK PARKING BOUNDARY
    // ==========================================

    bool CheckBoundary()
    {
        Vector3 halfSize = bodyCollider.size * 0.5f;
        Vector3 center = bodyCollider.center;

        for (int x = -1; x <= 1; x += 2)
        {
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = center + new Vector3(
                    halfSize.x * x,
                    0f,
                    halfSize.z * z
                );

                Vector3 worldCorner =
                    bodyCollider.transform.TransformPoint(corner);

                Vector3 slotCorner =
                    parkingSlot.InverseTransformPoint(worldCorner);

                if (
                    Mathf.Abs(slotCorner.x) > slotWidth / 2f ||
                    Mathf.Abs(slotCorner.z) > slotLength / 2f
                )
                {
                    return true;
                }
            }
        }

        return false;
    }
}