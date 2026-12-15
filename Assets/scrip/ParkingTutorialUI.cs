using UnityEngine;
using UnityEngine.UI;

public class ParkingTutorialUI : MonoBehaviour
{
    public Camera playerCamera;
    public Button startButton;
    public float maxDistance = 3f;
    public float minAngle = 2f;

    private Vector3[] corners = new Vector3[4];

    void Update()
    {
        if (playerCamera == null || startButton == null)
            return;

        RectTransform rect = startButton.GetComponent<RectTransform>();
        rect.GetWorldCorners(corners);

        Vector3 eye = playerCamera.transform.position;
        Vector3 center = (corners[0] + corners[2]) / 2f;

        float distance = Vector3.Distance(eye, center);

        Vector3 bottom = (corners[0] + corners[3]) / 2f;
        Vector3 top = (corners[1] + corners[2]) / 2f;
        Vector3 left = (corners[0] + corners[1]) / 2f;
        Vector3 right = (corners[2] + corners[3]) / 2f;

        float verticalAngle = Vector3.Angle(top - eye, bottom - eye);
        float horizontalAngle = Vector3.Angle(left - eye, right - eye);

        startButton.interactable =
            distance <= maxDistance &&
            verticalAngle >= minAngle &&
            horizontalAngle >= minAngle;
    }

    public void StartSimulation()
    {
        if (startButton.interactable)
        {
            gameObject.SetActive(false);
        }
    }
}