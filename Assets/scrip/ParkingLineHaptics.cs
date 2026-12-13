using UnityEngine;

/// <summary>
/// Pasang di objek root mobil. Setiap frame mengecek apakah ada roda yang berada di atas
/// garis parkir di dekatnya, lalu menyalakan/mematikan warna merah pada garis tersebut.
/// </summary>
public class ParkingLineHaptics : MonoBehaviour
{
    [Header("Titik pengecekan")]
    [Tooltip("Kosongkan untuk mengambil semua WheelCollider anak mobil secara otomatis")]
    public WheelCollider[] wheels;
    [Tooltip("Kelonggaran selebar ban (m). Naikkan jika garis terasa telat merah.")]
    public float tireMargin = 0.1f;
    [Tooltip("Hanya garis dalam radius ini yang dicek (hemat performa)")]
    public float checkRadius = 12f;

    [Header("Umpan balik tambahan (opsional)")]
    [Tooltip("Suara 'gemuruh'/beep (Loop = on). Diputar selama ada roda di garis.")]
    public AudioSource warningAudio;
    public bool showWarningText = true;

    public bool OnLine { get; private set; }

    Vector3[] wheelPos;

    void Start()
    {
        // Start dipakai (bukan Awake) karena WheelCollider bisa dibuat otomatis oleh
        // script kontrol mobil di Awake.
        if (wheels == null || wheels.Length == 0)
            wheels = GetComponentsInChildren<WheelCollider>();

        if (wheels.Length == 0)
            Debug.LogWarning("ParkingLineHaptics: WheelCollider tidak ditemukan di mobil ini.");

        wheelPos = new Vector3[wheels.Length];
    }

    void LateUpdate()
    {
        if (wheels == null || wheels.Length == 0) return;

        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null) { wheelPos[i] = transform.position; continue; }
            wheels[i].GetWorldPose(out wheelPos[i], out _);
        }

        float r2 = checkRadius * checkRadius;
        bool any = false;

        for (int i = 0; i < ParkingLine.All.Count; i++)
        {
            ParkingLine line = ParkingLine.All[i];

            if ((line.transform.position - transform.position).sqrMagnitude > r2)
            {
                line.SetViolated(false);
                continue;
            }

            bool hit = false;
            for (int w = 0; w < wheelPos.Length && !hit; w++)
                hit = line.IsPointOnLine(wheelPos[w], tireMargin);

            line.SetViolated(hit);
            any |= hit;
        }

        OnLine = any;

        if (warningAudio != null)
        {
            if (any && !warningAudio.isPlaying) warningAudio.Play();
            else if (!any && warningAudio.isPlaying) warningAudio.Stop();
        }
    }

    void OnGUI()
    {
        if (!showWarningText || !OnLine) return;
        GUI.color = Color.red;
        GUI.Label(new Rect(Screen.width / 2f - 150, 40, 300, 30),
                  "Garis terinjak - mobil belum terparkir dengan benar");
    }
}
