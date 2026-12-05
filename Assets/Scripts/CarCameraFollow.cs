
using UnityEngine;

public class CarCameraFollow : MonoBehaviour
{
    public Transform target;

    public float distance = 7f;
    public float height = 4f;
    public float smoothSpeed = 5f;
    public float lookHeight = 1.5f;

    void LateUpdate()
    {
        if (target == null) return;

        Vector3 desiredPosition =
            target.position
            - target.right * distance
            + Vector3.up * height;

        transform.position = Vector3.Lerp(
            transform.position,
            desiredPosition,
            smoothSpeed * Time.deltaTime
        );

        transform.LookAt(
            target.position + Vector3.up * lookHeight
        );
    }
}
