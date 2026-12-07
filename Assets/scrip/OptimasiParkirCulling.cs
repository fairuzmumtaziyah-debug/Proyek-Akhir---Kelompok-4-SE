using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;
#if !UNITY_EDITOR
using Unity.Profiling;
#endif

/// <summary>
/// Sistem optimasi visibilitas, bayangan, lampu, dan GPU Instancing 4 tingkat
/// (Off, Quality, Balanced, Performance) untuk menjaga frame-time tetap rendah saat menjelajah maupun mengemudi.
/// </summary>
public class OptimasiParkirCulling : MonoBehaviour
{
    public enum PresetOptimasi
    {
        Off = 0,
        Quality = 1,
        Balanced = 2,
        Performance = 3
    }

    private struct KonfigurasiPreset
    {
        public bool aktifkanCulling;
        public bool aktifkanInstancing;
        public float jarakLampu;
        public float jarakDetailKecil;
        public float jarakSedang;
        public float jarakGedung;
        public float farClipKamera;
        public byte batasKelasShadow; // 0 = semua cast shadow, 1 = kecil mati, 2 = kecil & sedang mati
        public float shadowDistance;
        public int shadowCascades;
        public ShadowResolution shadowResolution;
        public int pixelLightCount;
        public float lodBias;
        public bool softParticles;
        public bool realtimeReflectionProbes;
    }

    [Header("Target Objek Kampus & Parkiran")]
    [Tooltip("Isi dengan GameObject induk berisi mobil, pilar, tiang, properti, gedung, dll. " +
             "Tiap direct child di dalamnya dianggap 1 objek. Jika kosong, pakai objek tempat script ini menempel.")]
    public Transform[] daftarIndukObjek;

    [Tooltip("Kosongkan untuk otomatis memakai Camera.main.")]
    public Camera kameraUtama;

    [Header("Preset Optimasi (F3 untuk ganti level)")]
    [Tooltip("Tingkat optimasi aktif (tekan F3 saat Play untuk ganti: Off -> Quality -> Balanced -> Performance).")]
    public PresetOptimasi presetAktif = PresetOptimasi.Balanced;

    [Header("Pengaturan Tambahan")]
    [Tooltip("Tambahan radius (meter) agar bayangan objek di pinggir layar tidak tiba-tiba hilang.")]
    [Range(0f, 8f)] public float marginBayangan = 2.5f;

    [Tooltip("Matikan komponen Light (lampu mobil/tiang) saat objek di luar layar atau terlalu jauh.")]
    public bool cullLampuJuga = true;

    [Tooltip("Batas radius (meter) klasifikasi objek kecil/detail (kursi, etalase, pagar, rambu).")]
    [Range(1f, 8f)] public float batasRadiusKecil = 4.0f;

    [Tooltip("Batas radius (meter) klasifikasi objek sedang (mobil parkir, pohon, kios).")]
    [Range(6f, 20f)] public float batasRadiusSedang = 12.0f;

    [Header("HUD & Pemantauan")]
    public bool tampilkanPanel = true;
    [Range(0.1f, 0.5f)] public float intervalRefreshHud = 0.2f;

    // --- struktur data flat (cache-friendly, 0 B GC saat runtime) ---
    struct DataObjek
    {
        public Transform transform;
        public Renderer[] renderers;
        public ShadowCastingMode[] shadowAsli;
        public Light[] lights;
        public LODGroup lodGroup;
        public Vector3 offsetPusatLokal;
        public float radius;
        public byte kelasUkuran; // 0 = kecil, 1 = sedang, 2 = besar/gedung
        public byte bandTerakhir; // 0..4 dari CullingGroup
        public bool terlihatFrustum;
        public byte status; // 0 = luar kamera/occlusion, 1 = dirender, 2 = terlalu jauh
        public bool lampuNyala;
    }

    struct DataMaterialInstancing
    {
        public Material material;
        public bool instancingAsli;
    }

    DataObjek[] _objek;
    BoundingSphere[] _spheres;
    int[] _indeksDinamis;
    DataMaterialInstancing[] _daftarMaterial;
    CullingGroup _cullingGroup;
    readonly float[] _bandJarak = new float[4];

