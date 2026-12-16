using UnityEngine;

/// <summary>
/// Mensimulasikan audio mesin Honda Civic Si Gen 4 (EF, B16A DOHC VTEC) lengkap dengan efek VTEC kick-in di putaran tinggi.
/// </summary>
[RequireComponent(typeof(UniversalCarDriveController))]
[DisallowMultipleComponent]
public sealed class CivicVtecEngineAudio : MonoBehaviour
{
    private const float IdleRpm = 780f;
    private const float IdleBlendStartRpm = 980f;
    private const float VtecEngageRpm = 5450f;
    private const float RedlineRpm = 8400f;
    private const float LaunchRpmSpan = 2100f;

    // RPM masing-masing klip hasil ekstraksi, urut dari idle sampai VTEC redline.
    private static readonly float[] ClipRpms = { 777f, 1197f, 2322f, 3255f, 5523f, 7719f };
    // Rasio gigi pendek khas girboks 5-percepatan B16A agar VTEC terasa di jalan kampus.
    private static readonly float[] RpmPerKmh = { 155f, 102f, 74f, 56f, 44f };

    [SerializeField] private AudioClip ignition;
    [SerializeField] private AudioClip[] engineLoops = new AudioClip[6];
    [SerializeField] private Vector3 exhaustPosition = new Vector3(0f, 0.45f, -1.85f);
    [SerializeField, Range(0f, 1f)] private float volume = 0.80f;

    private UniversalCarDriveController driver;
    private AudioSource starter;
    private AudioSource[] voices;
    private AudioLowPassFilter throttleFilter;
    private readonly EngineAudioGearbox gearbox = new EngineAudioGearbox(RpmPerKmh, 0.24f, 0.21f);
    private bool running;
    private float rpm;
    private float load;
    private float reverseMix;
    private float vtecEngage;
    private double startTime;

    private void Awake()
    {
        driver = GetComponent<UniversalCarDriveController>();
        if (engineLoops == null || engineLoops.Length != ClipRpms.Length)
            return;

        foreach (AudioClip clip in engineLoops)
        {
            if (clip == null)
                return;
        }

        var emitter = new GameObject("Mesin Civic B16A");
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
        source.spatialBlend = 0.62f;
        source.dopplerLevel = 0f;
        source.minDistance = 6f;
        source.maxDistance = 45f;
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
        float rpmResponse = reversing ? 5.5f : (pedal > 0.15f && speed >= 2f ? 9f : 4.6f);
        rpm = gearbox.UpdateRpm(rpm, targetRpm, rpmResponse, dt);

        // Fade in the high-cam bite around the crossover instead of jumping between recordings.
        float highCamRpm = Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(VtecEngageRpm - 250f, VtecEngageRpm + 250f, rpm));
        float highCamLoad = Mathf.InverseLerp(0.20f, 0.55f, load) * (1f - reverseMix);
        vtecEngage = Mathf.Lerp(vtecEngage, highCamRpm * highCamLoad, 1f - Mathf.Exp(-12f * dt));

        float startupFade = ignition == null ? 1f : Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(0.65f, ignition.length - 0.15f, secondsRunning));
        float shiftCut = gearbox.UpshiftCut;
        float baseIntensity = Mathf.Lerp(0.49f, 0.94f, load) * Mathf.Lerp(1f, 0.78f, reverseMix * load);
        float vtecBoost = 1f + 0.24f * vtecEngage;

        if (throttleFilter != null)
        {
            float exhaustLoad = load * (1f - 0.50f * shiftCut);
            float overrun = Mathf.InverseLerp(1100f, 2500f, rpm) * (1f - exhaustLoad);
            float onThrottleCutoff = Mathf.Lerp(Mathf.Lerp(16000f, 22000f, vtecEngage), 6900f, reverseMix);
            float targetCutoff = (ignition != null && secondsRunning < ignition.length)
                ? 22000f
                : onThrottleCutoff * Mathf.Pow(3900f / onThrottleCutoff, overrun);
            throttleFilter.cutoffFrequency = Mathf.Lerp(throttleFilter.cutoffFrequency, targetCutoff, 1f - Mathf.Exp(-8f * dt));
        }

        MixLayers(rpm, Mathf.Min(1f, volume * startupFade * baseIntensity * vtecBoost * (1f - 0.40f * shiftCut)));
    }

    private float GetTargetRpm(float speed, float pedal, bool reversing, float secondsRunning, float dt)
    {
        if (reversing)
        {
            gearbox.Reset();
            float reverseSpeed = Mathf.Max(0f, -speed);
            float rollingRpm = Mathf.Min(1550f, reverseSpeed * 42f);
            float poweredRpm = Mathf.Clamp(360f + reverseSpeed * 60f, 585f, 2220f);
            return IdleRpm + Mathf.Lerp(rollingRpm, poweredRpm, load);
        }

        if (speed < 2f)
        {
            gearbox.Reset();
            float idleWeight = 1f - Mathf.Clamp01(load * 5f);
            float idleLope = (Mathf.Sin(secondsRunning * 2.5f) * 8f + Mathf.Sin(secondsRunning * 5.7f) * 4f) * idleWeight;
            float startupFlare = ignition != null && secondsRunning < 0.85f ? 420f * idleWeight : 0f;
            // Tahan Spasi + W untuk blayer sampai VTEC 8.000 RPM, atau gas ringan di tempat.
            float revSpan = driver.IsBraking ? 7220f : LaunchRpmSpan;
            return IdleRpm + idleLope + startupFlare + load * revSpan;
        }

        float shiftUpRpm = Mathf.Lerp(4600f, 8200f, pedal);
        float shiftDownRpm = Mathf.Lerp(2100f, 3950f, pedal);
        float roadRpm = gearbox.GetRoadRpm(speed, rpm, shiftUpRpm, shiftDownRpm, pedal > 0.15f, dt);

        float coastRpm = Mathf.Lerp(IdleRpm, roadRpm, 0.74f);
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
        rpm = ignition != null ? 1320f : IdleRpm;
        load = 0f;
        reverseMix = 0f;
        vtecEngage = 0f;
        startTime = AudioSettings.dspTime;
        if (throttleFilter != null)
            throttleFilter.cutoffFrequency = 22000f;

        MixLayers(rpm, 0f);
        foreach (AudioSource voice in voices)
            voice.Play();

        if (starter.clip != null)
        {
            starter.volume = Mathf.Min(1f, volume * 1.2f);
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
