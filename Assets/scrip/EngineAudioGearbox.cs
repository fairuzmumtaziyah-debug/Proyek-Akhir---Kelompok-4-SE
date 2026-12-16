using UnityEngine;

// The drive controllers apply wheel torque directly. Gears here drive only the engine sound.
internal sealed class EngineAudioGearbox
{
    private const float ShiftInterval = 0.32f;
    private const float ShiftHysteresisRpm = 850f;

    private readonly float[] rpmPerKmh;
    private readonly float upshiftDuration;
    private readonly float downshiftDuration;

    private int gear;
    private float shiftElapsed = ShiftInterval;
    private float shiftDuration;
    private float rpmBeforeShift;
    private bool upshifting;

    internal EngineAudioGearbox(float[] rpmPerKmh, float upshiftDuration, float downshiftDuration)
    {
        this.rpmPerKmh = rpmPerKmh;
        this.upshiftDuration = upshiftDuration;
        this.downshiftDuration = downshiftDuration;
    }

    internal float UpshiftCut
    {
        get
        {
            if (!upshifting || shiftElapsed >= shiftDuration)
                return 0f;

            float progress = shiftElapsed / shiftDuration;
            // Ease into the brief torque cut, then roll back into the new gear.
            float attack = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.28f, progress));
            float release = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.28f, 1f, progress));
            return attack * release;
        }
    }

    internal void Reset()
    {
        gear = 0;
        shiftElapsed = ShiftInterval;
        upshifting = false;
    }

    internal float GetRoadRpm(float speed, float rpm, float upshiftRpm, float downshiftRpm,
        bool accelerating, float deltaTime)
    {
        shiftElapsed = Mathf.Min(ShiftInterval, shiftElapsed + deltaTime);
        if (shiftElapsed >= ShiftInterval)
        {
            float roadRpm = speed * rpmPerKmh[gear];
            // Let the audible rev reach the shift point even during a fast launch.
            if (accelerating && gear < rpmPerKmh.Length - 1 &&
                roadRpm >= upshiftRpm && rpm >= upshiftRpm - 450f)
            {
                BeginShift(1, rpm, upshiftDuration);
            }
            else if (accelerating && gear > 0 && roadRpm <= downshiftRpm &&
                speed * rpmPerKmh[gear - 1] <= upshiftRpm - ShiftHysteresisRpm)
            {
                // Pick a usable gear in one shift after a long coast.
                int lowerGear = gear - 1;
                while (lowerGear > 0 && speed * rpmPerKmh[lowerGear] < downshiftRpm &&
                    speed * rpmPerKmh[lowerGear - 1] <= upshiftRpm - ShiftHysteresisRpm)
                {
                    lowerGear--;
                }
                BeginShift(lowerGear - gear, rpm, downshiftDuration);
            }
        }

        return speed * rpmPerKmh[gear];
    }

    internal float UpdateRpm(float rpm, float targetRpm, float response, float deltaTime)
    {
        if (shiftElapsed < shiftDuration)
            return Mathf.SmoothStep(rpmBeforeShift, targetRpm, shiftElapsed / shiftDuration);

        return Mathf.Lerp(rpm, targetRpm, 1f - Mathf.Exp(-response * deltaTime));
    }

    private void BeginShift(int direction, float rpm, float duration)
    {
        gear += direction;
        rpmBeforeShift = rpm;
        shiftDuration = duration;
        shiftElapsed = 0f;
        upshifting = direction > 0;
    }
}
