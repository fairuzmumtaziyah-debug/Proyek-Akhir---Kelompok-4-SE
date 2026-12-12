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
/// Sistem optimasi visibilitas, bayangan, lampu, dan GPU Instancing 5 tingkat
/// (Off, Quality, Balanced, Performance, UltraPerformance) untuk menjaga frame-time tetap rendah saat menjelajah maupun mengemudi.
/// </summary>
public class OptimasiParkirCulling : MonoBehaviour
{
    public enum PresetOptimasi
    {
        Off = 0,
        Quality = 1,
        Balanced = 2,
        Performance = 3,
        UltraPerformance = 4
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
    [Tooltip("Tingkat optimasi aktif (tekan F3 saat Play untuk ganti: Off -> Quality -> Balanced -> Performance -> UltraPerformance).")]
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

    [Header("Anggaran Segitiga per Frame")]
    [Tooltip("Sesuaikan jarak gambar dan bayangan otomatis saat preset Performance atau UltraPerformance melebihi anggaran segitiga Kelompok 4 (200.000).")]
    public bool kendalikanSegitiga = true;
    [Min(1)] public int batasSegitigaFrame = 200_000;

    [Header("HUD & Pemantauan")]
    public bool tampilkanPanel = true;
    [Range(0.1f, 0.5f)] public float intervalRefreshHud = 0.2f;

    // --- struktur data flat (cache komponen dan status yang sudah diterapkan) ---
    struct DataObjek
    {
        public Transform transform;
        public Renderer[] renderers;
        public ShadowCastingMode[] shadowAsli;
        public Light[] lights;
        public bool[] renderOffAsli;
        public bool tampil;
        public bool shadowDipangkas;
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
    bool _origUseOcclusionCulling;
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
    LODGroup[] _grupLod;
    bool _sudahStart;
    bool _cullLampuTerpasang;
    int _triTotal;
    [SerializeField, HideInInspector] int _triAsetEditMode;
    int _triDigambar = -1;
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
        "F3 ganti level (Off/Quality/Balanced/Performance/UltraPerformance) · L LOD · K CSV · U panel");

    static readonly Rect _rectTersembunyi = new Rect(12f, 8f, 300f, 20f);
    Rect _rectKiri = new Rect(10f, 10f, 290f, 120f);
    Rect _rectKanan = new Rect(10f, 10f, 265f, 120f);
    Rect _rectKontrol = new Rect(14f, 140f, 640f, 20f);

    int _lebarLayar = -1;
    bool _styleSiap;
    GUIStyle _stBox, _stLabelKecil;

    int _prevDirender = -1, _prevLuarKamera = -1, _prevLuarJarak = -1, _prevShadowPangkas = -1;
    PresetOptimasi _prevHudPreset = (PresetOptimasi)(-1);
    bool _layoutHudBerubah = true;
    float _waktuRefreshHudBerikutnya;
    const int TingkatMaks = 4;
    int _tingkatAnggaran, _puncakSegitiga, _frameEvaluasi;
    bool _anggaranAktif, _pernahMemangkas, _cullingGroupSiap;
    float _awalBebanRendah;
    Vector3 _posisiFrameLalu, _arahFrameLalu;
    Vector3 _posisiPangkas;
    Quaternion _rotasiPangkas;
    readonly Plane[] _frustumPlanes = new Plane[6];

#if !UNITY_EDITOR
    ProfilerRecorder _triRecorder;
#endif

    void Start()
    {
        _sudahStart = true;
        MulaiPemantauan();
    }

    void OnEnable()
    {
        if (_sudahStart) MulaiPemantauan();
    }

