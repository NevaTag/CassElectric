using UnityEngine;

namespace CassPrototype
{
    // Procedural audio for CASS'S PROTOTYPE. No imported wav files needed:
    //  - ambience: looping wind bed + low drone (AMBIENCE slider)
    //  - scooter: looping motor whine + road hiss, pitch/volume follow speed and wheelies (SCOOTER slider)
    //  - one-shot cues: wheelie start, trick, loop-out thud, level-up chime, UI click (SOUND FX slider)
    // All scaled by MASTER volume. Levels come from GameSettings.
    [DisallowMultipleComponent]
    public class GameAudio : MonoBehaviour
    {
        public ScooterController scooter;
        public CashLevelSystem economy;
        [Range(0f, 1f)] public float outputTrim = 1f;

        [Header("MIX TRIM")]
        public float ambienceTrim = 0.55f;
        public float engineTrim = 0.60f;
        public float roadTrim = 0.40f;

        public bool HasClips => ambienceClip != null && engineClip != null && roadClip != null && sfxSource != null;
        public float CurrentAmbienceVolume => ambienceGain;
        public float CurrentEngineVolume => engineGain;
        public float CurrentRoadVolume => roadGain;

        const int SAMPLE_RATE = 44100;

        static GameAudio s_Instance;

        AudioSource ambienceSource;
        AudioSource engineSource;
        AudioSource roadSource;
        AudioSource sfxSource;

        AudioClip ambienceClip;
        AudioClip engineClip;
        AudioClip roadClip;
        AudioClip wheelieClip;
        AudioClip trickClip;
        AudioClip loopOutClip;
        AudioClip crashClip;
        AudioClip levelUpClip;
        AudioClip clickClip;

        float ambienceGain;
        float engineGain;
        float roadGain;
        bool subscribed;

        void Awake()
        {
            s_Instance = this;
            BuildSources();
            BuildClips();
        }

        void Start()
        {
            if (scooter == null) scooter = FindFirstObjectByType<ScooterController>();
            if (economy == null) economy = FindFirstObjectByType<CashLevelSystem>();
            Subscribe();
            if (ambienceSource != null && !ambienceSource.isPlaying) ambienceSource.Play();
        }