    // --- snapshot pengaturan awal (dipulihkan saat Off / OnDestroy) ---
    bool _snapshotTersimpan;
    float _origFarClip;
    float _origShadowDistance;
    int _origShadowCascades;
    ShadowResolution _origShadowResolution;
    int _origPixelLightCount;
    float _origLodBias;
    bool _origSoftParticles;
    bool _origRealtimeReflectionProbes;

    // --- status & metrik O(1) ---
    PresetOptimasi _presetTerpasang = (PresetOptimasi)(-1);
    KonfigurasiPreset _konfigAktif;
    int _total;
    int _jmlDirender;
    int _jmlLuarKamera;
    int _jmlLuarJarak;
    int _jmlShadowDipangkas;
    int _jumlahLod;
    int _triTotal;
    int _triDigambar;
    bool _lodMenyala = true;
    float _msRerata = 16.7f;

    // --- metrik publik untuk verifikasi ---
    public PresetOptimasi PresetSaatIni => presetAktif;
    public int TotalObjek => _total;
    public int JumlahDirender => _konfigAktif.aktifkanCulling ? _jmlDirender : _total;
    public int JumlahLuarKamera => _konfigAktif.aktifkanCulling ? _jmlLuarKamera : 0;
    public int JumlahLuarJarak => _konfigAktif.aktifkanCulling ? _jmlLuarJarak : 0;
    public int JumlahShadowDipangkas => _konfigAktif.aktifkanCulling ? _jmlShadowDipangkas : 0;
    public int TotalSegitiga => _triTotal;
    public int SegitigaDigambar => _triDigambar;
    public float FrameTimeMs => _msRerata;

    // --- cache HUD (nyaris 0 B GC) ---
    readonly StringBuilder _sb = new StringBuilder(512);
    readonly GUIContent _kontenKiri = new GUIContent();
    readonly GUIContent _kontenKanan = new GUIContent();
    static readonly GUIContent _kontenTersembunyi = new GUIContent("panel optimasi disembunyikan - tekan U");
    static readonly GUIContent _kontenKontrol = new GUIContent(
        "F3 ganti level (Off/Quality/Balanced/Performance) · L LOD · K CSV · U panel");

    static readonly Rect _rectTersembunyi = new Rect(12f, 8f, 300f, 20f);
    Rect _rectKiri = new Rect(10f, 10f, 290f, 120f);
    Rect _rectKanan = new Rect(10f, 10f, 265f, 120f);
    Rect _rectKontrol = new Rect(14f, 140f, 640f, 20f);

    int _lebarLayar = -1;
    bool _styleSiap;
    GUIStyle _stBox, _stLabelKecil;

    int _prevDirender = -1, _prevLuarKamera = -1, _prevLuarJarak = -1, _prevShadowPangkas = -1;
    int _prevTriDigambar = -1;
    PresetOptimasi _prevHudPreset = (PresetOptimasi)(-1);
    bool _prevLodMenyala = true;
    float _waktuRefreshHudBerikutnya;

#if !UNITY_EDITOR
    ProfilerRecorder _triRecorder;
#endif

    void Start()
    {
        if (kameraUtama == null) kameraUtama = Camera.main;
        if (kameraUtama == null)
        {
            Debug.LogError("[OptimasiParkirCulling] Kamera tidak ditemukan. Pastikan ada MainCamera atau isi di Inspector.");
            enabled = false;
            return;
        }

        SimpanPengaturanAwal();
        BangunDaftarObjek();
        InisialisasiCullingGroup();
        TerapkanPreset(presetAktif);

#if !UNITY_EDITOR
        _triRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
#endif
    }

    void OnValidate()
    {
        if (Application.isPlaying && _objek != null && presetAktif != _presetTerpasang)
            TerapkanPreset(presetAktif);
    }

    void OnDestroy()
    {
        if (_cullingGroup != null)
        {
            _cullingGroup.Dispose();
            _cullingGroup = null;
        }

        PulihkanSemuaAsetDanPengaturan();

#if !UNITY_EDITOR
        if (_triRecorder.Valid) _triRecorder.Dispose();
#endif
    }

