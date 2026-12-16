
using UnityEngine;
using TMPro;

public class ParkingAssessmentController : MonoBehaviour
{
    [Header("Referensi AI")]
    public RandomForestParkingAI parkingAI;

    [Header("Dashboard")]
    public TMP_Text predictionText;
    public TMP_Text confidenceText;
    public TMP_Text statusText;

    [Header("Decision Boundary")]
    [Range(0f, 1f)]
    public float minimumConfidence = 0.75f;

    [Header("Decision Stability")]
    [Min(1)]
    public int requiredStableReadings = 3;

    [Min(0.1f)]
    public float readingInterval = 0.5f;

    private float nextReadingTime;

    private int candidatePrediction = -1;
    private int stableReadings = 0;
    private int acceptedPrediction = -1;

    private bool hasAcceptedPrediction = false;
    private bool manualMode = false;

    private bool trackingAvailable = false;
    private bool trackingDegraded = false;

    private bool assessmentCancelled = false;

    public bool HasAcceptedPrediction => hasAcceptedPrediction;
    public int AcceptedPrediction => acceptedPrediction;
    public bool IsAssessmentCancelled => assessmentCancelled;
    public bool IsManualMode => manualMode;

    private void Start()
    {
        // Inisialisasi UI saja.
        // Status tracking ditentukan oleh AssessmentBridge.
        ShowWaiting("MENUNGGU TRACKING");
        UpdateConfidenceDisplay("--");
    }

    // ==========================================
    // TRACKING STATUS
    // ==========================================

    public void SetTrackingStatus(bool available, bool degraded)
    {
        bool wasAvailable = trackingAvailable;
        bool wasDegraded = trackingDegraded;

        trackingAvailable = available;
        trackingDegraded = available && degraded;

        // Tracking hilang.
        if (!trackingAvailable)
        {
            manualMode = false;

            ClearAcceptedPrediction();
            ResetCandidate();

            nextReadingTime = 0f;

            ShowWaiting("TRACKING LOST - PENILAIAN DIBATALKAN");
            UpdateConfidenceDisplay("--");

            ShowStatus(
                "TRACKING LOST - AI DIJEDA",
                Color.red
            );

            if (wasAvailable)
            {
                Debug.LogWarning(
                    "Tracking hilang. Penilaian AI dibatalkan."
                );
            }

            return;
        }

        // Tracking baru pulih.
        if (!wasAvailable)
        {
            manualMode = false;

            ClearAcceptedPrediction();
            ResetCandidate();

            nextReadingTime = 0f;

            UpdateConfidenceDisplay("--");

            if (assessmentCancelled)
            {
                ShowWaiting("PENILAIAN DIBATALKAN");

                ShowStatus(
                    "AI BELUM DILANJUTKAN - TEKAN RESUME",
                    Color.yellow
                );
            }
            else
            {
                ShowWaiting("MENUNGGU PENILAIAN AI");

                if (trackingDegraded)
                {
                    ShowStatus(
                        "TRACKING DEGRADED - AI TETAP AKTIF",
                        Color.yellow
                    );
                }
                else
                {
                    ShowStatus(
                        "TRACKING PULIH - AI AKTIF",
                        Color.green
                    );
                }
            }

            Debug.Log("Tracking kembali tersedia.");
            return;
        }

        // Stable menjadi Degraded.
        if (!wasDegraded && trackingDegraded)
        {
            ShowStatus(
                "TRACKING DEGRADED - AI TETAP AKTIF",
                Color.yellow
            );

            Debug.LogWarning(
                "Tracking mengalami penurunan kualitas."
            );
        }

        // Degraded menjadi Stable.
        if (wasDegraded && !trackingDegraded)
        {
            if (assessmentCancelled)
            {
                ShowStatus(
                    "AI BELUM DILANJUTKAN - TEKAN RESUME",
                    Color.yellow
                );
            }
            else
            {
                ShowStatus(
                    "TRACKING STABLE - AI AKTIF",
                    Color.green
                );
            }

            Debug.Log("Tracking kembali stabil.");
        }
    }

    // ==========================================
    // PROCESS AI READING
    // ==========================================