        void OnEnable()
        {
            Subscribe();
            if (ambienceSource != null && !ambienceSource.isPlaying) ambienceSource.Play();
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        void OnDestroy()
        {
            Unsubscribe();
            if (s_Instance == this) s_Instance = null;
        }

        void Subscribe()
        {
            if (subscribed || economy == null) return;
            economy.Cue += OnCue;
            subscribed = true;
        }

        void Unsubscribe()
        {
            if (!subscribed || economy == null) return;
            economy.Cue -= OnCue;
            subscribed = false;
        }

        // ---------------- runtime mixing ----------------

        void Update()
        {
            float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            float master = GameSettings.MasterVolume * outputTrim;

            // Ambience bed always runs; volume follows the AMBIENCE slider.
            float ambTarget = master * GameSettings.AmbienceVolume * ambienceTrim;
            ambienceGain = Mathf.MoveTowards(ambienceGain, ambTarget, dt * 0.9f);
            if (ambienceSource != null)
            {
                ambienceSource.volume = ambienceGain;
                if (!ambienceSource.isPlaying) ambienceSource.Play();
            }

            // Scooter motor + road noise only while riding (and not paused).
            float engineTarget = 0f;
            float roadTarget = 0f;
            float pitchTarget = 0.55f;

            if (scooter != null && scooter.IsMounted && !PauseMenu.IsPaused)
            {
                float maxMps = Mathf.Max(1f, GameSettings.MaxSpeedMs);
                float speed01 = Mathf.Clamp01(Mathf.Abs(scooter.SpeedMps) / maxMps);
                float wheelie01 = Mathf.Clamp01(Mathf.Abs(scooter.WheelieAngle) / 45f);
                float scooterMix = master * GameSettings.ScooterVolume;

                engineTarget = scooterMix * engineTrim * (0.30f + 0.50f * speed01 + 0.14f * wheelie01);
                roadTarget = scooterMix * roadTrim * (0.25f + 0.75f * speed01);
                pitchTarget = 0.55f + 1.30f * speed01 + 0.10f * wheelie01;
            }

            engineGain = Mathf.MoveTowards(engineGain, engineTarget, dt * 1.6f);
            roadGain = Mathf.MoveTowards(roadGain, roadTarget, dt * 1.4f);

            if (engineSource != null)
            {
                engineSource.volume = engineGain;
                engineSource.pitch = Mathf.Lerp(engineSource.pitch, pitchTarget, 1f - Mathf.Exp(-6f * dt));
                if (engineGain > 0.002f)
                {
                    if (!engineSource.isPlaying) engineSource.Play();
                }
                else if (engineSource.isPlaying) engineSource.Stop();
            }

            if (roadSource != null)
            {
                roadSource.volume = roadGain;
                float roadPitch = 0.80f + 0.55f * Mathf.Clamp01((pitchTarget - 0.5f) / 1.35f);
                roadSource.pitch = Mathf.Lerp(roadSource.pitch, roadPitch, 1f - Mathf.Exp(-5f * dt));
                if (roadGain > 0.002f)
                {
                    if (!roadSource.isPlaying) roadSource.Play();
                }
                else if (roadSource.isPlaying) roadSource.Stop();
            }
        }

        void OnCue(SfxCue cue)
        {
            if (sfxSource == null) return;
            float vol = GameSettings.MasterVolume * outputTrim * GameSettings.SfxVolume;
            AudioClip clip;
            float gain;
            switch (cue)
            {
                case SfxCue.WHEELIE_START: clip = wheelieClip; gain = 0.75f; break;
                case SfxCue.TRICK: clip = trickClip; gain = 0.90f; break;
                case SfxCue.LOOP_OUT: clip = loopOutClip; gain = 0.95f; break;
                case SfxCue.CRASH: clip = crashClip; gain = 1.00f; break;
                case SfxCue.LEVEL_UP: clip = levelUpClip; gain = 1.00f; break;
                default: clip = null; gain = 0f; break;
            }
            if (clip != null) sfxSource.PlayOneShot(clip, Mathf.Clamp01(vol * gain));
        }

        public static void PlayUiClick()
        {
            if (s_Instance == null) return;
            s_Instance.PlayClickInternal();
        }

        void PlayClickInternal()
        {
            if (sfxSource == null || clickClip == null) return;
            float vol = GameSettings.MasterVolume * outputTrim * GameSettings.SfxVolume * 0.55f;
            sfxSource.PlayOneShot(clickClip, Mathf.Clamp01(vol));
        }

        // ---------------- source + clip setup ----------------

        void BuildSources()
        {
            ambienceSource = MakeSource("AUDIO_AMBIENCE", true);
            engineSource = MakeSource("AUDIO_SCOOTER_MOTOR", true);
            roadSource = MakeSource("AUDIO_SCOOTER_ROAD", true);
            sfxSource = MakeSource("AUDIO_SFX", false);
            engineSource.pitch = 0.55f;
            roadSource.pitch = 0.80f;
        }

        AudioSource MakeSource(string name, bool loop)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.volume = 0f;
            src.priority = 64;
            return src;
        }

        void BuildClips()
        {
            ambienceClip = MakeAmbience();
            engineClip = MakeEngine();
            roadClip = MakeRoadNoise();
            wheelieClip = MakeWheelieStart();
            trickClip = MakeTrick();
            loopOutClip = MakeLoopOut();
            crashClip = MakeCrash();
            levelUpClip = MakeLevelUp();
            clickClip = MakeClick();

            ambienceSource.clip = ambienceClip;
            engineSource.clip = engineClip;
            roadSource.clip = roadClip;
        }

        static AudioClip Finish(string name, float[] data, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < data.Length; i++)
            {
                float a = data[i] < 0f ? -data[i] : data[i];
                if (a > max) max = a;
            }
            float scale = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= scale;
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SAMPLE_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        static void FadeEdges(float[] data, int sampleRate, float seconds)
        {
            int f = Mathf.Min(data.Length / 2, Mathf.RoundToInt(sampleRate * seconds));
            if (f <= 0) return;
            for (int i = 0; i < f; i++)
            {
                float k = (float)i / f;
                data[i] *= k;
                data[data.Length - 1 - i] *= k;
            }
        }

        // Overlap-add the extra tail into the head so the loop seam is continuous.
        static float[] LoopCrossfade(float[] raw, int length, int fade)
        {
            float[] outData = new float[length];
            for (int i = 0; i < length; i++)
            {
                if (i < fade)
                {
                    float k = (float)i / fade;
                    outData[i] = raw[i] * k + raw[length + i] * (1f - k);
                }
                else outData[i] = raw[i];
            }
            return outData;
        }

        // ---- ambience: wind bed + low drone, 5 s seamless loop ----

