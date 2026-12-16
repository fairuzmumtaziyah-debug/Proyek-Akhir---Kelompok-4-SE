
using UnityEngine;

public class PalangParkir : MonoBehaviour
{
    [Header("Animator Settings")]
    public Animator barrierAnimator;

    [Header("Animation Triggers")]
    public string openTrigger = "Open";
    public string closeTrigger = "Close";

    // System States
    private bool vehicleDetected = false;
    private bool isOpen = false;

    // Dipanggil ketika tombol diklik
    public void OpenBarrier()
    {
        // Palang hanya bisa dibuka jika objek terdeteksi
        if (!vehicleDetected || isOpen)
            return;

        isOpen = true;

        barrierAnimator.ResetTrigger(closeTrigger);
        barrierAnimator.SetTrigger(openTrigger);
    }

    // Dipanggil ketika objek memasuki sensor
    public void VehicleEntered()
    {
        vehicleDetected = true;
    }

    // Dipanggil ketika objek keluar dari sensor
    public void VehicleExited()
    {
        vehicleDetected = false;

        // Tutup palang jika sedang terbuka
        if (isOpen)
        {
            CloseBarrier();
        }
    }

    private void CloseBarrier()
    {
        if (!isOpen)
            return;

        isOpen = false;

        barrierAnimator.ResetTrigger(openTrigger);
        barrierAnimator.SetTrigger(closeTrigger);
    }
}
