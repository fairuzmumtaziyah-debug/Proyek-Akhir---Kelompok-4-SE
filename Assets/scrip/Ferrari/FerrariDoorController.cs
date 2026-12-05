using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Mengontrol animasi buka-tutup dan penguncian otomatis pintu Ferrari 458 Speciale.
/// </summary>
[DisallowMultipleComponent]
public sealed class FerrariDoorController : MonoBehaviour
{
    [Header("Referensi Animator")]
    [SerializeField] private Animator doorAnimator;
    [SerializeField] private string isOpenParameter = "IsOpen";
    [SerializeField] private string isLockedParameter = "IsLocked";

    [Header("Interaksi Pemain")]
    [SerializeField] private Transform playerTransform;
    [SerializeField] private Transform interactionOrigin;
    [SerializeField, Min(1f)] private float interactionRange = 5.5f;
    [SerializeField, Min(0.2f)] private float autoCloseSpeedThreshold = 2.0f;

    private int isOpenHash;
    private int isLockedHash;
    private bool hasIsOpenParam;
    private bool hasIsLockedParam;
    private FerrariDriveController driveController;

    /// <summary>True saat pintu sedang terbuka atau bertransisi terbuka.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>True saat mobil melaju cukup cepat sehingga pintu terkunci tertutup.</summary>
    public bool IsLocked { get; private set; }

    private void Awake()
    {
        if (interactionOrigin == null)
            interactionOrigin = transform;

        driveController = GetComponent<FerrariDriveController>();
        if (doorAnimator == null)
            doorAnimator = GetComponentInChildren<Animator>();

        isOpenHash = Animator.StringToHash(isOpenParameter);
        isLockedHash = Animator.StringToHash(isLockedParameter);
    }

    private void Start()
    {
        ValidateAnimatorParameters();
        ApplyAnimatorState();
    }

    private void Update()
    {
        if (IsDriving())
        {
            float speed = driveController.CurrentSpeedMps;
            if (!IsLocked && speed >= autoCloseSpeedThreshold)
            {
                IsOpen = false;
                IsLocked = true;
                ApplyAnimatorState();
            }
            else if (IsLocked && speed < 0.8f)
            {
                IsLocked = false;
                ApplyAnimatorState();
            }
        }
        else if (IsLocked)
        {
            IsLocked = false;
            ApplyAnimatorState();
        }

        if (ReadDoorToggleInput() && (IsDriving() || IsPlayerInRange(interactionRange)))
            ToggleDoor();
    }

    /// <summary>Membuka atau menutup pintu jika tidak sedang terkunci.</summary>
    public void ToggleDoor()
    {
        if (IsLocked)
            return;

        IsOpen = !IsOpen;
        ApplyAnimatorState();
    }

    /// <summary>Mengatur status buka-tutup pintu secara eksplisit.</summary>
    public void SetDoorOpen(bool open)
    {
        if (open && IsLocked)
            return;

        if (IsOpen == open)
            return;

        IsOpen = open;
        ApplyAnimatorState();
    }

    /// <summary>Mengembalikan true jika pemain atau kamera aktif berada dalam radius interaksi.</summary>
    public bool IsPlayerInRange(float maxDistance)
    {
        Transform origin = interactionOrigin != null ? interactionOrigin : transform;
        float maxSqr = maxDistance * maxDistance;

        if (playerTransform != null && HorizontalWeightedSqrDist(playerTransform.position, origin.position) <= maxSqr)
            return true;

        Camera cam = Camera.main;
        return cam != null && HorizontalWeightedSqrDist(cam.transform.position, origin.position) <= maxSqr;
    }

    private static float HorizontalWeightedSqrDist(Vector3 a, Vector3 b)
    {
        Vector3 delta = a - b;
        delta.y *= 0.5f;
        return delta.sqrMagnitude;
    }

    private bool IsDriving()
    {
        return driveController != null && driveController.IsDriving;
    }

    private static bool ReadDoorToggleInput()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.fKey.wasPressedThisFrame)
            return true;

        Gamepad pad = Gamepad.current;
        return pad != null && pad.buttonNorth.wasPressedThisFrame;
    }

    private void ValidateAnimatorParameters()
    {
        hasIsOpenParam = false;
        hasIsLockedParam = false;
        if (doorAnimator == null || doorAnimator.runtimeAnimatorController == null)
            return;

        foreach (AnimatorControllerParameter param in doorAnimator.parameters)
        {
            if (param.nameHash == isOpenHash && param.type == AnimatorControllerParameterType.Bool)
                hasIsOpenParam = true;
            else if (param.nameHash == isLockedHash && param.type == AnimatorControllerParameterType.Bool)
                hasIsLockedParam = true;
        }
    }

    private void ApplyAnimatorState()
    {
        if (doorAnimator == null)
            return;

        if (hasIsOpenParam)
            doorAnimator.SetBool(isOpenHash, IsOpen);
        if (hasIsLockedParam)
            doorAnimator.SetBool(isLockedHash, IsLocked);
    }
}
