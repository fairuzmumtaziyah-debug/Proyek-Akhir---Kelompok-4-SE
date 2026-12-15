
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

    public bool HasAcceptedPrediction => hasAcceptedPrediction;
    public int AcceptedPrediction => acceptedPrediction;

    private void Start()
    {
        ShowWaiting("MENUNGGU PENILAIAN");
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
        if (manualMode)
            return;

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

        float boundaryValue = boundaryViolation ? 1f : 0f;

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

        // Action boundary
        if (confidence < minimumConfidence)
        {
            ResetCandidate();

            ShowStatus(
                "CONFIDENCE RENDAH - MENUNGGU DATA",
                Color.yellow
            );

            return;
        }

        // Decision stability
        if (prediction == candidatePrediction)
        {
            stableReadings++;
        }
        else
        {
            candidatePrediction = prediction;
            stableReadings = 1;
        }

        ShowStatus(
            "MEMERIKSA KESTABILAN: " +
            stableReadings + "/" + requiredStableReadings,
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
        acceptedPrediction = prediction;
        hasAcceptedPrediction = true;

        string result = parkingAI.GetLabel(prediction);

        if (predictionText != null)
        {
            predictionText.text = result;
            predictionText.color = GetResultColor(prediction);
        }

        ShowStatus("PENILAIAN AI DITERIMA", Color.green);

        Debug.Log("=== KEPUTUSAN AI DITERIMA ===");
        Debug.Log("Hasil: " + result);
        Debug.Log("Pembacaan stabil: " + stableReadings);
    }

    // ==========================================
    // CONFIDENCE DISPLAY
    // ==========================================

    private void UpdateConfidence(float confidence)
    {
        if (confidenceText != null)
        {
            confidenceText.text =
                "VOTE AGREEMENT: " +
                (confidence * 100f).ToString("F1") + "%";
        }
    }

    // ==========================================
    // FAILURE HANDLING
    // ==========================================

    private void HandleFailure(string message)
    {
        ResetCandidate();

        hasAcceptedPrediction = false;
        acceptedPrediction = -1;

        ShowWaiting("MENUNGGU PENILAIAN");

        ShowStatus(message, Color.red);

        Debug.LogWarning(message);
    }

    private void ResetCandidate()
    {
        candidatePrediction = -1;
        stableReadings = 0;
    }

    // ==========================================
    // MANUAL FALLBACK
    // ==========================================

    // Hubungkan method ini ke tombol UI Unity.
    // 0 = Rapi, 1 = Kurang Rapi, 2 = Tidak Rapi.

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
        if (prediction < 0 || prediction > 2)
        {
            Debug.LogWarning("Pilihan penilaian manual tidak valid!");
            return;
        }

        manualMode = true;

        ResetCandidate();

        acceptedPrediction = prediction;
        hasAcceptedPrediction = true;

        if (predictionText != null)
        {
            predictionText.text =
                "MANUAL: " + parkingAI.GetLabel(prediction);

            predictionText.color = GetResultColor(prediction);
        }

        ShowStatus("PENILAIAN MANUAL AKTIF", Color.cyan);

        Debug.Log(
            "Penilaian manual: " + parkingAI.GetLabel(prediction)
        );
    }

    // Mengakhiri penilaian manual dan kembali ke AI.
    public void ReturnToAI()
    {
        manualMode = false;

        hasAcceptedPrediction = false;
        acceptedPrediction = -1;

        ResetCandidate();

        nextReadingTime = 0f;

        ShowWaiting("MENUNGGU PENILAIAN AI");
        ShowStatus("MODE AI AKTIF", Color.white);
    }

    // ==========================================
    // RESET
    // ==========================================

    public void ResetAssessment()
    {
        manualMode = false;

        hasAcceptedPrediction = false;
        acceptedPrediction = -1;

        ResetCandidate();

        nextReadingTime = 0f;

        ShowWaiting("MENUNGGU PENILAIAN");
        ShowStatus("PENILAIAN DIRESET", Color.white);

        if (confidenceText != null)
            confidenceText.text = "VOTE AGREEMENT: --";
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