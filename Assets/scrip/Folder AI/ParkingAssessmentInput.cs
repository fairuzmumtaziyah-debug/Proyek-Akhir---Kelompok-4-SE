
using UnityEngine;

public class ParkingAssessmentInput : MonoBehaviour
{
    [Header("Referensi Assessment")]
    public ParkingAssessmentController assessmentController;

    private void Update()
    {
        if (assessmentController == null)
            return;

        // Cancel Assessment
        if (Input.GetKeyDown(KeyCode.C))
        {
            assessmentController.CancelAssessment();
            Debug.Log("Keyboard: Cancel Assessment");
        }

        // Reset Assessment
        if (Input.GetKeyDown(KeyCode.R))
        {
            assessmentController.ResetAssessment();
            Debug.Log("Keyboard: Reset Assessment");
        }

        // Resume Assessment
        if (Input.GetKeyDown(KeyCode.N))
        {
            assessmentController.ResumeAssessment();
            Debug.Log("Keyboard: Resume Assessment");
        }

        // Return to AI
        if (Input.GetKeyDown(KeyCode.M))
        {
            assessmentController.ReturnToAI();
            Debug.Log("Keyboard: Return to AI");
        }
    }
}