        AudioClip MakeAmbience()
        {
            const int seconds = 5;
            int n = SAMPLE_RATE * seconds;
            int fade = SAMPLE_RATE / 2;
            float[] raw = new float[n + fade];
            System.Random rng = new System.Random(20191);
            float lpLow = 0f, lpMid = 0f, lpHigh = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lpLow += 0.020f * (white - lpLow);
                lpMid += 0.080f * (white - lpMid);
                lpHigh += 0.400f * (white - lpHigh);

                float gustLow = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * t / seconds + 0.4f);
                float gustMid = 0.45f + 0.55f * Mathf.Sin(2f * Mathf.PI * 2f * t / seconds + 1.7f);
                float gustHigh = 0.35f + 0.65f * Mathf.Sin(2f * Mathf.PI * 3f * t / seconds + 0.2f);

                float wind = lpLow * 2.6f * gustLow + lpMid * 0.55f * gustMid + lpHigh * 0.08f * gustHigh;

                // Integer cycles over the 5 s loop keep the tonal bed seamless.
                float drone = 0.055f * Mathf.Sin(2f * Mathf.PI * 55f * t)
                            + 0.030f * Mathf.Sin(2f * Mathf.PI * 110f * t + 0.8f)
                            + 0.012f * Mathf.Sin(2f * Mathf.PI * 165f * t + 1.9f);

                raw[i] = wind + drone;
            }

