using UnityEngine;

public class TombolPalang : MonoBehaviour
{
    [Header("Target Palang")]
    [SerializeField] private PalangParkir targetPalang;

    [Header("Animasi Tombol")]
    [SerializeField] private Animation animasi;
    [SerializeField] private AnimationClip clipTombol;

    private void OnMouseDown()
    {
        if (targetPalang != null)
            targetPalang.OpenBarrier();

        if (animasi != null && clipTombol != null)
            animasi.Play(clipTombol.name);
    }
}