using UnityEngine;

[RequireComponent(typeof(FerrariDriveController))]
[DisallowMultipleComponent]
public sealed class FerrariEngineAudio : MonoBehaviour
{
    private const float IdleRpm = 755f;
    private const float IdleBlendStartRpm = 960f;
    private const float RedlineRpm = 9000f;
    private const float LaunchRpmSpan = 1750f;

    // RPM of the six edited recordings, ordered from idle to full load.
    private static readonly float[] ClipRpms = { 742.5f, 1410f, 2535f, 3600f, 5130f, 6585f };
    private static readonly float[] RpmPerKmh = { 126f, 90f, 67f, 52f, 43f, 36f, 30f };

    [SerializeField] private AudioClip ignition;
    [SerializeField] private AudioClip[] engineLoops = new AudioClip[6];
    [SerializeField] private Vector3 exhaustPosition = new Vector3(0f, 0.54f, -1.9f);
    [SerializeField, Range(0f, 1f)] private float volume = 0.82f;

    private FerrariDriveController driver;
    private AudioSource starter;
    private AudioSource[] voices;
    private AudioLowPassFilter throttleFilter;
    private readonly EngineAudioGearbox gearbox = new EngineAudioGearbox(RpmPerKmh, 0.13f, 0.18f);
    private bool running;
    private float rpm;
    private float load;
    private float reverseMix;
    private double startTime;

    private void Awake()
    {
        driver = GetComponent<FerrariDriveController>();
        if (engineLoops == null || engineLoops.Length != ClipRpms.Length)
            return;

        foreach (AudioClip clip in engineLoops)
        {
            if (clip == null)
                return;
        }

        var emitter = new GameObject("Mesin Ferrari");
        emitter.transform.SetParent(transform, false);
        emitter.transform.localPosition = exhaustPosition;

        starter = CreateSource(emitter, ignition, false);
        voices = new AudioSource[engineLoops.Length];
        for (int i = 0; i < voices.Length; i++)
            voices[i] = CreateSource(emitter, engineLoops[i], true);

        throttleFilter = emitter.AddComponent<AudioLowPassFilter>();
        throttleFilter.cutoffFrequency = 22000f;
        throttleFilter.lowpassResonanceQ = 1f;
    }

    private static AudioSource CreateSource(GameObject emitter, AudioClip clip, bool loop)
    {
        AudioSource source = emitter.AddComponent<AudioSource>();
        source.clip = clip;
        source.playOnAwake = false;
        source.loop = loop;
        source.volume = 0f;
        source.spatialBlend = 0.80f;
        source.dopplerLevel = 0f;
        source.minDistance = 4.5f;
        source.maxDistance = 42f;
        source.rolloffMode = AudioRolloffMode.Custom;
        source.SetCustomCurve(AudioSourceCurveType.CustomRolloff,
            new AnimationCurve(
                new Keyframe(0f, 1f, 0f, 0f),
                new Keyframe(0.11f, 0.94f, -4f, -4f),
                new Keyframe(0.35f, 0.32f, -1.6f, -1.6f),
                new Keyframe(1f, 0f, 0f, 0f)));
        return source;
    }

    private void LateUpdate()
    {
        if (voices == null)
            return;

        if (!driver.isActiveAndEnabled || !driver.IsDriving)
        {
            if (running)
                StopEngine();
            return;
        }

        if (!running)
            StartEngine();

        float dt = Time.deltaTime;
        float pedal = driver.AudioDriveInput;
        float speed = driver.ForwardSpeedKmh;
        float throttle = Mathf.Abs(pedal);
        bool reversing = pedal < 0f || (pedal == 0f && (speed < -0.1f || (speed <= 0.1f && reverseMix > 0f)));
        load = Mathf.Lerp(load, throttle, 1f - Mathf.Exp(-(throttle > load ? 11f : 8f) * dt));
        reverseMix = Mathf.MoveTowards(reverseMix, reversing ? 1f : 0f, 7f * dt);

        float secondsRunning = (float)(AudioSettings.dspTime - startTime);
        float targetRpm = GetTargetRpm(speed, pedal, reversing, secondsRunning, dt);
        float rpmResponse = reversing ? 6f : (pedal > 0.15f && speed >= 2f ? 11f : 5f);
        rpm = gearbox.UpdateRpm(rpm, targetRpm, rpmResponse, dt);

        float startupFade = ignition == null ? 1f : Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(0.62f, ignition.length - 0.12f, secondsRunning));
        float shiftCut = gearbox.UpshiftCut;
        float intensity = Mathf.Lerp(0.44f, 0.96f, load) * Mathf.Lerp(1f, 0.76f, reverseMix * load);