    void SimpanPengaturanAwal()
    {
        _origFarClip = kameraUtama.farClipPlane;
        _origShadowDistance = QualitySettings.shadowDistance;
        _origShadowCascades = QualitySettings.shadowCascades;
        _origShadowResolution = QualitySettings.shadowResolution;
        _origPixelLightCount = QualitySettings.pixelLightCount;
        _origLodBias = QualitySettings.lodBias;
        _origSoftParticles = QualitySettings.softParticles;
        _origRealtimeReflectionProbes = QualitySettings.realtimeReflectionProbes;
        _snapshotTersimpan = true;
    }

    void PulihkanSemuaAsetDanPengaturan()
    {
        if (!_snapshotTersimpan) return;

        if (kameraUtama != null)
            kameraUtama.farClipPlane = _origFarClip;

        QualitySettings.shadowDistance = _origShadowDistance;
        QualitySettings.shadowCascades = _origShadowCascades;
        QualitySettings.shadowResolution = _origShadowResolution;
        QualitySettings.pixelLightCount = _origPixelLightCount;
        QualitySettings.lodBias = _origLodBias;
        QualitySettings.softParticles = _origSoftParticles;
        QualitySettings.realtimeReflectionProbes = _origRealtimeReflectionProbes;

        if (_daftarMaterial != null)
        {
            for (int i = 0; i < _daftarMaterial.Length; i++)
            {
                if (_daftarMaterial[i].material != null)
                    _daftarMaterial[i].material.enableInstancing = _daftarMaterial[i].instancingAsli;
            }
        }

        if (_objek != null)
        {
            for (int i = 0; i < _total; i++)
            {
                ref DataObjek obj = ref _objek[i];
                SetRenderObjek(in obj, true);
                PulihkanShadowObjek(in obj);
                if (cullLampuJuga) SetLampuObjek(in obj, true);
            }
        }
    }

    void BangunDaftarObjek()
    {
        var tempObjek = new List<DataObjek>(512);
        var tempDinamis = new List<int>(64);
        var matUnik = new HashSet<Material>();
        var tempMat = new List<DataMaterialInstancing>(256);

        Transform[] sumberInduk = (daftarIndukObjek != null && daftarIndukObjek.Length > 0)
            ? daftarIndukObjek
            : new Transform[] { transform };

        for (int p = 0; p < sumberInduk.Length; p++)
        {
            Transform induk = sumberInduk[p];
            if (induk == null) continue;

            int childCount = induk.childCount;
            for (int c = 0; c < childCount; c++)
            {
                Transform child = induk.GetChild(c);
                if (!child.gameObject.activeInHierarchy) continue;

                Renderer[] rends = child.GetComponentsInChildren<Renderer>(true);
                if (rends.Length == 0) continue;

                Bounds gabungan = rends[0].bounds;
                var shadowAsli = new ShadowCastingMode[rends.Length];

                for (int r = 0; r < rends.Length; r++)
                {
                    Renderer rend = rends[r];
                    if (r > 0) gabungan.Encapsulate(rend.bounds);
                    shadowAsli[r] = rend.shadowCastingMode;

                    Material[] shared = rend.sharedMaterials;
                    for (int m = 0; m < shared.Length; m++)
                    {
                        Material mat = shared[m];
                        if (mat != null && matUnik.Add(mat))
                        {
                            tempMat.Add(new DataMaterialInstancing
                            {
                                material = mat,
                                instancingAsli = mat.enableInstancing
                            });
                        }
                    }
                }

                Light[] lights = cullLampuJuga ? child.GetComponentsInChildren<Light>(true) : null;
                LODGroup lg = child.GetComponentInChildren<LODGroup>(true);

                if (lg != null)
                {
                    _jumlahLod++;
                    lg.enabled = true;
                    lg.ForceLOD(_lodMenyala ? -1 : 0);
                }

                _triTotal += HitungSegitigaObjek(rends, lg);

                float radiusAsli = gabungan.extents.magnitude;
                byte kelas = radiusAsli <= batasRadiusKecil ? (byte)0
                    : radiusAsli <= batasRadiusSedang ? (byte)1
                    : (byte)2;

                var data = new DataObjek
                {
                    transform = child,
                    renderers = rends,
                    shadowAsli = shadowAsli,
                    lights = lights,
                    lodGroup = lg,
                    offsetPusatLokal = child.InverseTransformPoint(gabungan.center),
                    radius = radiusAsli + marginBayangan,
                    kelasUkuran = kelas,
                    bandTerakhir = 4,
                    terlihatFrustum = false,
                    status = 0,
                    lampuNyala = false
                };

                int idx = tempObjek.Count;
                tempObjek.Add(data);

                if (child.TryGetComponent<Rigidbody>(out var rb) && !rb.isKinematic)
                    tempDinamis.Add(idx);
            }
        }

        _objek = tempObjek.ToArray();
        _indeksDinamis = tempDinamis.ToArray();
        _daftarMaterial = tempMat.ToArray();
        _total = _objek.Length;
        _jmlLuarKamera = _total;
        _jmlDirender = 0;
        _jmlLuarJarak = 0;

        _spheres = new BoundingSphere[_total];
        for (int i = 0; i < _total; i++)
        {
            ref DataObjek obj = ref _objek[i];
            Vector3 pusatDunia = obj.transform.TransformPoint(obj.offsetPusatLokal);
            _spheres[i] = new BoundingSphere(pusatDunia, obj.radius);
        }
    }