    void MulaiPemantauan()
    {
        if (kameraUtama == null) kameraUtama = Camera.main;
        if (kameraUtama == null)
        {
            Debug.LogError("[OptimasiParkirCulling] Kamera tidak ditemukan. Pastikan ada MainCamera atau isi di Inspector.");
            enabled = false;
            return;
        }

        _konfigAktif = default;
        _waktuRefreshHudBerikutnya = 0f;
        SimpanPengaturanAwal();
        BangunDaftarObjek();
        InisialisasiCullingGroup();
        TerapkanPreset(presetAktif);

#if !UNITY_EDITOR
        _triRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
#endif
    }

    void OnDisable()
    {
        if (_cullingGroup != null)
        {
            _cullingGroup.Dispose();
            _cullingGroup = null;
        }

        PulihkanSemuaAsetDanPengaturan();
        _snapshotTersimpan = false;
        _cullingGroupSiap = false;
        _presetTerpasang = (PresetOptimasi)(-1);

#if !UNITY_EDITOR
        if (_triRecorder.Valid) _triRecorder.Dispose();
#endif
    }

    void SimpanPengaturanAwal()
    {
        _origFarClip = kameraUtama.farClipPlane;
        _origUseOcclusionCulling = kameraUtama.useOcclusionCulling;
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
        {
            kameraUtama.farClipPlane = _origFarClip;
            kameraUtama.useOcclusionCulling = _origUseOcclusionCulling;
        }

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

        if (!_lodMenyala && _grupLod != null)
            foreach (LODGroup grup in _grupLod)
                if (grup != null) grup.ForceLOD(-1);

        if (_objek != null)
        {
            for (int i = 0; i < _total; i++)
            {
                ref DataObjek obj = ref _objek[i];
                SetRenderObjek(ref obj, true);
                SetShadowObjek(ref obj, false);
                SetLampuObjek(ref obj, true);
            }
        }
    }

