
using System.Globalization;
using System.IO;
using UnityEngine;

public class ParkingDatasetCollector : MonoBehaviour
{
    [Header("Data Source")]
    public AlignmentReader dataSource;

    [Header("Collection Settings")]
    public bool requireStableTracking = true;

    private string filePath;

    private AlignmentReading latestReading;

    private bool hasReading;
    private bool trackingAvailable;
    private bool trackingDegraded;

    private int totalSamples;

    private void OnEnable()
    {
        if (dataSource != null)
        {
            dataSource.ReadingAvailable += HandleReading;
            dataSource.TrackingStatusChanged += HandleTrackingStatus;
        }
    }

    private void OnDisable()
    {
        if (dataSource != null)
        {
            dataSource.ReadingAvailable -= HandleReading;
            dataSource.TrackingStatusChanged -= HandleTrackingStatus;
        }
    }

    private void Start()
    {
        filePath = Path.Combine(
            Application.persistentDataPath,
            "ParkingDataset.csv"
        );

        if (!File.Exists(filePath))
        {
            File.WriteAllText(
                filePath,
                "offset_x,offset_z,angle_error,boundary_violation,label\n"
            );
        }

        // Ambil status aktual dari sumber data.
        if (dataSource != null)
        {
            bool available =
                dataSource.CurrentTrackingState !=
                AlignmentReader.TrackingState.Lost;

            bool degraded =
                dataSource.CurrentTrackingState ==
                AlignmentReader.TrackingState.Degraded;

            HandleTrackingStatus(available, degraded);
        }

        Debug.Log("Dataset tersimpan di: " + filePath);
    }

    // ==========================================
    // RECEIVE MEASUREMENT
    // ==========================================

    private void HandleReading(AlignmentReading reading)
    {
        if (!trackingAvailable)
            return;

        if (requireStableTracking && trackingDegraded)
            return;

        latestReading = reading;
        hasReading = true;
    }

    // ==========================================
    // RECEIVE TRACKING STATUS
    // ==========================================

    private void HandleTrackingStatus(
        bool available,
        bool degraded
    )
    {
        trackingAvailable = available;
        trackingDegraded = available && degraded;

        // Data lama tidak boleh digunakan ketika
        // tracking hilang atau kualitasnya menurun.
        if (!trackingAvailable ||
            (requireStableTracking && trackingDegraded))
        {
            hasReading = false;
        }

        if (!trackingAvailable)
        {
            Debug.LogWarning(
                "Dataset Collector: Tracking Lost. Penyimpanan dinonaktifkan."
            );
        }
        else if (trackingDegraded)
        {
            Debug.LogWarning(
                "Dataset Collector: Tracking Degraded."
            );
        }
        else
        {
            Debug.Log(
                "Dataset Collector: Tracking Stable."
            );
        }
    }

    // ==========================================
    // INPUT
    // ==========================================

    private void Update()
    {
        if (!hasReading)
            return;

        if (!trackingAvailable)
            return;

        if (requireStableTracking && trackingDegraded)
            return;

        if (Input.GetKeyDown(KeyCode.F6))
            SaveSample(0);

        if (Input.GetKeyDown(KeyCode.F7))
            SaveSample(1);

        if (Input.GetKeyDown(KeyCode.F8))
            SaveSample(2);
    }

    // ==========================================
    // SAVE DATASET
    // ==========================================

    private void SaveSample(int label)
    {
        if (!hasReading ||
            !trackingAvailable ||
            (requireStableTracking && trackingDegraded))
        {
            Debug.LogWarning(
                "Data tidak disimpan: tracking belum stabil."
            );

            return;
        }

        if (label < 0 || label > 2)
        {
            Debug.LogWarning("Label dataset tidak valid!");
            return;
        }

        if (!IsValidReading(latestReading))
        {
            Debug.LogWarning(
                "Data tidak valid dan tidak dapat disimpan."
            );

            hasReading = false;
            return;
        }

        string boundary =
            latestReading.boundaryViolation ? "1" : "0";

        string row =
            latestReading.offsetX.ToString(
                "F4", CultureInfo.InvariantCulture
            ) + "," +

            latestReading.offsetZ.ToString(
                "F4", CultureInfo.InvariantCulture
            ) + "," +

            latestReading.angleError.ToString(
                "F4", CultureInfo.InvariantCulture
            ) + "," +

            boundary + "," +
            label + "\n";

        try
        {
            File.AppendAllText(filePath, row);

            totalSamples++;

            string category = GetCategory(label);

            Debug.Log(
                "DATA TERSIMPAN | " +
                category +
                " | Total: " +
                totalSamples +
                " | " +
                row.Trim()
            );

            // Satu tombol hanya menyimpan satu sampel.
            hasReading = false;
        }
        catch (IOException e)
        {
            Debug.LogError(
                "Gagal menyimpan dataset: " + e.Message
            );
        }
    }

    // ==========================================
    // DATA VALIDATION
    // ==========================================

    private bool IsValidReading(AlignmentReading reading)
    {
        return IsFinite(reading.offsetX) &&
               IsFinite(reading.offsetZ) &&
               IsFinite(reading.angleError) &&
               reading.angleError >= 0f &&
               reading.angleError <= 180f;
    }

    private bool IsFinite(float value)
    {
        return !float.IsNaN(value) &&
               !float.IsInfinity(value);
    }

    // ==========================================
    // LABEL CATEGORY
    // ==========================================

    private string GetCategory(int label)
    {
        switch (label)
        {
            case 0:
                return "Rapi";

            case 1:
                return "Kurang Rapi";

            case 2:
                return "Tidak Rapi";

            default:
                return "Tidak Diketahui";
        }
    }
}