        if (throttleFilter != null)
        {
            float exhaustLoad = load * (1f - 0.35f * shiftCut);
            float overrun = Mathf.InverseLerp(1100f, 2600f, rpm) * (1f - exhaustLoad);
            float onThrottleCutoff = Mathf.Lerp(22000f, 7600f, reverseMix);
            float targetCutoff = (ignition != null && secondsRunning < ignition.length)
                ? 22000f
                : onThrottleCutoff * Mathf.Pow(4500f / onThrottleCutoff, overrun);
            throttleFilter.cutoffFrequency = Mathf.Lerp(throttleFilter.cutoffFrequency, targetCutoff, 1f - Mathf.Exp(-8f * dt));
        }

        MixLayers(rpm, volume * startupFade * intensity * (1f - 0.25f * shiftCut));
    }

    private float GetTargetRpm(float speed, float pedal, bool reversing, float secondsRunning, float dt)
    {
        if (reversing)
        {
            gearbox.Reset();
            float reverseSpeed = Mathf.Max(0f, -speed);
            float rollingRpm = Mathf.Min(1750f, reverseSpeed * 48f);
            float poweredRpm = Mathf.Clamp(360f + reverseSpeed * 65f, 630f, 2445f);
            return IdleRpm + Mathf.Lerp(rollingRpm, poweredRpm, load);
        }

        if (speed < 2f)
        {
            gearbox.Reset();
            // Variasi RPM organik saat idle + sisa flare starter, memudar halus saat digas.
            float idleWeight = 1f - Mathf.Clamp01(load * 5f);
            float idleLope = (Mathf.Sin(secondsRunning * 2.3f) * 7f + Mathf.Sin(secondsRunning * 5.1f) * 4f) * idleWeight;
            float startupFlare = ignition != null && secondsRunning < 0.85f ? 480f * idleWeight : 0f;
            float revSpan = driver.IsBraking ? 5850f : LaunchRpmSpan;
            return IdleRpm + idleLope + startupFlare + load * revSpan;
        }

        float shiftUpRpm = Mathf.Lerp(5100f, 8500f, pedal);
        float shiftDownRpm = Mathf.Lerp(2100f, 4400f, pedal);
        float roadRpm = gearbox.GetRoadRpm(speed, rpm, shiftUpRpm, shiftDownRpm, pedal > 0.15f, dt);

        // Let the revs settle during free rolling while the drivetrain holds the gear.
        float coastRpm = Mathf.Lerp(IdleRpm, roadRpm, 0.77f);
        float coupledRpm = Mathf.Lerp(coastRpm, roadRpm, load);
        float launchRpm = IdleRpm + LaunchRpmSpan * load;
        return Mathf.Clamp(Mathf.Max(launchRpm, coupledRpm), IdleRpm, RedlineRpm);
    }

    private void MixLayers(float engineRpm, float gain)
    {
        if (engineRpm <= IdleBlendStartRpm)
        {
            voices[0].pitch = Mathf.Clamp(engineRpm / ClipRpms[0], 0.45f, 2.1f);
            voices[0].volume = gain;
            for (int i = 1; i < voices.Length; i++)
                voices[i].volume = 0f;
            return;
        }

        int high = 1;
        while (high < ClipRpms.Length - 1 && engineRpm > ClipRpms[high])
            high++;

        int low = high - 1;
        float lowRpm = low == 0 ? IdleBlendStartRpm : ClipRpms[low];
        float blend = Mathf.InverseLerp(Mathf.Log(lowRpm), Mathf.Log(ClipRpms[high]), Mathf.Log(engineRpm));
        blend = Mathf.SmoothStep(0f, 1f, blend);

        for (int i = 0; i < voices.Length; i++)
        {
            float weight = i == low ? Mathf.Cos(blend * Mathf.PI * 0.5f) :
                (i == high ? Mathf.Sin(blend * Mathf.PI * 0.5f) : 0f);
            voices[i].pitch = Mathf.Clamp(engineRpm / ClipRpms[i], 0.45f, 2.1f);
            voices[i].volume = gain * weight;
        }
    }

    private void StartEngine()
    {
        running = true;
        gearbox.Reset();
        rpm = ignition != null ? 1380f : IdleRpm;
        load = 0f;
        reverseMix = 0f;
        startTime = AudioSettings.dspTime;
        if (throttleFilter != null)
            throttleFilter.cutoffFrequency = 22000f;

        MixLayers(rpm, 0f);
        foreach (AudioSource voice in voices)
            voice.Play();

        if (starter.clip != null)
        {
            starter.volume = volume;
            starter.Play();
        }
    }

    private void OnDisable()
    {
        if (running)
            StopEngine();
    }

    private void StopEngine()
    {
        running = false;
        starter.Stop();
        foreach (AudioSource voice in voices)
            voice.Stop();
    }
}