    public void ProcessReading(
        float offsetX,
        float offsetZ,
        float angleError,
        bool boundaryViolation
    )
    {
        if (!trackingAvailable ||
            manualMode ||
            assessmentCancelled)
        {
            return;
        }

        if (Time.time < nextReadingTime)
            return;

        nextReadingTime = Time.time + readingInterval;

        if (parkingAI == null)
        {
            HandleFailure("AI BELUM TERHUBUNG");
            return;
        }

        if (!parkingAI.ModelLoaded)
        {
            HandleFailure("MODEL AI BELUM SIAP");
            return;
        }

        float boundaryValue =
            boundaryViolation ? 1f : 0f;

        bool success = parkingAI.TryPredict(
            offsetX,
            offsetZ,
            angleError,
            boundaryValue,
            out int prediction,
            out float confidence
        );

        if (!success)
        {
            HandleFailure("PREDIKSI AI GAGAL");
            return;
        }

        UpdateConfidence(confidence);

        // ======================================
        // ACTION BOUNDARY
        // ======================================

        if (confidence < minimumConfidence)
        {
            ResetCandidate();

            // Hasil sebelumnya tidak boleh dianggap
            // sebagai keputusan yang masih berlaku.
            ClearAcceptedPrediction();

            ShowWaiting(
                "CONFIDENCE RENDAH"
            );

            ShowStatus(
                "CONFIDENCE RENDAH - MENUNGGU DATA",
                Color.yellow
            );

            return;
        }

        // ======================================
        // DECISION STABILITY
        // ======================================

        if (prediction == candidatePrediction)
        {
            stableReadings++;
        }
        else
        {
            candidatePrediction = prediction;
            stableReadings = 1;

            // Jika kelas berubah, keputusan lama
            // tidak lagi dianggap sebagai hasil terkini.
            ClearAcceptedPrediction();

            ShowWaiting(
                "MEMERIKSA PENILAIAN BARU"
            );
        }

        ShowStatus(
            "MEMERIKSA KESTABILAN: " +
            stableReadings + "/" +
            requiredStableReadings,
            Color.yellow
        );

        if (stableReadings >= requiredStableReadings)
        {
            AcceptPrediction(prediction);
        }
    }

    // ==========================================
    // ACCEPT DECISION
    // ==========================================

    private void AcceptPrediction(int prediction)
    {
        if (assessmentCancelled ||
            !trackingAvailable ||
            manualMode)
        {
            return;
        }

        acceptedPrediction = prediction;
        hasAcceptedPrediction = true;

        string result = parkingAI.GetLabel(prediction);

        if (predictionText != null)
        {
            predictionText.text = result;
            predictionText.color = GetResultColor(prediction);
        }

        ShowStatus(
            "PENILAIAN AI DITERIMA",
            Color.green
        );

        Debug.Log("=== KEPUTUSAN AI DITERIMA ===");
        Debug.Log("Hasil: " + result);
        Debug.Log("Pembacaan stabil: " + stableReadings);
    }

    // ==========================================
    // CONFIDENCE DISPLAY
    // ==========================================

    private void UpdateConfidence(float confidence)
    {
        UpdateConfidenceDisplay(
            (confidence * 100f).ToString("F1") + "%"
        );
    }

    private void UpdateConfidenceDisplay(string value)
    {
        if (confidenceText != null)
        {
            confidenceText.text =
                "VOTE AGREEMENT: " + value;
        }
    }

    // ==========================================
    // FAILURE HANDLING
    // ==========================================

    private void HandleFailure(string message)
    {
        ResetCandidate();
        ClearAcceptedPrediction();

        ShowWaiting("MENUNGGU PENILAIAN");
        UpdateConfidenceDisplay("--");

        ShowStatus(message, Color.red);

        Debug.LogWarning(message);
    }

    private void ClearAcceptedPrediction()
    {
        hasAcceptedPrediction = false;
        acceptedPrediction = -1;
    }

    private void ResetCandidate()
    {
        candidatePrediction = -1;
        stableReadings = 0;
    }

    // ==========================================
    // MANUAL FALLBACK
    // ==========================================

    // 0 = Rapi
    // 1 = Kurang Rapi
    // 2 = Tidak Rapi

    public void SetManualRapi()
    {
        SetManualAssessment(0);
    }

    public void SetManualKurangRapi()
    {
        SetManualAssessment(1);
    }

    public void SetManualTidakRapi()
    {
        SetManualAssessment(2);
    }

    public void SetManualAssessment(int prediction)
    {
        if (!trackingAvailable)
        {
            ShowStatus(
                "TRACKING BELUM TERSEDIA - MANUAL DIBATALKAN",
                Color.red
            );

            return;
        }

        if (assessmentCancelled)
        {
            ShowStatus(
                "PENILAIAN DIBATALKAN - TEKAN RESUME",
                Color.yellow
            );

            return;
        }

        if (prediction < 0 || prediction > 2)
        {
            Debug.LogWarning(
                "Pilihan penilaian manual tidak valid!"
            );

            return;
        }

        manualMode = true;

        ResetCandidate();

        acceptedPrediction = prediction;
        hasAcceptedPrediction = true;

        string result = GetManualLabel(prediction);

        if (predictionText != null)
        {
            predictionText.text = "MANUAL: " + result;
            predictionText.color = GetResultColor(prediction);
        }

        ShowStatus(
            "PENILAIAN MANUAL AKTIF",
            Color.cyan
        );

        Debug.Log("Penilaian manual: " + result);
    }

