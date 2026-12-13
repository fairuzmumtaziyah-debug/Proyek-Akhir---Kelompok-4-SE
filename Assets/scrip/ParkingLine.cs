using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pasang di setiap objek garis parkir (Garis_Depan, Garis_Belakang, Garis_Pemisah).
/// Warna diubah lewat MaterialPropertyBlock, jadi material bersama (mis. Parkir_Kuning)
/// tidak ikut berubah dan garis lain tidak ikut merah.
/// </summary>
[RequireComponent(typeof(MeshRenderer))]
[RequireComponent(typeof(MeshFilter))]
public class ParkingLine : MonoBehaviour
{
    // Daftar semua garis aktif di scene; dibaca oleh ParkingLineHaptics di mobil.
    public static readonly List<ParkingLine> All = new List<ParkingLine>();

    [Header("Warna saat diinjak")]
    public Color violationColor = new Color(0.9f, 0.08f, 0.08f, 1f);
    [Tooltip("Kecepatan transisi warna (makin besar makin cepat)")]
    public float fadeSpeed = 12f;
    [Tooltip("Kecepatan kedip halus saat dilanggar (0 = tanpa kedip)")]
    public float pulseSpeed = 8f;
    [Range(0f, 0.8f)] public float pulseDepth = 0.35f;

    static readonly int ColorId = Shader.PropertyToID("_Color");      // Built-in Standard
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP/HDRP

    MeshRenderer rend;
    MaterialPropertyBlock mpb;
    Bounds localBounds;
    Color baseColor = Color.white;
    float amount;      // 0 = warna asli, 1 = merah penuh
    bool violated;

    public bool IsViolated => violated;

    void Awake()
    {
        rend = GetComponent<MeshRenderer>();
        mpb = new MaterialPropertyBlock();
        localBounds = GetComponent<MeshFilter>().sharedMesh.bounds;

        Material m = rend.sharedMaterial;
        if (m != null)
        {
            if (m.HasProperty(ColorId)) baseColor = m.GetColor(ColorId);
            else if (m.HasProperty(BaseColorId)) baseColor = m.GetColor(BaseColorId);
        }
    }

    void OnEnable()  { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public void SetViolated(bool value) { violated = value; }

    /// <summary>Apakah titik dunia (posisi roda) berada di atas garis ini? Tinggi (Y) diabaikan.</summary>
    public bool IsPointOnLine(Vector3 worldPoint, float margin)
    {
        Vector3 p = transform.InverseTransformPoint(worldPoint);
        Vector3 s = transform.lossyScale;
        float ex = localBounds.extents.x + margin / Mathf.Max(0.0001f, Mathf.Abs(s.x));
        float ez = localBounds.extents.z + margin / Mathf.Max(0.0001f, Mathf.Abs(s.z));
        return Mathf.Abs(p.x - localBounds.center.x) <= ex &&
               Mathf.Abs(p.z - localBounds.center.z) <= ez;
    }

    void Update()
    {
        if (!violated && amount <= 0f) return; // tidak ada yang perlu diubah

        amount = Mathf.MoveTowards(amount, violated ? 1f : 0f, fadeSpeed * Time.deltaTime);

        float pulse = 1f;
        if (violated && pulseSpeed > 0f)
            pulse = 1f - pulseDepth * (0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed));

        Color red = violationColor * pulse;
        red.a = baseColor.a;
        Color c = Color.Lerp(baseColor, red, amount);

        rend.GetPropertyBlock(mpb);
        mpb.SetColor(ColorId, c);
        mpb.SetColor(BaseColorId, c);
        rend.SetPropertyBlock(mpb);
    }
}
