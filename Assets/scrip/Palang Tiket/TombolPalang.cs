using UnityEngine;

public class TombolPalang : MonoBehaviour
{
    [Header("Target Palang")]
    [SerializeField] private PalangParkir targetPalang;

    private void OnMouseDown()
    {
        if (targetPalang != null)
        {
            targetPalang.OpenBarrier();
        }
        else
        {
            Debug.LogWarning("Target Palang belum diisi di Inspector!");
        }
    }
}