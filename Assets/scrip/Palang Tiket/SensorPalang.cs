using UnityEngine;

public class SensorPalang : MonoBehaviour
{
    public PalangParkir targetPalang;

    [Header("Audio Settings")]
    public AudioSource audioSource;
    public AudioClip objectEnterSound;
    public AudioClip objectExitSound;

    private bool isPlaying = false;

    private void PlaySound(AudioClip clip)
    {
        if (isPlaying || clip == null || audioSource == null)
            return;

        audioSource.clip = clip;
        audioSource.Play();

        isPlaying = true;
    }

    private void Update()
    {
        if (isPlaying && !audioSource.isPlaying)
        {
            isPlaying = false;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (targetPalang != null)
            targetPalang.VehicleEntered();

        PlaySound(objectEnterSound);
    }

    private void OnTriggerExit(Collider other)
    {
        if (targetPalang != null)
            targetPalang.VehicleExited();

        PlaySound(objectExitSound);
    }
}