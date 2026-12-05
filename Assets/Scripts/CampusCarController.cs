
using UnityEngine;

public class CampusCarController : MonoBehaviour
{
    [Header("Kecepatan Mobil")]
    public float acceleration = 10f;
    public float maxSpeed = 15f;
    public float reverseSpeed = 7f;
    public float turnSpeed = 90f;

    [Header("Roda")]
    public Transform rodaDepanKanan;
    public Transform rodaDepanKiri;
    public Transform rodaBelakangKanan;
    public Transform rodaBelakangKiri;

    private Rigidbody rb;
    private float speed;
    private float moveInput;
    private float turnInput;
    private float wheelRotation;

    void Start()
    {
        rb = GetComponent<Rigidbody>();

        if (rb == null)
        {
            Debug.LogError("Mobil belum memiliki Rigidbody!");
            enabled = false;
            return;
        }

        rb.constraints = RigidbodyConstraints.FreezeRotationX |
                         RigidbodyConstraints.FreezeRotationZ;

        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    void Update()
    {
        moveInput = Input.GetAxisRaw("Vertical");
        turnInput = Input.GetAxisRaw("Horizontal");

        // Roda depan ikut membelok
        if (rodaDepanKanan)
            rodaDepanKanan.localRotation =
                Quaternion.Euler(0, 0, turnInput * 30f);

        if (rodaDepanKiri)
            rodaDepanKiri.localRotation =
                Quaternion.Euler(0, 0, turnInput * 30f);

        // Putaran roda
        PutarRoda(rodaDepanKanan);
        PutarRoda(rodaDepanKiri);
        PutarRoda(rodaBelakangKanan);
        PutarRoda(rodaBelakangKiri);
    }

    void FixedUpdate()
    {
        float targetSpeed = moveInput >= 0
            ? moveInput * maxSpeed
            : moveInput * -reverseSpeed;

        speed = Mathf.MoveTowards(
            speed,
            targetSpeed,
            acceleration * Time.fixedDeltaTime
        );

        // Mobil maju dan mundur melalui sumbu X
        Vector3 movement = transform.right * speed *
                           Time.fixedDeltaTime;

        rb.MovePosition(rb.position + movement);

        // Mobil belok
        if (Mathf.Abs(speed) > 0.1f)
        {
            float rotation = turnInput * turnSpeed *
                             Mathf.Sign(speed) *
                             Time.fixedDeltaTime;

            rb.MoveRotation(
                rb.rotation * Quaternion.Euler(0, rotation, 0)
            );
        }

        wheelRotation += speed * 100f * Time.fixedDeltaTime;
    }

    void PutarRoda(Transform roda)
    {
        if (roda == null) return;

        roda.Rotate(Vector3.forward, wheelRotation * Time.deltaTime,
                    Space.Self);
    }
}