    void InisialisasiCullingGroup()
    {
        if (_total == 0) return;

        _cullingGroup = new CullingGroup();
        _cullingGroup.targetCamera = kameraUtama;
        _cullingGroup.SetBoundingSpheres(_spheres);
        _cullingGroup.SetBoundingSphereCount(_total);
        _cullingGroup.SetDistanceReferencePoint(kameraUtama.transform);
        _cullingGroup.onStateChanged = SaatStatusCullingBerubah;
    }

    KonfigurasiPreset AmbilKonfigurasi(PresetOptimasi preset)
    {
        switch (preset)
        {
            case PresetOptimasi.Off:
                return new KonfigurasiPreset
                {
                    aktifkanCulling = false,
                    aktifkanInstancing = false,
                    jarakLampu = 1000f,
                    jarakDetailKecil = 1000f,
                    jarakSedang = 1000f,
                    jarakGedung = 1000f,
                    farClipKamera = _origFarClip,
                    batasKelasShadow = 0,
                    shadowDistance = _origShadowDistance,
                    shadowCascades = _origShadowCascades,
                    shadowResolution = _origShadowResolution,
                    pixelLightCount = _origPixelLightCount,
                    lodBias = _origLodBias,
                    softParticles = _origSoftParticles,
                    realtimeReflectionProbes = _origRealtimeReflectionProbes
                };

            case PresetOptimasi.Quality:
                return new KonfigurasiPreset
                {
                    aktifkanCulling = true,
                    aktifkanInstancing = true,
                    jarakLampu = 65f,
                    jarakDetailKecil = 110f,
                    jarakSedang = 185f,
                    jarakGedung = 280f,
                    farClipKamera = Mathf.Min(_origFarClip, 460f),
                    batasKelasShadow = 0,
                    shadowDistance = Mathf.Min(_origShadowDistance, 110f),
                    shadowCascades = Mathf.Min(_origShadowCascades, 2),
                    shadowResolution = _origShadowResolution,
                    pixelLightCount = Mathf.Min(_origPixelLightCount, 4),
                    lodBias = 1.0f,
                    softParticles = _origSoftParticles,
                    realtimeReflectionProbes = _origRealtimeReflectionProbes
                };

            case PresetOptimasi.Performance:
                return new KonfigurasiPreset
                {
                    aktifkanCulling = true,
                    aktifkanInstancing = true,
                    jarakLampu = 25f,
                    jarakDetailKecil = 34f,
                    jarakSedang = 78f,
                    jarakGedung = 160f,
                    farClipKamera = Mathf.Min(_origFarClip, 235f),
                    batasKelasShadow = 2,
                    shadowDistance = 40f,
                    shadowCascades = 0,
                    shadowResolution = ShadowResolution.Low,
                    pixelLightCount = 1,
                    lodBias = 0.65f,
                    softParticles = false,
                    realtimeReflectionProbes = false
                };

            case PresetOptimasi.Balanced:
            default:
                return new KonfigurasiPreset
                {
                    aktifkanCulling = true,
                    aktifkanInstancing = true,
                    jarakLampu = 40f,
                    jarakDetailKecil = 62f,
                    jarakSedang = 128f,
                    jarakGedung = 215f,
                    farClipKamera = Mathf.Min(_origFarClip, 330f),
                    batasKelasShadow = 1,
                    shadowDistance = 65f,
                    shadowCascades = 2,
                    shadowResolution = ShadowResolution.Medium,
                    pixelLightCount = 2,
                    lodBias = 0.85f,
                    softParticles = false,
                    realtimeReflectionProbes = false
                };
        }
    }

