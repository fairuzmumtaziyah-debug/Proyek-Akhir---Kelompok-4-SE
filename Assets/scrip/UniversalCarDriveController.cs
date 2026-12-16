using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.XR;

/// <summary>
/// Kontroler mengemudi universal untuk berbagai model mobil kampus (otomatis mendeteksi roda/collider jika belum dipasang manual).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[DisallowMultipleComponent]
[AddComponentMenu("Jelajah Kampus/Universal Car Drive Controller")]
public sealed class UniversalCarDriveController : MonoBehaviour
{
    private enum CameraMode
    {
        Chase,
        Cockpit
    }

    private struct WheelBinding
    {
        public WheelCollider collider;
        public Transform visual;
        public Vector3 initialLocalPos;
        public Quaternion initialLocalRot;
        public Vector3 localSteerAxis;
        public Vector3 localSpinAxis;
        public float restHubHeightMeters;
        public float spinAngle;
        public bool isSteerable;
    }

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Header("Identitas Kendaraan")]
    [SerializeField] private string vehicleDisplayName = "Mobil Kampus";

    [Header("Roda & Visual (Opsional - Auto-Deteksi jika kosong)")]
    [SerializeField] private WheelCollider wheelFL;
    [SerializeField] private WheelCollider wheelFR;
    [SerializeField] private WheelCollider wheelRL;
    [SerializeField] private WheelCollider wheelRR;
    [SerializeField] private Transform visualFL;
    [SerializeField] private Transform visualFR;
    [SerializeField] private Transform visualRL;
    [SerializeField] private Transform visualRR;

    [Header("Performa & Fisika")]
    [SerializeField] private float vehicleMass = 1400f;
    [SerializeField] private Vector3 centerOfMassOffset = new Vector3(0f, 0.32f, 0f);
    [FormerlySerializedAs("motorTorque"), SerializeField, Min(100f)] private float engineTorque = 2400f;
    [SerializeField, Min(100f)] private float reverseTorque = 1200f;
    [SerializeField, Min(100f)] private float brakeTorque = 4200f;
    [SerializeField, Range(0.5f, 0.85f)] private float frontBrakeBias = 0.70f;
    [SerializeField, Range(10f, 45f)] private float maxSteerAngle = 30f;
    [SerializeField, Range(5f, 30f)] private float highSpeedSteerAngle = 10f;
    [SerializeField, Min(10f)] private float highSpeedReferenceKmh = 150f;
    [SerializeField, Min(10f)] private float maxForwardSpeedKmh = 160f;
    [SerializeField, Min(5f)] private float maxReverseSpeedKmh = 40f;
    [SerializeField, Min(0f)] private float antiRollStiffness = 6500f;
    [SerializeField, Min(0f)] private float downforceCoefficient = 18f;

    [Header("Penggerak Roda (0% = Belakang/RWD, 50% = AWD, 100% = Depan/FWD)")]
    [Tooltip("Persentase tenaga mesin ke roda depan. Sisa persen (100 - nilai ini) otomatis masuk ke roda belakang.")]
    [SerializeField, Range(0, 100)] private int persenTenagaDepan = 30;

    [Header("Lampu Rem Opsional")]
    [SerializeField] private Renderer taillightRenderer;
    [SerializeField] private string taillightMaterialKeyword = "";
    [SerializeField] private Color brakeEmissionColor = new Color(3.5f, 0.08f, 0.02f, 1f);
    [SerializeField] private Light[] brakePointLights;
    [SerializeField, Min(0f)] private float brakeLightIntensity = 2.4f;

    [Header("Interaksi & Kamera")]
    [SerializeField] private CampusWalk playerWalk;
    [SerializeField] private Transform driverSeatAnchor;
    [SerializeField] private Transform exitPointLeft;
    [SerializeField] private Transform exitPointRight;
    [SerializeField, Min(1f)] private float enterRange = 5.5f;
    [SerializeField, Min(2f)] private float chaseDistance = 5.2f;
    [SerializeField, Min(0.5f)] private float chaseHeight = 2.0f;
    [SerializeField] private float chaseLookHeight = 0.75f;
    [SerializeField, Min(1f)] private float chaseFollowSpeed = 10f;
    [SerializeField] private float orbitSensitivity = 0.18f;

    private static int lastExitFrame = -1;

    private Rigidbody rb;
    private CharacterController playerBody;
    private Transform cameraOffset;
    private Transform mainCamera;

    private readonly List<WheelBinding> wheelBindings = new List<WheelBinding>(4);
    private float throttleInput;
    private float steerInput;
    private bool handbrakeInput;
    private float smoothedSteer;

    private Material taillightRuntimeMat;
    private Color taillightBaseEmission;
    private float currentBrakeGlow;

    private CameraMode cameraMode = CameraMode.Chase;
    private Vector3 savedCamOffsetLocalPos;
    private float orbitYaw;
    private float orbitPitch = 12f;
    private bool orbitDragging;
    private GUIStyle hudStyle;

    /// <summary>True saat pemain sedang mengendarai kendaraan ini.</summary>
    public bool IsDriving { get; private set; }

    /// <summary>True saat rem sedang ditekan.</summary>
    public bool IsBraking { get; private set; }

    /// <summary>Kecepatan absolut kendaraan dalam meter per detik.</summary>
    public float CurrentSpeedMps => rb != null ? rb.linearVelocity.magnitude : 0f;

    /// <summary>Kecepatan kendaraan dalam kilometer per jam.</summary>
    public float CurrentSpeedKmh => CurrentSpeedMps * 3.6f;

    /// <summary>Kecepatan longitudinal bertanda (positif maju, negatif mundur) dalam km/j.</summary>
    public float ForwardSpeedKmh => rb != null
        ? Vector3.Dot(rb.linearVelocity, transform.forward) * 3.6f
        : 0f;

    public float AudioThrottle => Mathf.Abs(AudioDriveInput);

    /// <summary>Input maju atau mundur untuk audio, bernilai nol saat pedal dipakai untuk mengerem.</summary>
    public float AudioDriveInput
    {
        get
        {
            float speed = ForwardSpeedKmh;
            if ((speed > 2.88f && throttleInput < 0f) ||
                (speed < -2.88f && throttleInput > 0f) ||
                (handbrakeInput && Mathf.Abs(speed) >= 2f))
            {
                return 0f;
            }

            return Mathf.Abs(throttleInput) > 0.05f ? throttleInput : 0f;
        }
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.mass = vehicleMass;
        rb.centerOfMass = centerOfMassOffset;
        rb.linearDamping = 0.015f;
        rb.angularDamping = 0.08f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        ResolvePlayerRig();
        AutoDetectVisualWheelsIfNeeded();
        EnsureChassisAndWheelColliders();

        if (wheelFL != null)
            wheelFL.ConfigureVehicleSubsteps(12f, 12, 15);

        RegisterWheelBinding(wheelFL, visualFL, true);
        RegisterWheelBinding(wheelFR, visualFR, true);
        RegisterWheelBinding(wheelRL, visualRL, false);
        RegisterWheelBinding(wheelRR, visualRR, false);

        SetupTaillightMaterial();
        SetBrakeLightsImmediate(0f);
    }

    private void OnDisable()
    {
        ReleaseCursor();
    }

    private void Update()
    {
        // Abaikan input jika pemain sedang berada di dalam kendaraan lain.
        if (!IsDriving && IsPlayerInAnotherVehicle())
        {
            ClearDriveInputs();
            UpdateWheelVisuals();
            UpdateBrakeLightsVisual();
            return;
        }

        HandleInteractionInput();
        if (IsDriving)
            ReadDriveInputs();
        else
            ClearDriveInputs();

        UpdateWheelVisuals();
        UpdateBrakeLightsVisual();
    }

    private void FixedUpdate()
    {
        ApplyVehiclePhysics();
    }

    private void LateUpdate()
    {
        if (IsDriving)
            UpdateDrivingCamera();
    }

    private void OnGUI()
    {
        if (XRSettings.isDeviceActive || playerWalk == null)
            return;

        if (!IsDriving && (IsPlayerInAnotherVehicle() || !IsPlayerCloseEnough()))
            return;

        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(14, 14, 8, 8)
            };
            hudStyle.normal.textColor = Color.white;
        }

        string label;
        if (IsDriving)
        {
            string camLabel = cameraMode == CameraMode.Chase ? "Kokpit" : "Chase";
            label = $"{vehicleDisplayName}  |  {CurrentSpeedKmh:0} km/h  |  " +
                    $"[WASD] Gas/Belok  [Spasi] Rem  [C] Kamera {camLabel}  [E] Keluar";
        }
        else
        {
            label = $"{vehicleDisplayName}  |  [E] Kendarai Mobil";
        }

        float width = Mathf.Min(Screen.width - 40f, 700f);
        Rect rect = new Rect((Screen.width - width) * 0.5f, Screen.height - 64f, width, 40f);
        Color prev = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0f, 0f, 0f, 0.72f);
        GUI.Box(rect, label, hudStyle);
        GUI.backgroundColor = prev;
    }

    /// <summary>Memasukkan pemain ke kendaraan ini.</summary>
    public void EnterVehicle()
    {
        ResolvePlayerRig();
        if (playerWalk == null || IsDriving || IsPlayerInAnotherVehicle())
            return;

        if (cameraOffset != null)
            savedCamOffsetLocalPos = cameraOffset.localPosition;

        playerWalk.enabled = false;
        if (playerBody != null)
            playerBody.enabled = false;

        IsDriving = true;
        cameraMode = CameraMode.Chase;
        orbitYaw = 0f;
        orbitPitch = 12f;
        ReleaseCursor();
    }

    /// <summary>Mengeluarkan pemain dari kendaraan ke posisi aman di samping pintu.</summary>
    public void ExitVehicle()
    {
        if (!IsDriving || playerWalk == null)
            return;

        ReleaseCursor();
        IsDriving = false;
        lastExitFrame = Time.frameCount;

        Vector3 exitPos = ResolveSafeExitPosition();
        Quaternion exitRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        if (cameraOffset != null)
            cameraOffset.localPosition = savedCamOffsetLocalPos;
        if (mainCamera != null && !XRSettings.isDeviceActive)
            mainCamera.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        playerWalk.transform.SetPositionAndRotation(exitPos, exitRot);
        Physics.SyncTransforms();
        if (playerBody != null)
            playerBody.enabled = true;
        playerWalk.enabled = true;
    }

    /// <summary>Mengganti mode kamera Chase dan Kokpit.</summary>
    public void ToggleCameraMode()
    {
        if (!IsDriving)
            return;

        cameraMode = cameraMode == CameraMode.Chase ? CameraMode.Cockpit : CameraMode.Chase;
        orbitYaw = 0f;
        orbitPitch = cameraMode == CameraMode.Chase ? 12f : 0f;
    }

    private void ResolvePlayerRig()
    {
        if (playerWalk == null)
            playerWalk = FindAnyObjectByType<CampusWalk>();

        if (playerWalk != null)
        {
            playerBody = playerWalk.GetComponent<CharacterController>();
            Camera cam = playerWalk.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                mainCamera = cam.transform;
                cameraOffset = mainCamera.parent;
            }
        }
    }

    private bool IsPlayerInAnotherVehicle()
    {
        return playerWalk != null && !playerWalk.enabled;
    }

    private void AutoDetectVisualWheelsIfNeeded()
    {
        if (visualFL != null && visualFR != null && visualRL != null && visualRR != null)
            return;

        var candidates = new List<(Transform tr, Vector3 localPos, float height)>();
        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null)
                continue;

            string lower = mf.name.ToLowerInvariant();
            bool namedAsWheel = lower.Contains("wheel") || lower.Contains("roda") ||
                                lower.Contains("tire") || lower.Contains("ban");

            Bounds wb = mf.GetComponent<MeshRenderer>().bounds;
            Vector3 localCtr = transform.InverseTransformPoint(wb.center);
            Vector3 localExt = wb.extents;

            bool shapedAsWheel = wb.size.y >= 0.30f && wb.size.y <= 1.15f &&
                                 Mathf.Abs(wb.size.y - wb.size.z) < 0.25f &&
                                 Mathf.Abs(localCtr.x) > 0.35f;

            if (namedAsWheel || shapedAsWheel)
                candidates.Add((mf.transform, localCtr, localExt.y));
        }

        if (candidates.Count < 4)
            return;

        foreach (var item in candidates)
        {
            bool front = item.localPos.z >= 0f;
            bool left = item.localPos.x < 0f;
            if (front && left && visualFL == null) visualFL = item.tr;
            else if (front && !left && visualFR == null) visualFR = item.tr;
            else if (!front && left && visualRL == null) visualRL = item.tr;
            else if (!front && !left && visualRR == null) visualRR = item.tr;
        }
    }

    private void EnsureChassisAndWheelColliders()
    {
        if (GetComponentInChildren<BoxCollider>() == null)
        {
            Bounds bodyBounds = ComputeCombinedVisualBounds();
            if (bodyBounds.size.sqrMagnitude > 0.1f)
            {
                GameObject colObj = new GameObject("ChassisCollider");
                colObj.transform.SetParent(transform, false);
                BoxCollider box = colObj.AddComponent<BoxCollider>();
                float clearance = Mathf.Max(0.22f, bodyBounds.size.y * 0.22f);
                box.size = new Vector3(bodyBounds.size.x * 0.88f, Mathf.Max(0.35f, bodyBounds.size.y - clearance), bodyBounds.size.z * 0.92f);
                box.center = new Vector3(bodyBounds.center.x, bodyBounds.min.y + clearance + box.size.y * 0.5f, bodyBounds.center.z);
            }
        }

        if (wheelFL != null && wheelFR != null && wheelRL != null && wheelRR != null)
            return;

        Transform wcRoot = transform.Find("WheelColliders");
        if (wcRoot == null)
        {
            wcRoot = new GameObject("WheelColliders").transform;
            wcRoot.SetParent(transform, false);
        }

        if (wheelFL == null) wheelFL = BuildAutoWheelCollider(wcRoot, "WC_FL", visualFL);
        if (wheelFR == null) wheelFR = BuildAutoWheelCollider(wcRoot, "WC_FR", visualFR);
        if (wheelRL == null) wheelRL = BuildAutoWheelCollider(wcRoot, "WC_RL", visualRL);
        if (wheelRR == null) wheelRR = BuildAutoWheelCollider(wcRoot, "WC_RR", visualRR);
    }

    private Bounds ComputeCombinedVisualBounds()
    {
        Bounds combined = new Bounds(Vector3.zero, Vector3.zero);
        bool hasAny = false;
        Matrix4x4 worldToRoot = transform.worldToLocalMatrix;

        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null)
                continue;

            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 mat = worldToRoot * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? mb.min.x : mb.max.x,
                    (i & 2) == 0 ? mb.min.y : mb.max.y,
                    (i & 4) == 0 ? mb.min.z : mb.max.z);
                Vector3 p = mat.MultiplyPoint3x4(corner);
                if (!hasAny)
                {
                    combined = new Bounds(p, Vector3.zero);
                    hasAny = true;
                }
                else
                {
                    combined.Encapsulate(p);
                }
            }
        }
        return combined;
    }

    private WheelCollider BuildAutoWheelCollider(Transform parent, string name, Transform vis)
    {
        if (vis == null)
            return null;

        Renderer mr = vis.GetComponentInChildren<Renderer>();
        Vector3 worldCtr = mr != null ? mr.bounds.center : vis.position;
        float radius = mr != null ? Mathf.Max(0.22f, mr.bounds.extents.y) : 0.34f;
        float susp = 0.10f;

        Vector3 localHub = transform.InverseTransformPoint(worldCtr) + Vector3.up * (susp * 0.5f);
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = localHub;

        WheelCollider wc = obj.AddComponent<WheelCollider>();
        wc.mass = 24f;
        wc.radius = radius;
        wc.wheelDampingRate = 0.08f;
        wc.suspensionDistance = susp;
        wc.forceAppPointDistance = 0.05f;
        wc.suspensionSpring = new JointSpring
        {
            spring = 60000f,
            damper = 6000f,
            targetPosition = 0.48f
        };
        wc.forwardFriction = new WheelFrictionCurve
        {
            extremumSlip = 0.35f,
            extremumValue = 1.55f,
            asymptoteSlip = 0.8f,
            asymptoteValue = 1.0f,
            stiffness = 1.8f
        };
        wc.sidewaysFriction = new WheelFrictionCurve
        {
            extremumSlip = 0.25f,
            extremumValue = 1.4f,
            asymptoteSlip = 0.55f,
            asymptoteValue = 0.9f,
            stiffness = 1.95f
        };
        return wc;
    }

    private void RegisterWheelBinding(WheelCollider col, Transform vis, bool steerable)
    {
        if (col == null)
            return;

        col.wheelDampingRate = 0.08f;
        Vector3 steerAxis = Vector3.up;
        Vector3 spinAxis = Vector3.right;
        float restHeight = 0f;

        if (vis != null)
        {
            if (vis.parent != null)
            {
                steerAxis = vis.parent.InverseTransformDirection(transform.up).normalized;
                spinAxis = vis.parent.InverseTransformDirection(transform.right).normalized;
            }
            restHeight = Vector3.Dot(vis.position - transform.position, transform.up);
        }

        wheelBindings.Add(new WheelBinding
        {
            collider = col,
            visual = vis,
            initialLocalPos = vis != null ? vis.localPosition : Vector3.zero,
            initialLocalRot = vis != null ? vis.localRotation : Quaternion.identity,
            localSteerAxis = steerAxis,
            localSpinAxis = spinAxis,
            restHubHeightMeters = restHeight,
            spinAngle = 0f,
            isSteerable = steerable
        });
    }

    private void SetupTaillightMaterial()
    {
        if (string.IsNullOrEmpty(taillightMaterialKeyword))
            return;

        if (taillightRenderer == null)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (FindMaterialIndex(r.sharedMaterials, taillightMaterialKeyword) >= 0)
                {
                    taillightRenderer = r;
                    break;
                }
            }
        }

        if (taillightRenderer == null)
            return;

        Material[] runtimeMats = taillightRenderer.materials;
        int idx = FindMaterialIndex(runtimeMats, taillightMaterialKeyword);
        if (idx < 0)
            return;

        taillightRuntimeMat = runtimeMats[idx];
        taillightBaseEmission = taillightRuntimeMat.HasProperty(EmissionColorId)
            ? taillightRuntimeMat.GetColor(EmissionColorId)
            : Color.black;
        taillightRuntimeMat.EnableKeyword("_EMISSION");
    }

    private static int FindMaterialIndex(Material[] materials, string keyword)
    {
        if (materials == null) return -1;
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] != null && materials[i].name.Contains(keyword))
                return i;
        }
        return -1;
    }

    private void HandleInteractionInput()
    {
        if (ReadEnterExitInput())
        {
            if (IsDriving)
                ExitVehicle();
            else if (Time.frameCount != lastExitFrame && IsPlayerCloseEnough())
                EnterVehicle();
        }

        if (IsDriving && Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame)
            ToggleCameraMode();
    }

    private bool IsPlayerCloseEnough()
    {
        float maxSqr = enterRange * enterRange;
        if (playerWalk != null && HorizontalWeightedSqrDist(playerWalk.transform.position, transform.position) <= maxSqr)
            return true;

        Camera cam = Camera.main;
        return cam != null && HorizontalWeightedSqrDist(cam.transform.position, transform.position) <= maxSqr;
    }

    private static float HorizontalWeightedSqrDist(Vector3 a, Vector3 b)
    {
        Vector3 delta = a - b;
        delta.y *= 0.5f;
        return delta.sqrMagnitude;
    }

    private Vector3 ResolveSafeExitPosition()
    {
        Transform[] anchors = { exitPointLeft, exitPointRight };
        foreach (Transform anchor in anchors)
        {
            if (anchor == null) continue;
            Vector3 probe = anchor.position;
            if (!Physics.CheckSphere(probe + Vector3.up * 0.9f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
                return DropToGround(probe);
        }

        return DropToGround(transform.position - transform.right * 1.9f);
    }

    private Vector3 DropToGround(Vector3 origin)
    {
        if (Physics.Raycast(origin + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * 0.05f;

        return new Vector3(origin.x, transform.position.y + 0.05f, origin.z);
    }

    private void ReadDriveInputs()
    {
        float throttle = 0f;
        float steer = 0f;
        bool brake = false;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
            brake = kb.spaceKey.isPressed;
        }

        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            Vector2 stick = pad.leftStick.ReadValue();
            if (Mathf.Abs(stick.x) > 0.12f) steer = Mathf.Clamp(steer + stick.x, -1f, 1f);
            float rt = pad.rightTrigger.ReadValue();
            float lt = pad.leftTrigger.ReadValue();
            if (rt > 0.05f || lt > 0.05f) throttle = Mathf.Clamp(throttle + rt - lt, -1f, 1f);
            if (pad.buttonEast.isPressed) brake = true;
        }

        throttleInput = throttle;
        steerInput = steer;
        handbrakeInput = brake;
    }

    private void ClearDriveInputs()
    {
        throttleInput = 0f;
        steerInput = 0f;
        handbrakeInput = false;
    }

    private void ApplyVehiclePhysics()
    {
        if (wheelFL == null || wheelFR == null || wheelRL == null || wheelRR == null)
            return;

        float forwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
        float speedKmh = Mathf.Abs(forwardSpeed) * 3.6f;
        float speedRatio = Mathf.Clamp01(speedKmh / highSpeedReferenceKmh);

        float targetSteer = steerInput * Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, speedRatio);
        smoothedSteer = Mathf.MoveTowards(smoothedSteer, targetSteer, Time.fixedDeltaTime * 150f);
        wheelFL.steerAngle = smoothedSteer;
        wheelFR.steerAngle = smoothedSteer;

        float driveTorque = 0f;
        float appliedBrake = 0f;
        bool brakingNow = false;

        if (!IsDriving)
        {
            appliedBrake = brakeTorque * 0.55f;
        }
        else if (handbrakeInput)
        {
            appliedBrake = brakeTorque;
            brakingNow = true;
        }
        else if (throttleInput > 0.05f)
        {
            if (forwardSpeed < -0.8f)
            {
                appliedBrake = brakeTorque * 0.85f;
                brakingNow = true;
            }
            else if (forwardSpeed * 3.6f < maxForwardSpeedKmh)
            {
                driveTorque = throttleInput * engineTorque;
            }
        }
        else if (throttleInput < -0.05f)
        {
            if (forwardSpeed > 0.8f)
            {
                appliedBrake = brakeTorque * 0.9f;
                brakingNow = true;
            }
            else if (-forwardSpeed * 3.6f < maxReverseSpeedKmh)
            {
                driveTorque = throttleInput * reverseTorque;
            }
        }
        else
        {
            driveTorque = 0f;
            appliedBrake = 0f;
        }

        IsBraking = brakingNow;

        float rasioDepan = Mathf.Clamp01(persenTenagaDepan * 0.01f);
        float rasioBelakang = 1f - rasioDepan;
        wheelFL.motorTorque = driveTorque * rasioDepan;
        wheelFR.motorTorque = driveTorque * rasioDepan;
        wheelRL.motorTorque = driveTorque * rasioBelakang;
        wheelRR.motorTorque = driveTorque * rasioBelakang;

        float frontBrake = appliedBrake * (frontBrakeBias * 2f);
        float rearBrake = appliedBrake * ((1f - frontBrakeBias) * 2f);
        wheelFL.brakeTorque = frontBrake;
        wheelFR.brakeTorque = frontBrake;
        wheelRL.brakeTorque = rearBrake;
        wheelRR.brakeTorque = rearBrake;

        ApplyAntiRoll(wheelFL, wheelFR);
        ApplyAntiRoll(wheelRL, wheelRR);

        if (downforceCoefficient > 0f)
            rb.AddForce(-transform.up * (downforceCoefficient * rb.linearVelocity.sqrMagnitude * 0.02f));
    }

    private void ApplyAntiRoll(WheelCollider left, WheelCollider right)
    {
        float travelL = 1f;
        float travelR = 1f;

        bool groundedL = left.GetGroundHit(out WheelHit hitL);
        if (groundedL)
            travelL = (-left.transform.InverseTransformPoint(hitL.point).y - left.radius) / Mathf.Max(0.01f, left.suspensionDistance);

        bool groundedR = right.GetGroundHit(out WheelHit hitR);
        if (groundedR)
            travelR = (-right.transform.InverseTransformPoint(hitR.point).y - right.radius) / Mathf.Max(0.01f, right.suspensionDistance);

        float antiRollForce = (travelL - travelR) * antiRollStiffness;
        if (groundedL)
            rb.AddForceAtPosition(left.transform.up * -antiRollForce, left.transform.position);
        if (groundedR)
            rb.AddForceAtPosition(right.transform.up * antiRollForce, right.transform.position);
    }

    private void UpdateWheelVisuals()
    {
        for (int i = 0; i < wheelBindings.Count; i++)
        {
            WheelBinding binding = wheelBindings[i];
            if (binding.collider == null || binding.visual == null)
                continue;

            binding.collider.GetWorldPose(out Vector3 posePos, out _);
            float currentHeight = Vector3.Dot(posePos - transform.position, transform.up);
            float deltaY = currentHeight - binding.restHubHeightMeters;
            float scaledDeltaY = binding.visual.parent != null
                ? deltaY / Mathf.Max(0.0001f, binding.visual.parent.lossyScale.y)
                : deltaY;

            binding.visual.localPosition = binding.initialLocalPos + new Vector3(0f, scaledDeltaY, 0f);

            float deltaSpin = binding.collider.rpm * 6f * Time.deltaTime;
            binding.spinAngle = Mathf.Repeat(binding.spinAngle + deltaSpin, 360f);

            Quaternion steerRot = binding.isSteerable
                ? Quaternion.AngleAxis(binding.collider.steerAngle, binding.localSteerAxis)
                : Quaternion.identity;
            Quaternion spinRot = Quaternion.AngleAxis(binding.spinAngle, binding.localSpinAxis);

            binding.visual.localRotation = steerRot * spinRot * binding.initialLocalRot;
            wheelBindings[i] = binding;
        }
    }

    private void UpdateBrakeLightsVisual()
    {
        float target = IsBraking ? 1f : 0f;
        float blend = 1f - Mathf.Exp(-18f * Time.deltaTime);
        currentBrakeGlow = Mathf.Lerp(currentBrakeGlow, target, blend);
        SetBrakeLightsImmediate(currentBrakeGlow);
    }

    private void SetBrakeLightsImmediate(float factor)
    {
        if (taillightRuntimeMat != null)
            taillightRuntimeMat.SetColor(EmissionColorId, Color.Lerp(taillightBaseEmission, brakeEmissionColor, factor));

        if (brakePointLights == null)
            return;

        float intensity = factor * brakeLightIntensity;
        for (int i = 0; i < brakePointLights.Length; i++)
        {
            if (brakePointLights[i] == null) continue;
            brakePointLights[i].intensity = intensity;
            brakePointLights[i].enabled = intensity > 0.02f;
        }
    }

    private void UpdateDrivingCamera()
    {
        if (playerWalk == null)
            return;

        if (!XRSettings.isDeviceActive)
        {
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed && Application.isFocused)
            {
                if (orbitDragging)
                {
                    Vector2 delta = mouse.delta.ReadValue() * orbitSensitivity;
                    orbitYaw += delta.x;
                    float minPitch = cameraMode == CameraMode.Cockpit ? -25f : -5f;
                    float maxPitch = cameraMode == CameraMode.Cockpit ? 25f : 42f;
                    orbitPitch = Mathf.Clamp(orbitPitch - delta.y, minPitch, maxPitch);
                }
                else
                {
                    orbitDragging = true;
                    Cursor.lockState = CursorLockMode.Locked;
                }
            }
            else
            {
                ReleaseCursor();
                orbitYaw = Mathf.LerpAngle(orbitYaw, 0f, Time.deltaTime * 2.5f);
            }
        }

        if (cameraMode == CameraMode.Cockpit)
        {
            Vector3 cockpitPos = driverSeatAnchor != null
                ? driverSeatAnchor.position
                : transform.position + transform.rotation * new Vector3(0f, 1.15f, 0.1f);

            if (cameraOffset != null)
                cameraOffset.localPosition = Vector3.zero;

            Quaternion lookRot = XRSettings.isDeviceActive
                ? transform.rotation
                : transform.rotation * Quaternion.Euler(orbitPitch, orbitYaw, 0f);
            playerWalk.transform.SetPositionAndRotation(cockpitPos, lookRot);
            if (mainCamera != null && !XRSettings.isDeviceActive)
                mainCamera.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            return;
        }

        if (cameraOffset != null)
            cameraOffset.localPosition = Vector3.zero;

        Quaternion chaseBaseRot = Quaternion.Euler(0f, transform.eulerAngles.y + orbitYaw, 0f);
        Vector3 desiredCamPos = transform.position + chaseBaseRot * new Vector3(0f, chaseHeight, -chaseDistance);
        desiredCamPos.y += Mathf.Sin(orbitPitch * Mathf.Deg2Rad) * 1.4f;

        Vector3 lookTarget = transform.position + transform.rotation * new Vector3(0f, chaseLookHeight, 1.0f);
        Quaternion desiredLook = Quaternion.LookRotation((lookTarget - desiredCamPos).normalized, Vector3.up);

        float t = 1f - Mathf.Exp(-chaseFollowSpeed * Time.deltaTime);
        Vector3 smoothedPos = Vector3.Lerp(playerWalk.transform.position, desiredCamPos, t);
        Quaternion smoothedRot = XRSettings.isDeviceActive
            ? Quaternion.Slerp(playerWalk.transform.rotation, chaseBaseRot, t)
            : Quaternion.Slerp(playerWalk.transform.rotation, desiredLook, t);

        playerWalk.transform.SetPositionAndRotation(smoothedPos, smoothedRot);
        if (mainCamera != null && !XRSettings.isDeviceActive)
            mainCamera.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    private void ReleaseCursor()
    {
        if (!orbitDragging) return;
        orbitDragging = false;
        Cursor.lockState = CursorLockMode.None;
    }

    private static bool ReadEnterExitInput()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.eKey.wasPressedThisFrame)
            return true;

        Gamepad pad = Gamepad.current;
        return pad != null && pad.buttonWest.wasPressedThisFrame;
    }
}
