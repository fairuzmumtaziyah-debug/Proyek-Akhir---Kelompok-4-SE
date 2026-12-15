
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

    [Header("Ukuran Slot")]
    public float slotWidth = 2.9f;
    public float slotLength = 5.8f;

    [Header("Hasil Pembacaan")]
    public float offset_x;
    public float offset_z;
    public float angle_error;
    public bool boundary_violation;

    private float nextLogTime;

    void Update()
    {
        if (carRoot == null ||
            bodyCollider == null ||
            parkingSlot == null)
        {
            return;
        }

        // Menghitung posisi pusat mobil
        Vector3 carCenterWorld =
            bodyCollider.transform.TransformPoint(
                bodyCollider.center
            );

        Vector3 localPosition =
            parkingSlot.InverseTransformPoint(carCenterWorld);

        offset_x = localPosition.x;
        offset_z = localPosition.z;

        // Menghitung sudut mobil
        Vector3 carForward = Vector3.ProjectOnPlane(
            carRoot.forward, Vector3.up
        );

        Vector3 slotForward = Vector3.ProjectOnPlane(
            parkingSlot.forward, Vector3.up
        );

        angle_error = Mathf.Min(
            Vector3.Angle(carForward, slotForward),
            180f - Vector3.Angle(carForward, slotForward)
        );

        // Memeriksa batas parkir
        boundary_violation = CheckBoundary();

        // Memperbarui dashboard
        UpdateDashboard();

        // Mengirim data ke controller
        if (assessmentController != null)
        {
            assessmentController.ProcessReading(
                offset_x,
                offset_z,
                angle_error,
                boundary_violation
            );
        }

        // Debug log setiap satu detik
        if (Time.time >= nextLogTime)
        {
            Debug.Log(
                $"OFFSET X: {offset_x:F2} | " +
                $"OFFSET Z: {offset_z:F2} | " +
                $"ANGLE: {angle_error:F2} | " +
                $"BOUNDARY: {boundary_violation}"
            );

            nextLogTime = Time.time + 1f;
        }
    }

    // ==========================================
    // UPDATE DASHBOARD
    // ==========================================

    void UpdateDashboard()
    {
        if (offsetXText != null)
            offsetXText.text = $"OFFSET X : {offset_x:F2} m";

        if (offsetZText != null)
            offsetZText.text = $"OFFSET Z : {offset_z:F2} m";

        if (angleText != null)
            angleText.text = $"ANGLE ERROR : {angle_error:F2}°";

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
