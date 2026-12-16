using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.XR;

/// <summary>
/// Mengontrol fisika berkendara, roda, kaliper, lampu rem, keluar-masuk mobil, serta kamera Ferrari 458 Speciale.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[DisallowMultipleComponent]
public sealed class FerrariDriveController : MonoBehaviour
{
    private enum CameraMode
    {
        Chase,
        Cockpit
    }

    private struct WheelVisualBinding
    {
        public WheelCollider collider;
        public Transform visual;
        public Transform caliper;
        public Vector3 initialLocalPos;
        public Quaternion initialLocalRot;
        public Quaternion initialCaliperLocalRot;
        public float restHubHeightMeters;
        public float spinAngle;
        public float spinSign;
        public bool isSteerable;
    }

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Header("Wheel Colliders & Visual")]
    [SerializeField] private WheelCollider wheelFL;
    [SerializeField] private WheelCollider wheelFR;
    [SerializeField] private WheelCollider wheelRL;
    [SerializeField] private WheelCollider wheelRR;
    [SerializeField] private Transform visualFL;
    [SerializeField] private Transform visualFR;
    [SerializeField] private Transform visualRL;
    [SerializeField] private Transform visualRR;
    [SerializeField] private Transform caliperFL;
    [SerializeField] private Transform caliperFR;

    [Header("Setir (Steering Wheel)")]
    [SerializeField] private Transform steeringWheel;
    [SerializeField, Range(90f, 540f)] private float steeringWheelMaxAngle = 360f;
    [SerializeField] private Vector3 steeringWheelSpinAxis = Vector3.forward;
    [SerializeField] private bool invertSteeringWheelRotation = true;

    [Header("Performa & Fisika")]
    [SerializeField] private Vector3 centerOfMassOffset = new Vector3(0f, 0.34f, 0.14f);
    [FormerlySerializedAs("motorTorque"), SerializeField, Min(100f)] private float engineTorque = 2850f;
    [SerializeField, Min(100f)] private float reverseTorque = 1350f;
    [SerializeField, Min(100f)] private float brakeTorque = 4800f;
    [SerializeField, Range(0.5f, 0.85f)] private float frontBrakeBias = 0.72f;
    [SerializeField, Range(10f, 45f)] private float maxSteerAngle = 31f;
    [SerializeField, Range(5f, 30f)] private float highSpeedSteerAngle = 9f;
    [SerializeField, Min(10f)] private float highSpeedReferenceKmh = 180f;
    [SerializeField, Min(10f)] private float maxForwardSpeedKmh = 250f;
    [SerializeField, Min(5f)] private float maxReverseSpeedKmh = 45f;
    [SerializeField, Min(0f)] private float antiRollStiffness = 7500f;
    [SerializeField, Min(0f)] private float downforceCoefficient = 24f;

    [Header("Penggerak Roda (0% = Belakang/RWD, 50% = AWD, 100% = Depan/FWD)")]
    [Tooltip("Persentase tenaga mesin ke roda depan. Sisa persen (100 - nilai ini) otomatis masuk ke roda belakang.")]
    [SerializeField, Range(0, 100)] private int persenTenagaDepan = 25;

    [Header("Lampu Rem Belakang")]
    [SerializeField] private Renderer taillightRenderer;
    [SerializeField] private string taillightMaterialKeyword = "Red_glass";
    [SerializeField] private Color brakeEmissionColor = new Color(3.5f, 0.08f, 0.02f, 1f);
    [SerializeField] private Light[] brakePointLights;
    [SerializeField, Min(0f)] private float brakeLightIntensity = 2.6f;

    [Header("Interaksi & Pemain")]
    [SerializeField] private CampusWalk playerWalk;
    [SerializeField] private Transform driverSeatAnchor;
    [SerializeField] private Transform exitPointLeft;
    [SerializeField] private Transform exitPointRight;
    [SerializeField, Min(1f)] private float enterRange = 5.5f;

    [Header("Kamera Berkendara")]
    [SerializeField, Min(2f)] private float chaseDistance = 4.8f;
    [SerializeField, Min(0.5f)] private float chaseHeight = 1.9f;
    [SerializeField] private float chaseLookHeight = 0.72f;
    [SerializeField, Min(1f)] private float chaseFollowSpeed = 10f;
    [SerializeField] private float orbitSensitivity = 0.18f;

    private Rigidbody rb;
    private CharacterController playerBody;
    private Transform cameraOffset;
    private Transform mainCamera;
    private FerrariDoorController doorController;

    private readonly List<WheelVisualBinding> wheelBindings = new List<WheelVisualBinding>(4);
    private float throttleInput;
    private float steerInput;
    private bool handbrakeInput;
    private float smoothedSteer;

    private Material taillightRuntimeMat;
    private Color taillightBaseEmission;
    private float currentBrakeGlow;
    private Quaternion steeringWheelInitialLocalRot = Quaternion.identity;

    private CameraMode cameraMode = CameraMode.Chase;
    private Vector3 savedCamOffsetLocalPos;
    private Quaternion savedViewLocalRot;
    private float orbitYaw;
    private float orbitPitch = 10f;
    private bool orbitDragging;
    private GUIStyle hudStyle;

    /// <summary>True saat pemain sedang mengendarai mobil.</summary>
    public bool IsDriving { get; private set; }

    /// <summary>True saat pedal rem atau rem tangan aktif menghentikan laju mobil.</summary>
    public bool IsBraking { get; private set; }

    /// <summary>Kecepatan absolut kendaraan dalam meter per detik.</summary>
    public float CurrentSpeedMps => rb != null ? rb.linearVelocity.magnitude : 0f;

    /// <summary>Kecepatan kendaraan dalam kilometer per jam.</summary>
    public float CurrentSpeedKmh => CurrentSpeedMps * 3.6f;

    // Signed longitudinal speed, excluding lateral slip and vertical movement.
    public float ForwardSpeedKmh => rb != null
        ? Vector3.Dot(rb.linearVelocity, transform.forward) * 3.6f
        : 0f;

    // Direction changes use the opposite pedal as a brake while the car is moving.
    public float AudioThrottle => Mathf.Abs(AudioDriveInput);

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
        rb.centerOfMass = centerOfMassOffset;
        rb.linearDamping = 0.015f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        doorController = GetComponent<FerrariDoorController>();

        if (playerWalk == null)
            playerWalk = FindAnyObjectByType<CampusWalk>();

        if (playerWalk != null)
        {
            playerBody = playerWalk.GetComponent<CharacterController>();
            Camera cam = playerWalk.GetComponentInChildren<Camera>();
            if (cam != null)
            {
                mainCamera = cam.transform;
                cameraOffset = mainCamera.parent;
            }
        }

        if (wheelFL != null)
            wheelFL.ConfigureVehicleSubsteps(12f, 12, 15);

        RegisterWheelBinding(wheelFL, visualFL, caliperFL, true);
        RegisterWheelBinding(wheelFR, visualFR, caliperFR, true);
        RegisterWheelBinding(wheelRL, visualRL, null, false);
        RegisterWheelBinding(wheelRR, visualRR, null, false);

        if (steeringWheel == null)
            steeringWheel = transform.Find("SteeringWheel");
        if (steeringWheel != null)
            steeringWheelInitialLocalRot = steeringWheel.localRotation;

        SetupTaillightMaterial();
        SetBrakeLightsImmediate(0f);
    }

    private void OnDisable()
    {
        ReleaseCursor();
    }

    private void Update()
    {
        HandleInteractionInput();
        if (IsDriving)
            ReadDriveInputs();
        else
            ClearDriveInputs();

        UpdateWheelVisuals();
        UpdateSteeringWheelVisual();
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

        if (!IsDriving && !IsPlayerCloseEnough())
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
            label = $"Ferrari 458 Speciale  |  {CurrentSpeedKmh:0} km/h  |  " +
                    $"[WASD] Gas/Belok  [Spasi] Rem  [F] Pintu  [C] Kamera {camLabel}  [E] Keluar";
        }
        else
        {
            string doorAction = doorController != null && doorController.IsOpen ? "Tutup Pintu" : "Buka Pintu";
            label = $"Ferrari 458 Speciale  |  [F] {doorAction}  |  [E] Kendarai Mobil";
        }

        float width = Mathf.Min(Screen.width - 40f, 760f);
        Rect rect = new Rect((Screen.width - width) * 0.5f, Screen.height - 64f, width, 40f);
        Color prev = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0f, 0f, 0f, 0.72f);
        GUI.Box(rect, label, hudStyle);
        GUI.backgroundColor = prev;
    }

    /// <summary>Memasukkan pemain ke mode berkendara.</summary>
    public void EnterVehicle()
    {
        if (playerWalk == null || IsDriving)
            return;

        if (cameraOffset != null)
            savedCamOffsetLocalPos = cameraOffset.localPosition;
        if (mainCamera != null)
            savedViewLocalRot = mainCamera.localRotation;

        playerWalk.enabled = false;
        if (playerBody != null)
            playerBody.enabled = false;

        IsDriving = true;
        cameraMode = CameraMode.Chase;
        orbitYaw = 0f;
        orbitPitch = 10f;
        ReleaseCursor();

        if (doorController != null && CurrentSpeedMps < 0.5f)
            doorController.SetDoorOpen(false);
    }

    /// <summary>Mengeluarkan pemain dari mobil ke titik aman di luar pintu.</summary>
    public void ExitVehicle()
    {
        if (!IsDriving || playerWalk == null)
            return;

        ReleaseCursor();
        IsDriving = false;

        Vector3 targetExitPos = ResolveSafeExitPosition();
        Quaternion targetExitRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        if (cameraOffset != null)
            cameraOffset.localPosition = savedCamOffsetLocalPos;
        if (mainCamera != null && !XRSettings.isDeviceActive)
            mainCamera.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        playerWalk.transform.SetPositionAndRotation(targetExitPos, targetExitRot);
        Physics.SyncTransforms();
        if (playerBody != null)
            playerBody.enabled = true;
        playerWalk.enabled = true;
    }

    /// <summary>Mengganti mode kamera antara sudut pandang Chase dan Kokpit.</summary>
    public void ToggleCameraMode()
    {
        if (!IsDriving)
            return;

        cameraMode = cameraMode == CameraMode.Chase ? CameraMode.Cockpit : CameraMode.Chase;
        orbitYaw = 0f;
        orbitPitch = cameraMode == CameraMode.Chase ? 10f : 0f;
    }

    private void RegisterWheelBinding(WheelCollider col, Transform vis, Transform caliper, bool steerable)
    {
        if (col == null)
            return;

        // Damping roda rendah agar mobil bisa meluncur bebas saat pedal gas dilepas.
        col.wheelDampingRate = 0.08f;

        Quaternion visLocalRot = vis != null ? vis.localRotation : Quaternion.identity;
        float yawDelta = Mathf.Abs(Mathf.DeltaAngle(0f, visLocalRot.eulerAngles.y));
        float restHeight = vis != null
            ? Vector3.Dot(vis.position - transform.position, transform.up)
            : 0f;

        wheelBindings.Add(new WheelVisualBinding
        {
            collider = col,
            visual = vis,
            caliper = caliper,
            initialLocalPos = vis != null ? vis.localPosition : Vector3.zero,
            initialLocalRot = visLocalRot,
            initialCaliperLocalRot = caliper != null ? caliper.localRotation : Quaternion.identity,
            restHubHeightMeters = restHeight,
            spinAngle = 0f,
            spinSign = yawDelta > 90f ? -1f : 1f,
            isSteerable = steerable
        });
    }

    private void SetupTaillightMaterial()
    {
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
        if (materials == null || string.IsNullOrEmpty(keyword))
            return -1;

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
            else if (IsPlayerCloseEnough())
                EnterVehicle();
        }

        if (IsDriving && Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame)
            ToggleCameraMode();
    }

    private Vector3 ResolveSafeExitPosition()
    {
        Transform[] candidates = { exitPointLeft, exitPointRight };
        foreach (Transform anchor in candidates)
        {
            if (anchor == null)
                continue;

            Vector3 probe = anchor.position;
            if (!Physics.CheckSphere(probe + Vector3.up * 0.9f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
                return DropToGround(probe);
        }

        Vector3 fallback = transform.position - transform.right * 1.85f;
        return DropToGround(fallback);
    }

    private Vector3 DropToGround(Vector3 origin)
    {
        if (Physics.Raycast(origin + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * 0.05f;

        return new Vector3(origin.x, transform.position.y + 0.05f, origin.z);
    }

    private bool IsPlayerCloseEnough()
    {
        if (doorController != null)
            return doorController.IsPlayerInRange(enterRange);

        if (playerWalk == null)
            return false;

        Vector3 delta = playerWalk.transform.position - transform.position;
        delta.y *= 0.5f;
        return delta.sqrMagnitude <= enterRange * enterRange;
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
            // Lepas gas = netral / meluncur bebas tanpa pengereman mendadak.
            driveTorque = 0f;
            appliedBrake = 0f;
        }

        IsBraking = brakingNow;

        // Distribusi tenaga depan/belakang berdasarkan persentase (default 25% depan / 75% belakang).
        float rasioDepan = Mathf.Clamp01(persenTenagaDepan * 0.01f);
        float rasioBelakang = 1f - rasioDepan;
        wheelFL.motorTorque = driveTorque * rasioDepan;
        wheelFR.motorTorque = driveTorque * rasioDepan;
        wheelRL.motorTorque = driveTorque * rasioBelakang;
        wheelRR.motorTorque = driveTorque * rasioBelakang;

        // Distribusi rem realistis: rem depan bekerja lebih keras dibanding belakang (default 72% depan / 28% belakang).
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
            WheelVisualBinding binding = wheelBindings[i];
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
                ? Quaternion.AngleAxis(binding.collider.steerAngle, Vector3.up)
                : Quaternion.identity;

            binding.visual.localRotation = steerRot * binding.initialLocalRot *
                Quaternion.AngleAxis(binding.spinAngle * binding.spinSign, Vector3.right);

            if (binding.caliper != null)
                binding.caliper.localRotation = steerRot * binding.initialCaliperLocalRot;

            wheelBindings[i] = binding;
        }
    }

    private void UpdateSteeringWheelVisual()
    {
        if (steeringWheel == null)
            return;

        Vector3 axis = steeringWheelSpinAxis.sqrMagnitude > 0.0001f
            ? steeringWheelSpinAxis.normalized
            : Vector3.forward;

        float normalizedSteer = Mathf.Clamp(smoothedSteer / Mathf.Max(1f, maxSteerAngle), -1f, 1f);
        float sign = invertSteeringWheelRotation ? -1f : 1f;
        float wheelAngle = normalizedSteer * steeringWheelMaxAngle * sign;

        steeringWheel.localRotation = steeringWheelInitialLocalRot * Quaternion.AngleAxis(wheelAngle, axis);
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
            if (brakePointLights[i] == null)
                continue;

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

        if (cameraMode == CameraMode.Cockpit && driverSeatAnchor != null)
        {
            if (XRSettings.isDeviceActive)
            {
                if (cameraOffset != null)
                    cameraOffset.localPosition = Vector3.zero;
                playerWalk.transform.SetPositionAndRotation(driverSeatAnchor.position, transform.rotation);
            }
            else
            {
                if (cameraOffset != null)
                    cameraOffset.localPosition = Vector3.zero;
                Quaternion lookRot = transform.rotation * Quaternion.Euler(orbitPitch, orbitYaw, 0f);
                playerWalk.transform.SetPositionAndRotation(driverSeatAnchor.position, lookRot);
                if (mainCamera != null)
                    mainCamera.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            return;
        }

        // Mode Chase: posisikan rig di belakang mobil agar enak dikemudikan mengelilingi kampus.
        if (cameraOffset != null)
            cameraOffset.localPosition = Vector3.zero;

        Quaternion chaseBaseRot = Quaternion.Euler(0f, transform.eulerAngles.y + orbitYaw, 0f);
        Vector3 desiredCamPos = transform.position + chaseBaseRot * new Vector3(0f, chaseHeight, -chaseDistance);
        desiredCamPos.y += Mathf.Sin(orbitPitch * Mathf.Deg2Rad) * 1.4f;

        Vector3 lookTarget = transform.position + transform.rotation * new Vector3(0f, chaseLookHeight, 1.1f);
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
        if (!orbitDragging)
            return;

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
