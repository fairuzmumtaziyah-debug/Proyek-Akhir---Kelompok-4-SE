
using UnityEngine;

public class ParkingSensor : MonoBehaviour
{
    public TicketMachine ticketMachine;

    private void OnTriggerEnter(Collider other)
    {
        Rigidbody rb = other.attachedRigidbody;

        if (rb != null &&
            rb.gameObject.CompareTag("Car"))
        {
            ticketMachine.VehicleDetected();
        }
    }
}