    private string GetManualLabel(int prediction)
    {
        switch (prediction)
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

    public void ReturnToAI()
    {
        manualMode = false;
        assessmentCancelled = false;

        ClearAcceptedPrediction();
        ResetCandidate();

        nextReadingTime = 0f;

        UpdateConfidenceDisplay("--");
        ShowWaiting("MENUNGGU PENILAIAN AI");

        if (!trackingAvailable)
        {
            ShowStatus(
                "TRACKING LOST - AI DIJEDA",
                Color.red
            );
        }
        else
        {
            ShowStatus(
                "MODE AI AKTIF",
                Color.green
            );
        }
    }

    // ==========================================
    // CANCEL ASSESSMENT
    // ==========================================

    public void CancelAssessment()
    {
        assessmentCancelled = true;
        manualMode = false;

        ClearAcceptedPrediction();
        ResetCandidate();

        nextReadingTime = 0f;

        UpdateConfidenceDisplay("--");
        ShowWaiting("PENILAIAN DIBATALKAN");

        if (!trackingAvailable)
        {
            ShowStatus(
                "TRACKING LOST - AI DIJEDA",
                Color.red
            );
        }
        else
        {
            ShowStatus(
                "PENILAIAN DIBATALKAN - AI BERHENTI",
                Color.yellow
            );
        }

        Debug.Log(
            "Penilaian dibatalkan oleh pengguna."
        );
    }

    // ==========================================
    // RESUME ASSESSMENT
    // ==========================================

    public void ResumeAssessment()
    {
        if (!trackingAvailable)
        {
            ShowStatus(
                "TRACKING LOST - TIDAK DAPAT RESUME",
                Color.red
            );

            return;
        }

        assessmentCancelled = false;
        manualMode = false;

        ClearAcceptedPrediction();
        ResetCandidate();

        nextReadingTime = 0f;

        UpdateConfidenceDisplay("--");
        ShowWaiting("MENUNGGU PENILAIAN AI");

        if (trackingDegraded)
        {
            ShowStatus(
                "AI DILANJUTKAN - TRACKING DEGRADED",
                Color.yellow
            );
        }
        else
        {
            ShowStatus(
                "AI DILANJUTKAN",
                Color.green
            );
        }

        Debug.Log("Penilaian AI dilanjutkan.");
    }

    // ==========================================
    // RESET ASSESSMENT
    // ==========================================

    public void ResetAssessment()
    {
        assessmentCancelled = false;
        manualMode = false;

        ClearAcceptedPrediction();
        ResetCandidate();

        nextReadingTime = 0f;

        UpdateConfidenceDisplay("--");

        if (!trackingAvailable)
        {
            ShowWaiting("TRACKING LOST");

            ShowStatus(
                "AI DIJEDA - MENUNGGU TRACKING",
                Color.red
            );
        }
        else
        {
            ShowWaiting("MENUNGGU PENILAIAN");

            if (trackingDegraded)
            {
                ShowStatus(
                    "PENILAIAN DIRESET - TRACKING DEGRADED",
                    Color.yellow
                );
            }
            else
            {
                ShowStatus(
                    "PENILAIAN DIRESET",
                    Color.green
                );
            }
        }

        Debug.Log("Penilaian berhasil direset.");
    }

    // ==========================================
    // UI HELPERS
    // ==========================================

    private void ShowWaiting(string message)
    {
        if (predictionText != null)
        {
            predictionText.text = message;
            predictionText.color = Color.white;
        }
    }

    private void ShowStatus(string message, Color color)
    {
        if (statusText != null)
        {
            if (trackingAvailable &&
                trackingDegraded &&
                !message.Contains("TRACKING"))
            {
                message =
                    "TRACKING DEGRADED | " + message;
            }

            statusText.text = message;
            statusText.color = color;
        }
    }

    private Color GetResultColor(int prediction)
    {
        switch (prediction)
        {
            case 0:
                return Color.green;

            case 1:
                return Color.yellow;

            case 2:
                return Color.red;

            default:
                return Color.white;
        }
    }
}