    /// <summary>Mengganti preset optimasi secara langsung saat runtime.</summary>
    public void TerapkanPreset(PresetOptimasi preset)
    {
        presetAktif = preset;
        _presetTerpasang = preset;
        _konfigAktif = AmbilKonfigurasi(preset);

        // 1. Terapkan setting kamera & QualitySettings
        if (kameraUtama != null)
            kameraUtama.farClipPlane = _konfigAktif.farClipKamera;

        QualitySettings.shadowDistance = _konfigAktif.shadowDistance;
        QualitySettings.shadowCascades = _konfigAktif.shadowCascades;
        QualitySettings.shadowResolution = _konfigAktif.shadowResolution;
        QualitySettings.pixelLightCount = _konfigAktif.pixelLightCount;
        QualitySettings.lodBias = _konfigAktif.lodBias;
        QualitySettings.softParticles = _konfigAktif.softParticles;
        QualitySettings.realtimeReflectionProbes = _konfigAktif.realtimeReflectionProbes;

        // 2. GPU Instancing (tanpa mengubah warna atau shader material)
        if (_daftarMaterial != null)
        {
            bool pakaiInstancing = _konfigAktif.aktifkanInstancing;
            for (int i = 0; i < _daftarMaterial.Length; i++)
            {
                Material mat = _daftarMaterial[i].material;
                if (mat != null)
                    mat.enableInstancing = pakaiInstancing || _daftarMaterial[i].instancingAsli;
            }
        }

        // 3. Perbarui 4 zona jarak di CullingGroup
        if (_cullingGroup != null)
        {
            _bandJarak[0] = _konfigAktif.jarakLampu;
            _bandJarak[1] = _konfigAktif.jarakDetailKecil;
            _bandJarak[2] = _konfigAktif.jarakSedang;
            _bandJarak[3] = _konfigAktif.jarakGedung;
            _cullingGroup.SetBoundingDistances(_bandJarak);
        }

        // 4. Evaluasi ulang status render, bayangan, dan lampu seluruh objek
        _jmlDirender = 0;
        _jmlLuarKamera = 0;
        _jmlLuarJarak = 0;
        _jmlShadowDipangkas = 0;

        for (int i = 0; i < _total; i++)
        {
            ref DataObjek obj = ref _objek[i];
            if (_cullingGroup != null)
            {
                obj.terlihatFrustum = _cullingGroup.IsVisible(i);
                obj.bandTerakhir = (byte)_cullingGroup.GetDistance(i);
            }

            byte statusBaru = HitungStatusObjek(obj.terlihatFrustum, obj.bandTerakhir, obj.kelasUkuran);
            obj.status = statusBaru;
            if (statusBaru == 0) _jmlLuarKamera++;
            else if (statusBaru == 1) _jmlDirender++;
            else _jmlLuarJarak++;

            bool tampil = !_konfigAktif.aktifkanCulling || statusBaru == 1;
            SetRenderObjek(in obj, tampil);

            bool matikanShadow = _konfigAktif.aktifkanCulling && obj.kelasUkuran < _konfigAktif.batasKelasShadow;
            if (matikanShadow)
            {
                MatikanShadowObjek(in obj);
                _jmlShadowDipangkas++;
            }
            else
            {
                PulihkanShadowObjek(in obj);
            }

            bool lampuSeharusnyaNyala = (statusBaru == 1) && (obj.bandTerakhir == 0);
            obj.lampuNyala = lampuSeharusnyaNyala;
            if (cullLampuJuga)
                SetLampuObjek(in obj, !_konfigAktif.aktifkanCulling || lampuSeharusnyaNyala);
        }

        _prevHudPreset = (PresetOptimasi)(-1);
    }

    /// <summary>Memutar preset berikutnya: Off -> Quality -> Balanced -> Performance -> Off.</summary>
    public void GantiPresetBerikutnya()
    {
        int next = ((int)presetAktif + 1) % 4;
        TerapkanPreset((PresetOptimasi)next);
    }

