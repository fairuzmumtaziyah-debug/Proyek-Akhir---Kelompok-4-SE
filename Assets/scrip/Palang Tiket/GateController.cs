
using UnityEngine;
using System.Collections;

public class GateController : MonoBehaviour
{
    [Header("Pengaturan Palang")]
    public float openAngle = -85f;
    public float speed = 2f;

    private Quaternion closedRotation;
    private Quaternion openRotation;

    private Coroutine movement;

    void Start()
    {
        closedRotation = transform.localRotation;

        openRotation = closedRotation *
        Quaternion.AngleAxis(
            openAngle,
            Vector3.back
        );
    }

    public void OpenGate()
    {
        MoveGate(openRotation);
    }

    public void CloseGate()
    {
        MoveGate(closedRotation);
    }

    void MoveGate(Quaternion target)
    {
        if (movement != null)
        {
            StopCoroutine(movement);
        }

        movement = StartCoroutine(RotateGate(target));
    }

    IEnumerator RotateGate(Quaternion target)
    {
        while (Quaternion.Angle(
            transform.localRotation, target) > 0.1f)
        {
            transform.localRotation =
                Quaternion.Slerp(
                    transform.localRotation,
                    target,
                    Time.deltaTime * speed
                );

            yield return null;
        }

        transform.localRotation = target;
        movement = null;
    }
}