            float[] data = LoopCrossfade(raw, n, fade);
            return Finish("CASS_AMBIENCE", data, 0.55f);
        }

        // ---- scooter motor: electric whirr, 1 s seamless loop (pitch driven at runtime) ----

        AudioClip MakeEngine()
        {
            int n = SAMPLE_RATE; // 1 second
            float[] data = new float[n];
            float f0 = 65f; // 65 cycles per loop
            float[] harmonics = { 1.0f, 0.55f, 0.42f, 0.24f, 0.17f, 0.11f, 0.08f, 0.05f };
            System.Random rng = new System.Random(4411);
            float grain = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float fm = 0.14f * Mathf.Sin(2f * Mathf.PI * 7f * t);
                float sum = 0f;
                for (int k = 0; k < harmonics.Length; k++)
                    sum += harmonics[k] * Mathf.Sin(2f * Mathf.PI * (k + 1) * f0 * t + (k + 1) * fm);
                float throb = 0.84f + 0.16f * Mathf.Sin(2f * Mathf.PI * 11f * t);
                float whine = 0.09f * Mathf.Sin(2f * Mathf.PI * 390f * t) * (0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 13f * t));

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                grain += 0.25f * (white - grain);

                data[i] = sum * 0.36f * throb + whine + grain * 0.05f;
            }

            return Finish("CASS_ENGINE", data, 0.80f);
        }

        // ---- road / tyre hiss, 1 s seamless loop ----

        AudioClip MakeRoadNoise()
        {
            int n = SAMPLE_RATE;
            int fade = SAMPLE_RATE / 5;
            float[] raw = new float[n + fade];
            System.Random rng = new System.Random(90210);
            float lp = 0f, hp = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.35f * (white - lp);
                hp += 0.03f * (lp - hp);
                raw[i] = (lp - hp) * 0.9f + lp * 0.25f;
            }

            float[] data = LoopCrossfade(raw, n, fade);
            return Finish("CASS_ROAD", data, 0.55f);
        }

        // ---- one-shot SFX ----

        AudioClip MakeWheelieStart()
        {
            int n = Mathf.RoundToInt(SAMPLE_RATE * 0.32f);
            float[] data = new float[n];
            float phase1 = 0f, phase2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float u = t / 0.32f;
                float freq = Mathf.Lerp(440f, 920f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 1.6f)));
                phase1 += 2f * Mathf.PI * freq / SAMPLE_RATE;
                phase2 += 2f * Mathf.PI * freq * 1.5f / SAMPLE_RATE;
                float env = Mathf.Exp(-t * 9.5f) * Mathf.Clamp01(t * 160f);
                data[i] = (Mathf.Sin(phase1) + 0.35f * Mathf.Sin(phase2)) * env;
            }
            FadeEdges(data, SAMPLE_RATE, 0.004f);
            return Finish("CASS_WHEELIE", data, 0.75f);
        }

        AudioClip MakeTrick()
        {
            int n = Mathf.RoundToInt(SAMPLE_RATE * 0.46f);
            float[] data = new float[n];
            System.Random rng = new System.Random(777);
            float bp = 0f, bp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                bp += 0.22f * (white - bp);
                bp2 += 0.05f * (bp - bp2);
                float whoosh = (bp - bp2) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.30f)) * 0.9f;

                float chimeT = t - 0.05f;
                float chime = 0f;
                if (chimeT > 0f)
                {
                    float env = Mathf.Exp(-chimeT * 7.5f) * Mathf.Clamp01(chimeT * 250f);
                    chime = (Mathf.Sin(2f * Mathf.PI * 880f * chimeT)
                           + 0.55f * Mathf.Sin(2f * Mathf.PI * 1318.5f * chimeT)
                           + 0.22f * Mathf.Sin(2f * Mathf.PI * 1760f * chimeT)) * env;
                }
                data[i] = whoosh * 0.5f + chime * 0.75f;
            }
            FadeEdges(data, SAMPLE_RATE, 0.004f);
            return Finish("CASS_TRICK", data, 0.80f);
        }

        AudioClip MakeLoopOut()
        {
            int n = Mathf.RoundToInt(SAMPLE_RATE * 0.55f);
            float[] data = new float[n];
            System.Random rng = new System.Random(31415);
            float phase = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float freq = Mathf.Lerp(190f, 62f, Mathf.Clamp01(t / 0.35f));
                phase += 2f * Mathf.PI * freq / SAMPLE_RATE;
                float thud = Mathf.Sin(phase) * Mathf.Exp(-t * 7.0f) * Mathf.Clamp01(t * 220f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.06f * (white - lp);
                float crunch = lp * 2.2f * Mathf.Exp(-t * 12f);
                data[i] = thud * 0.9f + crunch * 0.75f;
            }
            FadeEdges(data, SAMPLE_RATE, 0.005f);
            return Finish("CASS_LOOPOUT", data, 0.85f);
        }

        // Hard crash: low body impact + metallic scrape tail.
        AudioClip MakeCrash()
        {
            int n = Mathf.RoundToInt(SAMPLE_RATE * 0.70f);
            float[] data = new float[n];
            System.Random rng = new System.Random(27182);
            float phase = 0f, lp = 0f, scrape = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float freq = Mathf.Lerp(150f, 42f, Mathf.Clamp01(t / 0.22f));
                phase += 2f * Mathf.PI * freq / SAMPLE_RATE;
                float thud = Mathf.Sin(phase) * Mathf.Exp(-t * 8.5f) * Mathf.Clamp01(t * 260f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.05f * (white - lp);
                float crunch = lp * 2.4f * Mathf.Exp(-t * 10f) * Mathf.Clamp01(t * 300f);

                // Metallic scrape tail: band-limited noise ringing out after the hit.
                scrape += 0.09f * (white - scrape);
                float ring = Mathf.Sin(2f * Mathf.PI * 310f * t) * 0.25f + scrape * 1.6f;
                float tail = ring * Mathf.Clamp01((t - 0.05f) * 18f) * Mathf.Exp(-t * 5.2f);

                data[i] = thud * 0.95f + crunch * 0.85f + tail * 0.55f;
            }
            FadeEdges(data, SAMPLE_RATE, 0.005f);
            return Finish("CASS_CRASH", data, 0.95f);
        }

        AudioClip MakeLevelUp()
        {
            int n = Mathf.RoundToInt(SAMPLE_RATE * 0.95f);
            float[] data = new float[n];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f };
            float[] starts = { 0.00f, 0.11f, 0.22f, 0.33f };
            for (int s = 0; s < notes.Length; s++)
            {
                float f = notes[s];
                float t0 = starts[s];
                float gain = s == notes.Length - 1 ? 0.95f : 0.7f;
                float ring = s == notes.Length - 1 ? 0.30f : 0.16f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / SAMPLE_RATE - t0;
                    if (t < 0f) continue;
                    float env = Mathf.Clamp01(t * 180f) * Mathf.Exp(-t / ring);
                    data[i] += gain * env * (Mathf.Sin(2f * Mathf.PI * f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 2f * t));
                }
            }
            FadeEdges(data, SAMPLE_RATE, 0.005f);
            return Finish("CASS_LEVELUP", data, 0.80f);
        }

        AudioClip MakeClick()
        {
            int n = Mathf.RoundToInt(SAMPLE_RATE * 0.07f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float env = Mathf.Exp(-t * 80f) * Mathf.Clamp01(t * 1200f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * 1320f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * 660f * t)) * env;
            }
            FadeEdges(data, SAMPLE_RATE, 0.002f);
            return Finish("CASS_CLICK", data, 0.60f);
        }
    }
}