    static byte HitungStatusObjek(bool visible, byte band, byte kelasUkuran)
    {
        if (!visible)
            return 0;

        // Band 0..1 = semua tampil; Band 2 = sedang & gedung; Band 3 = hanya gedung; Band 4 = semua terlalu jauh
        byte batasBand = (byte)(kelasUkuran + 1);
        return band > batasBand ? (byte)2 : (byte)1;
    }

    void SaatStatusCullingBerubah(CullingGroupEvent evt)
    {
        int i = evt.index;
        ref DataObjek obj = ref _objek[i];
        obj.terlihatFrustum = evt.isVisible;
        obj.bandTerakhir = (byte)evt.currentDistance;

        byte statusBaru = HitungStatusObjek(obj.terlihatFrustum, obj.bandTerakhir, obj.kelasUkuran);
        bool lampuSeharusnyaNyala = (statusBaru == 1) && (obj.bandTerakhir == 0);

        if (obj.status != statusBaru)
        {
            if (obj.status == 0) _jmlLuarKamera--;
            else if (obj.status == 1) _jmlDirender--;
            else _jmlLuarJarak--;

            obj.status = statusBaru;

            if (statusBaru == 0) _jmlLuarKamera++;
            else if (statusBaru == 1) _jmlDirender++;
            else _jmlLuarJarak++;

            if (_konfigAktif.aktifkanCulling)
                SetRenderObjek(in obj, statusBaru == 1);
        }

        if (cullLampuJuga && obj.lampuNyala != lampuSeharusnyaNyala)
        {
            obj.lampuNyala = lampuSeharusnyaNyala;
            if (_konfigAktif.aktifkanCulling)
                SetLampuObjek(in obj, lampuSeharusnyaNyala);
        }
    }

    void Update()
    {
        BacaKendali();

        int jmlDinamis = _indeksDinamis.Length;
        for (int k = 0; k < jmlDinamis; k++)
        {
            int idx = _indeksDinamis[k];
            ref DataObjek obj = ref _objek[idx];
            if (obj.transform != null)
                _spheres[idx].position = obj.transform.TransformPoint(obj.offsetPusatLokal);
        }

        float dtMs = Time.unscaledDeltaTime * 1000f;
        _msRerata += (dtMs - _msRerata) * 0.08f;

        if (Time.unscaledTime >= _waktuRefreshHudBerikutnya)
        {
            _waktuRefreshHudBerikutnya = Time.unscaledTime + intervalRefreshHud;
            PerbaruiSegitigaDigambar();
            if (tampilkanPanel)
                CekPembaruanHud(true);
        }
        else if (tampilkanPanel)
        {
            CekPembaruanHud(false);
        }
    }