    void OnValidate()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && gameObject.scene.IsValid())
            _triAsetEditMode = HitungTotalSegitigaTanpaBatch();
#endif
    }

    int HitungTotalSegitigaTanpaBatch()
    {
        var cacheSegitiga = new Dictionary<Mesh, int>();
        var lodAnak = new List<LODGroup>();
        var lodRendah = new HashSet<Renderer>();
        int total = 0;

        Transform[] sumberInduk = (daftarIndukObjek != null && daftarIndukObjek.Length > 0)
            ? daftarIndukObjek
            : new Transform[] { transform };

        for (int p = 0; p < sumberInduk.Length; p++)
        {
            Transform induk = sumberInduk[p];
            if (induk == null) continue;

            for (int c = 0; c < induk.childCount; c++)
            {
                Transform child = induk.GetChild(c);
                if (!child.gameObject.activeInHierarchy) continue;

                Renderer[] rends = child.GetComponentsInChildren<Renderer>(true);
                if (rends.Length == 0) continue;

                child.GetComponentsInChildren(true, lodAnak);
                lodRendah.Clear();
                foreach (LODGroup grup in lodAnak)
                {
                    if (!grup.enabled) continue;
                    LOD[] tingkat = grup.GetLODs();
                    for (int l = 1; l < tingkat.Length; l++)
                        lodRendah.UnionWith(tingkat[l].renderers);
                }
                foreach (LODGroup grup in lodAnak)
                {
                    if (!grup.enabled || lodRendah.Count == 0) continue;
                    LOD[] tingkat = grup.GetLODs();
                    if (tingkat.Length > 0) lodRendah.ExceptWith(tingkat[0].renderers);
                }
                foreach (Renderer rend in rends)
                    if (!lodRendah.Contains(rend)) total += SegitigaRenderer(rend, cacheSegitiga);
            }
        }
        return total;
    }

    void BangunDaftarObjek()
    {
        _triTotal = 0;
        bool adaStaticBatch = false;
        var batchSudahDihitung = new HashSet<Mesh>();
        var tempLod = new List<LODGroup>();
        var lodAnak = new List<LODGroup>();
        var materialRenderer = new List<Material>();
        var lampuAnak = new List<Light>();
        var cacheSegitiga = new Dictionary<Mesh, int>();
        var lodRendah = new HashSet<Renderer>();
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

                bool[] renderOffAsli = null;
                for (int r = 0; r < rends.Length; r++)
                {
                    Renderer rend = rends[r];
                    if (r > 0) gabungan.Encapsulate(rend.bounds);
                    shadowAsli[r] = rend.shadowCastingMode;

                    if (rend.forceRenderingOff)
                    {
                        renderOffAsli ??= new bool[rends.Length];
                        renderOffAsli[r] = true;
                    }
                    rend.GetSharedMaterials(materialRenderer);
                    for (int m = 0; m < materialRenderer.Count; m++)
                    {
                        Material mat = materialRenderer[m];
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

                child.GetComponentsInChildren(true, lampuAnak);
                lampuAnak.RemoveAll(lampu => !lampu.enabled);
                child.GetComponentsInChildren(true, lodAnak);
                lodRendah.Clear();
                foreach (LODGroup grup in lodAnak)
                {
                    if (!grup.enabled) continue;
                    tempLod.Add(grup);
                    LOD[] tingkat = grup.GetLODs();
                    for (int l = 1; l < tingkat.Length; l++)
                        lodRendah.UnionWith(tingkat[l].renderers);
                }
                // Renderer yang dipakai bersama oleh LOD 0 dan LOD lain tetap dihitung.
                foreach (LODGroup grup in lodAnak)
                {
                    if (!grup.enabled || lodRendah.Count == 0) continue;
                    LOD[] tingkat = grup.GetLODs();
                    if (tingkat.Length > 0) lodRendah.ExceptWith(tingkat[0].renderers);
                }
                foreach (Renderer rend in rends)
                {
                    if (lodRendah.Contains(rend)) continue;
                    if (rend.isPartOfStaticBatch)
                    {
                        adaStaticBatch = true;
                        Mesh bm = rend is SkinnedMeshRenderer bsmr ? bsmr.sharedMesh
                            : (rend.TryGetComponent<MeshFilter>(out var bmf) ? bmf.sharedMesh : null);
                        if (bm != null && batchSudahDihitung.Add(bm))
                            _triTotal += SegitigaRenderer(rend, cacheSegitiga);
                    }
                    else
                    {
                        _triTotal += SegitigaRenderer(rend, cacheSegitiga);
                    }
                }

                float radiusAsli = gabungan.extents.magnitude;
                byte kelas = radiusAsli <= batasRadiusKecil ? (byte)0
                    : radiusAsli <= batasRadiusSedang ? (byte)1
                    : (byte)2;

                var data = new DataObjek
                {
                    transform = child,
                    renderers = rends,
                    shadowAsli = shadowAsli,
                    lights = lampuAnak.Count == 0 ? null : lampuAnak.ToArray(),
                    renderOffAsli = renderOffAsli,
                    tampil = true,
                    offsetPusatLokal = child.InverseTransformPoint(gabungan.center),
                    radius = radiusAsli + marginBayangan,
                    kelasUkuran = kelas,
                    bandTerakhir = 0,
                    terlihatFrustum = false,
                    status = 0,
                    lampuNyala = true
                };

                int idx = tempObjek.Count;
                tempObjek.Add(data);

                if (child.TryGetComponent<Rigidbody>(out var rb) && !rb.isKinematic)
                    tempDinamis.Add(idx);
            }
        }

        _grupLod = tempLod.ToArray();
        if (!_lodMenyala) GantiLOD(false);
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

        if (adaStaticBatch && _triAsetEditMode > 0)
            _triTotal = _triAsetEditMode;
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
                    pixelLightCount = Mathf.Min(_origPixelLightCount, 6),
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

            case PresetOptimasi.UltraPerformance:
                return new KonfigurasiPreset
                {
                    aktifkanCulling = true,
                    aktifkanInstancing = true,
                    jarakLampu = 15f,
                    jarakDetailKecil = 18f,
                    jarakSedang = 40f,
                    jarakGedung = 85f,
                    farClipKamera = Mathf.Min(_origFarClip, 100f),
                    batasKelasShadow = 2,
                    shadowDistance = 0f,
                    shadowCascades = 0,
                    shadowResolution = ShadowResolution.Low,
                    pixelLightCount = 1,
                    lodBias = 0.35f,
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
                    pixelLightCount = 3,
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
        if (!_snapshotTersimpan) return;

        bool instancingSebelumnya = _konfigAktif.aktifkanInstancing;
        bool cullingSebelumnya = _konfigAktif.aktifkanCulling;
        _presetTerpasang = preset;
        _cullLampuTerpasang = cullLampuJuga;
        _konfigAktif = AmbilKonfigurasi(preset);

        // Kendali anggaran mengikuti preset Performance dan UltraPerformance.
        _anggaranAktif = kendalikanSegitiga
            && (preset == PresetOptimasi.Performance || preset == PresetOptimasi.UltraPerformance)
            && batasSegitigaFrame > 0;
        _tingkatAnggaran = 0;
        _puncakSegitiga = 0;
        _pernahMemangkas = false;
        _posisiFrameLalu = kameraUtama.transform.position;
        _arahFrameLalu = kameraUtama.transform.forward;
        _awalBebanRendah = Time.unscaledTime;
        TerapkanBatasRender();

        QualitySettings.shadowResolution = _konfigAktif.shadowResolution;
        QualitySettings.lodBias = _konfigAktif.lodBias;
        QualitySettings.softParticles = _konfigAktif.softParticles;
        QualitySettings.realtimeReflectionProbes = _konfigAktif.realtimeReflectionProbes;

        // 2. GPU Instancing (tanpa mengubah warna atau shader material)
        if (instancingSebelumnya != _konfigAktif.aktifkanInstancing)
        {
            bool pakaiInstancing = _konfigAktif.aktifkanInstancing;
            for (int i = 0; i < _daftarMaterial.Length; i++)
            {
                Material mat = _daftarMaterial[i].material;
                if (mat != null)
                    mat.enableInstancing = pakaiInstancing || _daftarMaterial[i].instancingAsli;
            }
        }

        // Off juga menghentikan evaluasi sphere dan occlusion culling kamera agar baseline murni.
        if (kameraUtama != null)
            kameraUtama.useOcclusionCulling = _konfigAktif.aktifkanCulling;

        if (_cullingGroup != null)
        {
            _cullingGroup.enabled = _konfigAktif.aktifkanCulling;
            if (!_konfigAktif.aktifkanCulling) _cullingGroupSiap = false;
        }

        bool pakaiCullingGroupLangsung = _cullingGroup != null && _konfigAktif.aktifkanCulling && cullingSebelumnya && _cullingGroupSiap;
        Vector3 posKamera = kameraUtama.transform.position;
        if (_konfigAktif.aktifkanCulling && !pakaiCullingGroupLangsung)
            GeometryUtility.CalculateFrustumPlanes(kameraUtama, _frustumPlanes);

        // 4. Evaluasi ulang status render, bayangan, dan lampu seluruh objek
        _jmlDirender = 0;
        _jmlLuarKamera = 0;
        _jmlLuarJarak = 0;
        _jmlShadowDipangkas = 0;

        for (int i = 0; i < _total; i++)
        {
            ref DataObjek obj = ref _objek[i];
            if (_konfigAktif.aktifkanCulling)
            {
                if (pakaiCullingGroupLangsung)
                {
                    obj.terlihatFrustum = _cullingGroup.IsVisible(i);
                    obj.bandTerakhir = (byte)_cullingGroup.GetDistance(i);
                }
                else
                {
                    BoundingSphere s = _spheres[i];
                    obj.terlihatFrustum = SphereDalamFrustum(_frustumPlanes, s.position, s.radius);
                    obj.bandTerakhir = HitungBandJarak(Vector3.Distance(posKamera, s.position), _bandJarak);
                }
            }

            byte statusBaru = HitungStatusObjek(obj.terlihatFrustum, obj.bandTerakhir, obj.kelasUkuran);
            obj.status = statusBaru;
            if (statusBaru == 0) _jmlLuarKamera++;
            else if (statusBaru == 1) _jmlDirender++;
            else _jmlLuarJarak++;

            bool tampil = !_konfigAktif.aktifkanCulling || statusBaru == 1;
            SetRenderObjek(ref obj, tampil);

            bool matikanShadow = _konfigAktif.aktifkanCulling && obj.kelasUkuran < _konfigAktif.batasKelasShadow;
            SetShadowObjek(ref obj, matikanShadow);
            if (matikanShadow) _jmlShadowDipangkas++;

            SetLampuObjek(ref obj, !cullLampuJuga || !_konfigAktif.aktifkanCulling
                || (statusBaru == 1 && obj.bandTerakhir == 0));
        }

        _prevHudPreset = (PresetOptimasi)(-1);
    }

    void TerapkanBatasRender()
    {
        // Kurangi jarak secara bertahap dan jaga bayangan serta pixel light tetap wajar.
        float skala = 1f - 0.10f * _tingkatAnggaran;
        kameraUtama.farClipPlane = Mathf.Max(kameraUtama.nearClipPlane + 0.01f, _konfigAktif.farClipKamera * skala);
        QualitySettings.shadowDistance = Mathf.Max(Mathf.Min(_konfigAktif.shadowDistance, 25f), _konfigAktif.shadowDistance * skala);
        QualitySettings.shadowCascades = _tingkatAnggaran >= 3 ? 0 : _konfigAktif.shadowCascades;
        QualitySettings.pixelLightCount = _tingkatAnggaran >= 3
            ? Mathf.Min(1, _konfigAktif.pixelLightCount)
            : _tingkatAnggaran >= 2
                ? Mathf.Min(2, _konfigAktif.pixelLightCount)
                : _konfigAktif.pixelLightCount;
        if (_cullingGroup != null && _konfigAktif.aktifkanCulling)
        {
            _bandJarak[0] = _konfigAktif.jarakLampu * skala;
            _bandJarak[1] = _konfigAktif.jarakDetailKecil * skala;
            _bandJarak[2] = _konfigAktif.jarakSedang * skala;
            _bandJarak[3] = _konfigAktif.jarakGedung * skala;
            _cullingGroup.SetBoundingDistances(_bandJarak);
        }
        // Biarkan kamera menggambar dengan batas baru sebelum memakai sampel berikutnya.
        _frameEvaluasi = Time.frameCount + 3;
    }

    void EvaluasiAnggaran()
    {
        if (!_anggaranAktif || _triDigambar <= 0 || Time.frameCount < _frameEvaluasi) return;
        float waktu = Time.unscaledTime;
        Transform kamera = kameraUtama.transform;
        if (_triDigambar >= batasSegitigaFrame * 0.85f)
        {
            _awalBebanRendah = waktu;
            if (_tingkatAnggaran == TingkatMaks) return;
            _posisiPangkas = kamera.position;
            _rotasiPangkas = kamera.rotation;
            _pernahMemangkas = true;
            _tingkatAnggaran++;
            TerapkanBatasRender();
        }
        else if (_triDigambar > batasSegitigaFrame * 0.55f)
        {
            _awalBebanRendah = waktu;
        }
        else if (_tingkatAnggaran > 0 && waktu - _awalBebanRendah >= 5f)
        {
            // Hindari bolak-balik mengganti detail ketika kamera masih melihat area mahal yang sama.
            if (_pernahMemangkas && (kamera.position - _posisiPangkas).sqrMagnitude < 25f
                && Quaternion.Angle(kamera.rotation, _rotasiPangkas) < 25f) return;
            _awalBebanRendah = waktu;
            _tingkatAnggaran--;
            TerapkanBatasRender();
        }
    }

    /// <summary>Memutar preset berikutnya: Off -> Quality -> Balanced -> Performance -> UltraPerformance -> Off.</summary>
    public void GantiPresetBerikutnya()
    {
        int next = ((int)presetAktif + 1) % 5;
        TerapkanPreset((PresetOptimasi)next);
    }

    static byte HitungStatusObjek(bool visible, byte band, byte kelasUkuran)
    {
        if (band > kelasUkuran + 1) return 2;

        // Band 0..1 = semua tampil; Band 2 = sedang & gedung; Band 3 = hanya gedung; Band 4 = semua terlalu jauh
        return visible ? (byte)1 : (byte)0;
    }

    static bool SphereDalamFrustum(Plane[] planes, Vector3 pusat, float radius)
    {
        for (int p = 0; p < 6; p++)
            if (planes[p].GetDistanceToPoint(pusat) + radius < 0f)
                return false;
        return true;
    }

    static byte HitungBandJarak(float jarak, float[] bandJarak)
    {
        for (byte b = 0; b < 4; b++)
            if (jarak <= bandJarak[b]) return b;
        return 4;
    }

    void SaatStatusCullingBerubah(CullingGroupEvent evt)
    {
        _cullingGroupSiap = true;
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
                SetRenderObjek(ref obj, statusBaru == 1);
        }

        if (cullLampuJuga && _konfigAktif.aktifkanCulling)
            SetLampuObjek(ref obj, lampuSeharusnyaNyala);
    }

    void Update()
    {
        BacaKendali();
        bool anggaranDiminta = kendalikanSegitiga
            && (presetAktif == PresetOptimasi.Performance || presetAktif == PresetOptimasi.UltraPerformance)
            && batasSegitigaFrame > 0;
        if (presetAktif != _presetTerpasang || cullLampuJuga != _cullLampuTerpasang || anggaranDiminta != _anggaranAktif)
            TerapkanPreset(presetAktif);

        if (_konfigAktif.aktifkanCulling)
        {
            foreach (int idx in _indeksDinamis)
            {
                ref DataObjek obj = ref _objek[idx];
                if (obj.transform != null)
                    _spheres[idx].position = obj.transform.TransformPoint(obj.offsetPusatLokal);
            }
        }

        float dtMs = Time.unscaledDeltaTime * 1000f;
        _msRerata += (dtMs - _msRerata) * 0.08f;

        PerbaruiSegitigaDigambar();
        _puncakSegitiga = Mathf.Max(_puncakSegitiga, _triDigambar);
        EvaluasiAnggaran();

        if (Time.unscaledTime >= _waktuRefreshHudBerikutnya)
        {
            _waktuRefreshHudBerikutnya = Time.unscaledTime + intervalRefreshHud;
            if (tampilkanPanel && !XRSettings.isDeviceActive)
                PerbaruiHud();
        }
    }

    void LateUpdate()
    {
        if (!_anggaranAktif || kameraUtama == null) return;
        Transform kamera = kameraUtama.transform;
        Vector3 posisi = kamera.position;
        Vector3 arah = kamera.forward;
        // Tunggu sampel frame baru setelah teleport atau berbalik cepat tanpa memaksa turun preset.
        if ((posisi - _posisiFrameLalu).sqrMagnitude >= 100f
            || Vector3.Dot(arah, _arahFrameLalu) < 0.75f)
        {
            _frameEvaluasi = Time.frameCount + 3;
        }
        _posisiFrameLalu = posisi;
        _arahFrameLalu = arah;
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
        if (_grupLod == null || !_snapshotTersimpan) return;
        foreach (LODGroup grup in _grupLod)
            if (grup != null) grup.ForceLOD(nyala ? -1 : 0);
    }

    static void SetRenderObjek(ref DataObjek obj, bool tampil)
    {
        if (obj.tampil == tampil) return;
        obj.tampil = tampil;
        for (int r = 0; r < obj.renderers.Length; r++)
        {
            Renderer rend = obj.renderers[r];
            if (rend != null && (obj.renderOffAsli == null || !obj.renderOffAsli[r]))
                rend.forceRenderingOff = !tampil;
        }
    }

    static void SetShadowObjek(ref DataObjek obj, bool pangkas)
    {
        if (obj.shadowDipangkas == pangkas) return;
        obj.shadowDipangkas = pangkas;
        for (int r = 0; r < obj.renderers.Length; r++)
        {
            Renderer rend = obj.renderers[r];
            if (rend != null && obj.shadowAsli[r] != ShadowCastingMode.Off)
                rend.shadowCastingMode = pangkas ? ShadowCastingMode.Off : obj.shadowAsli[r];
        }
    }

    static void SetLampuObjek(ref DataObjek obj, bool nyala)
    {
        if (obj.lights == null || obj.lampuNyala == nyala) return;
        obj.lampuNyala = nyala;
        foreach (Light lampu in obj.lights)
            if (lampu != null) lampu.enabled = nyala;
    }

    void PerbaruiSegitigaDigambar()
    {
#if UNITY_EDITOR
        _triDigambar = UnityEditor.UnityStats.triangles;
#else
        _triDigambar = (_triRecorder.Valid && _triRecorder.Count > 0)
            ? (int)_triRecorder.LastValue
            : -1;
#endif
    }

    static int SegitigaRenderer(Renderer r, Dictionary<Mesh, int> cache)
    {
        Mesh m = null;
        if (r is SkinnedMeshRenderer smr) m = smr.sharedMesh;
        else if (r.TryGetComponent<MeshFilter>(out var mf)) m = mf.sharedMesh;
        if (m == null) return 0;
        if (cache.TryGetValue(m, out int jumlah)) return jumlah;

        int total = 0;
        for (int i = 0; i < m.subMeshCount; i++)
            if (m.GetTopology(i) == MeshTopology.Triangles)
                total += (int)(m.GetIndexCount(i) / 3);
        cache.Add(m, total);
        return total;
    }

    void CetakCSV()
    {
        PerbaruiSegitigaDigambar();
        _sb.Clear();
        _sb.AppendLine("# hasil pengukuran OptimasiParkirCulling");
        _sb.AppendLine("keterangan;nilai");
        _sb.Append("preset;").AppendLine(presetAktif.ToString());
        _sb.Append("total objek terpantau;").AppendLine(_total.ToString());
        _sb.Append("lolos culling skrip;").AppendLine(JumlahDirender.ToString());
        _sb.Append("di-cull visibilitas kamera;").AppendLine(JumlahLuarKamera.ToString());
        _sb.Append("di-cull jarak jauh;").AppendLine(JumlahLuarJarak.ToString());
        _sb.Append("shadow dipangkas;").AppendLine(JumlahShadowDipangkas.ToString());
        _sb.Append("segitiga penuh;").AppendLine(_triTotal.ToString());
        _sb.Append("segitiga digambar;").AppendLine(_triDigambar >= 0 ? _triDigambar.ToString() : "N/A");
        _sb.Append("batas segitiga frame;").AppendLine(batasSegitigaFrame.ToString());
        _sb.Append("puncak segitiga preset;").AppendLine(_puncakSegitiga > 0 ? _puncakSegitiga.ToString() : "N/A");
        _sb.Append("tingkat kendali anggaran;").AppendLine(_anggaranAktif ? _tingkatAnggaran.ToString() : "Off");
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
            case PresetOptimasi.UltraPerformance: return "#e74c3c";
            default: return "#ffffff";
        }
    }

    void PerbaruiHud()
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
            _sb.Append("lolos culling skrip        <b>").Append(dirender).Append("</b>\n");
            _sb.Append("di luar visibilitas kamera <color=#00d1b2>").Append(luarKamera).Append("</color>\n");
            _sb.Append("dibuang jarak jauh         <color=#9b8cf0>").Append(luarJarak).Append("</color>\n");
            _sb.Append("shadow detail dipangkas    <color=#f0a821>").Append(shadowPangkas).Append("</color>\n");
            _sb.Append("<b>tidak dirender             ").AppendFormat("{0:F0}%</b>", persenHemat);
            _kontenKiri.text = _sb.ToString();
        }

        _prevHudPreset = presetAktif;
        float fps = _msRerata > 0.01f ? 1000f / _msRerata : 0f;
        string warnaFps = fps >= 60f ? "#00d1b2" : fps >= 30f ? "#f0a821" : "#ff6b6b";

        _sb.Clear();
        _sb.Append("<b>PERFORMA</b>\n\n");
        _sb.Append("Preset   <b><color=").Append(WarnaPreset(presetAktif)).Append('>')
            .Append(presetAktif.ToString().ToUpperInvariant()).Append("</color></b> <i>(F3)</i>\n");
        _sb.AppendFormat("segitiga aset     {0:N0}\n", _triTotal);
        if (_triDigambar >= 0)
        {
            string warna = _triDigambar > batasSegitigaFrame ? "#ff6b6b" : "#00d1b2";
            _sb.AppendFormat("segitiga frame    <color={0}><b>{1:N0}</b></color> / {2:N0}\n", warna, _triDigambar, batasSegitigaFrame);
            _sb.AppendFormat("puncak preset     {0:N0}\n", _puncakSegitiga);
        }
        else
            _sb.AppendLine("segitiga frame    N/A");
        _sb.Append("kendali anggaran  ");
        if (_anggaranAktif) _sb.Append(_tingkatAnggaran).Append('/').Append(TingkatMaks);
        else _sb.Append("OFF");
        _sb.Append('\n');
        _sb.Append("Instancing ").Append(_konfigAktif.aktifkanInstancing ? "<color=#00d1b2>AKTIF</color>" : "MATI")
            .Append(" · Shadow ").AppendFormat("{0:0}m\n", QualitySettings.shadowDistance);
        _sb.Append("LOD      <color=#f0a821>").Append(_grupLod.Length == 0 ? "TIDAK ADA" : _lodMenyala ? "MENYALA" : "LOD 0").Append("</color> <i>(L)</i> · ").Append(_grupLod.Length).Append('\n');
        _sb.AppendFormat("frame    {0:F1} ms · <color={1}>{2:F0} FPS</color>", _msRerata, warnaFps, fps);
        _kontenKanan.text = _sb.ToString();
        _layoutHudBerubah = true;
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
            _layoutHudBerubah = true;
            _lebarLayar = Screen.width;
            float maxLebar = Mathf.Max(200f, (_lebarLayar - 30f) * 0.5f);
            _rectKiri.width = Mathf.Min(290f, maxLebar);
            _rectKanan.width = Mathf.Min(265f, maxLebar);
            _rectKanan.x = _lebarLayar - _rectKanan.width - 10f;
            _rectKontrol.width = Mathf.Max(200f, _lebarLayar - 28f);
        }

        if (_layoutHudBerubah)
        {
            _layoutHudBerubah = false;
            _rectKiri.height = _stBox.CalcHeight(_kontenKiri, _rectKiri.width);
            _rectKanan.height = _stBox.CalcHeight(_kontenKanan, _rectKanan.width);
            _rectKontrol.y = 10f + Mathf.Max(_rectKiri.height, _rectKanan.height) + 4f;
            _rectKontrol.height = _stLabelKecil.CalcHeight(_kontenKontrol, _rectKontrol.width);
        }

        GUI.Box(_rectKiri, _kontenKiri, _stBox);
        GUI.Box(_rectKanan, _kontenKanan, _stBox);
        GUI.Label(_rectKontrol, _kontenKontrol, _stLabelKecil);
    }
}