    void BacaKendali()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.uKey.wasPressedThisFrame) tampilkanPanel = !tampilkanPanel;
        if (kb.f3Key.wasPressedThisFrame) GantiPresetBerikutnya();
        if (kb.lKey.wasPressedThisFrame) GantiLOD(!_lodMenyala);
        if (kb.kKey.wasPressedThisFrame) CetakCSV();
    }

    public void GantiLOD(bool nyala)
    {
        _lodMenyala = nyala;
        int mode = nyala ? -1 : 0;
        for (int i = 0; i < _total; i++)
        {
            LODGroup lg = _objek[i].lodGroup;
            if (lg == null) continue;
            lg.enabled = true;
            lg.ForceLOD(mode);
        }
    }

    static void SetRenderObjek(in DataObjek obj, bool tampil)
    {
        bool off = !tampil;
        Renderer[] rends = obj.renderers;
        for (int r = 0; r < rends.Length; r++)
        {
            if (rends[r] != null)
                rends[r].forceRenderingOff = off;
        }
    }

    static void MatikanShadowObjek(in DataObjek obj)
    {
        Renderer[] rends = obj.renderers;
        for (int r = 0; r < rends.Length; r++)
        {
            if (rends[r] != null)
                rends[r].shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    static void PulihkanShadowObjek(in DataObjek obj)
    {
        Renderer[] rends = obj.renderers;
        ShadowCastingMode[] asli = obj.shadowAsli;
        for (int r = 0; r < rends.Length; r++)
        {
            if (rends[r] != null)
                rends[r].shadowCastingMode = asli[r];
        }
    }

    static void SetLampuObjek(in DataObjek obj, bool nyala)
    {
        Light[] lights = obj.lights;
        if (lights == null) return;
        for (int l = 0; l < lights.Length; l++)
        {
            if (lights[l] != null)
                lights[l].enabled = nyala;
        }
    }

    void PerbaruiSegitigaDigambar()
    {
#if UNITY_EDITOR
        _triDigambar = UnityEditor.UnityStats.triangles;
#else
        _triDigambar = (_triRecorder.Valid && _triRecorder.LastValue > 0)
            ? (int)_triRecorder.LastValue
            : _triTotal;
#endif
    }

    static int HitungSegitigaObjek(Renderer[] semuaRenderer, LODGroup lg)
    {
        int total = 0;
        if (lg != null)
        {
            LOD[] tingkat = lg.GetLODs();
            if (tingkat.Length > 0 && tingkat[0].renderers != null)
            {
                Renderer[] lod0 = tingkat[0].renderers;
                for (int i = 0; i < lod0.Length; i++)
                    if (lod0[i] != null) total += SegitigaRenderer(lod0[i]);
                return total;
            }
        }

        for (int i = 0; i < semuaRenderer.Length; i++)
            if (semuaRenderer[i] != null) total += SegitigaRenderer(semuaRenderer[i]);

        return total;
    }

    static int SegitigaRenderer(Renderer r)
    {
        Mesh m = null;
        if (r is SkinnedMeshRenderer smr) m = smr.sharedMesh;
        else if (r.TryGetComponent<MeshFilter>(out var mf)) m = mf.sharedMesh;
        if (m == null) return 0;

        int total = 0;
        for (int i = 0; i < m.subMeshCount; i++)
            total += (int)(m.GetIndexCount(i) / 3);
        return total;
    }

    void CetakCSV()
    {
        _sb.Clear();
        _sb.AppendLine("# hasil pengukuran OptimasiParkirCulling");
        _sb.AppendLine("keterangan;nilai");
        _sb.Append("preset;").AppendLine(presetAktif.ToString());
        _sb.Append("total objek terpantau;").AppendLine(_total.ToString());
        _sb.Append("dirender di layar;").AppendLine(JumlahDirender.ToString());
        _sb.Append("di-cull luar kamera/occlusion;").AppendLine(JumlahLuarKamera.ToString());
        _sb.Append("di-cull jarak jauh;").AppendLine(JumlahLuarJarak.ToString());
        _sb.Append("shadow dipangkas;").AppendLine(JumlahShadowDipangkas.ToString());
        _sb.Append("segitiga penuh;").AppendLine(_triTotal.ToString());
        _sb.Append("segitiga digambar;").AppendLine(_triDigambar.ToString());
        _sb.Append("waktu bingkai ms;").AppendFormat("{0:F2}", _msRerata).AppendLine();
        Debug.Log(_sb.ToString());
    }

    static string WarnaPreset(PresetOptimasi preset)
    {
        switch (preset)
        {
            case PresetOptimasi.Off: return "#ff6b6b";
            case PresetOptimasi.Quality: return "#64b5f6";
            case PresetOptimasi.Balanced: return "#00d1b2";
            case PresetOptimasi.Performance: return "#f0a821";
            default: return "#ffffff";
        }
    }

    void CekPembaruanHud(bool paksaKanan)
    {
        int dirender = JumlahDirender;
        int luarKamera = JumlahLuarKamera;
        int luarJarak = JumlahLuarJarak;
        int shadowPangkas = JumlahShadowDipangkas;

        bool kiriBerubah = dirender != _prevDirender
            || luarKamera != _prevLuarKamera
            || luarJarak != _prevLuarJarak
            || shadowPangkas != _prevShadowPangkas
            || presetAktif != _prevHudPreset;

        bool kananBerubah = paksaKanan
            || _triDigambar != _prevTriDigambar
            || _lodMenyala != _prevLodMenyala
            || presetAktif != _prevHudPreset;

        if (kiriBerubah)
        {
            _prevDirender = dirender;
            _prevLuarKamera = luarKamera;
            _prevLuarJarak = luarJarak;
            _prevShadowPangkas = shadowPangkas;

            float persenHemat = _total > 0 ? (float)(_total - dirender) / _total * 100f : 0f;

            _sb.Clear();
            _sb.Append("<b>VISIBILITAS KAMPUS</b>\n\n");
            _sb.Append("total objek terpantau      ").Append(_total).Append('\n');
            _sb.Append("dirender (di layar)        <b>").Append(dirender).Append("</b>\n");
            _sb.Append("dibuang luar kamera/tembok <color=#00d1b2>").Append(luarKamera).Append("</color>\n");
            _sb.Append("dibuang jarak jauh         <color=#9b8cf0>").Append(luarJarak).Append("</color>\n");
            _sb.Append("shadow detail dipangkas    <color=#f0a821>").Append(shadowPangkas).Append("</color>\n");
            _sb.Append("<b>tidak dirender             ").AppendFormat("{0:F0}%</b>", persenHemat);
            _kontenKiri.text = _sb.ToString();
        }

        if (kananBerubah)
        {
            _prevTriDigambar = _triDigambar;
            _prevLodMenyala = _lodMenyala;
            _prevHudPreset = presetAktif;

            float fps = _msRerata > 0.01f ? 1000f / _msRerata : 0f;
            string warnaFps = fps >= 60f ? "#00d1b2" : fps >= 30f ? "#f0a821" : "#ff6b6b";

            _sb.Clear();
            _sb.Append("<b>PERFORMA</b>\n\n");
            _sb.Append("Preset   <b><color=").Append(WarnaPreset(presetAktif)).Append('>')
                .Append(presetAktif.ToString().ToUpperInvariant()).Append("</color></b> <i>(F3)</i>\n");
            _sb.AppendFormat("segitiga penuh    {0:N0}\n", _triTotal);
            _sb.AppendFormat("segitiga digambar <b>{0:N0}</b>\n\n", _triDigambar);
            _sb.Append("Instancing ").Append(_konfigAktif.aktifkanInstancing ? "<color=#00d1b2>AKTIF</color>" : "MATI")
                .Append(" · Shadow ").AppendFormat("{0:0}m\n", _konfigAktif.shadowDistance);
            _sb.Append("LOD      <color=#f0a821>").Append(_lodMenyala ? "MENYALA" : "LOD 0").Append("</color> <i>(L)</i> · ").Append(_jumlahLod).Append('\n');
            _sb.AppendFormat("frame    {0:F1} ms · <color={1}>{2:F0} FPS</color>", _msRerata, warnaFps, fps);
            _kontenKanan.text = _sb.ToString();
        }
    }

    void OnGUI()
    {
        if (XRSettings.isDeviceActive || Event.current.type != EventType.Repaint) return;

        if (!_styleSiap)
        {
            _stBox = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 12,
                richText = true,
                padding = new RectOffset(10, 10, 8, 8)
            };
            _stLabelKecil = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true
            };
            _styleSiap = true;
        }

        if (!tampilkanPanel)
        {
            GUI.Label(_rectTersembunyi, _kontenTersembunyi, _stLabelKecil);
            return;
        }

        if (_lebarLayar != Screen.width)
        {
            _lebarLayar = Screen.width;
            float maxLebar = Mathf.Max(200f, (_lebarLayar - 30f) * 0.5f);
            _rectKiri.width = Mathf.Min(290f, maxLebar);
            _rectKanan.width = Mathf.Min(265f, maxLebar);
            _rectKanan.x = _lebarLayar - _rectKanan.width - 10f;
            _rectKontrol.width = Mathf.Max(200f, _lebarLayar - 28f);
        }

        _rectKiri.height = _stBox.CalcHeight(_kontenKiri, _rectKiri.width);
        _rectKanan.height = _stBox.CalcHeight(_kontenKanan, _rectKanan.width);
        _rectKontrol.y = 10f + Mathf.Max(_rectKiri.height, _rectKanan.height) + 4f;
        _rectKontrol.height = _stLabelKecil.CalcHeight(_kontenKontrol, _rectKontrol.width);

        GUI.Box(_rectKiri, _kontenKiri, _stBox);
        GUI.Box(_rectKanan, _kontenKanan, _stBox);
        GUI.Label(_rectKontrol, _kontenKontrol, _stLabelKecil);
    }
}
