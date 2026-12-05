using System;
using System.Collections;
using UnityEngine;

namespace Audio
{
    /// <summary>
    /// Audio Feedback Engine (Singleton):
    /// Procedurally synthesizes and plays clean, lightweight audio feedback for:
    /// - Part docking (RAM, GPU, Motherboard, etc.) -> PlaySnapSound()
    /// - Cable connections -> PlayCableClick()
    /// - Main Power Switch toggle -> PlayPowerSwitch()
    /// - Case and cooler airflow hum loop with pitch ramping -> PlayFanLoop(bool active)
    /// - Diagnostic POST failure alert beeps -> PlayErrorBeepTwice()
    /// </summary>
    public class BuildAudioFeedback : MonoBehaviour
    {
        private static BuildAudioFeedback _instance;
        public static BuildAudioFeedback Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<BuildAudioFeedback>();
                    if (_instance == null)
                    {
                        var go = new GameObject("BuildAudioFeedback");
                        _instance = go.AddComponent<BuildAudioFeedback>();
                        DontDestroyOnLoad(go);
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Audio Sources")]
        [SerializeField] private AudioSource oneShotSource;
        [SerializeField] private AudioSource fanLoopSource;

        [Header("Fan Airflow Ramping")]
        [SerializeField] private float targetFanVolume = 0.35f;
        [SerializeField] private float targetFanPitch = 1.0f;
        [SerializeField] private float fanRampSpeed = 1.2f;

        private AudioClip snapClip;
        private AudioClip cableClickClip;
        private AudioClip powerSwitchClip;
        private AudioClip doubleErrorBeepClip;
        private AudioClip fanAirflowLoopClip;

        private bool isFanLoopActive = false;
        private Coroutine fanRampCoroutine;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            EnsureAudioSources();
            SynthesizeProceduralClips();
        }

        private void EnsureAudioSources()
        {
            if (oneShotSource == null)
            {
                oneShotSource = gameObject.AddComponent<AudioSource>();
                oneShotSource.playOnAwake = false;
                oneShotSource.spatialBlend = 0f; // 2D UI / direct feedback
            }

            if (fanLoopSource == null)
            {
                fanLoopSource = gameObject.AddComponent<AudioSource>();
                fanLoopSource.playOnAwake = false;
                fanLoopSource.loop = true;
                fanLoopSource.spatialBlend = 0.35f; // Slight stereo spatial depth
                fanLoopSource.volume = 0f;
                fanLoopSource.pitch = 0.4f;
            }
        }

        private void Update()
        {
            // Smoothly ramp fan airflow volume and pitch in real time
            if (fanLoopSource != null)
            {
                if (isFanLoopActive)
                {
                    if (!fanLoopSource.isPlaying && fanAirflowLoopClip != null)
                    {
                        fanLoopSource.clip = fanAirflowLoopClip;
                        fanLoopSource.Play();
                    }
                    fanLoopSource.volume = Mathf.MoveTowards(fanLoopSource.volume, targetFanVolume, fanRampSpeed * Time.deltaTime);
                    fanLoopSource.pitch = Mathf.MoveTowards(fanLoopSource.pitch, targetFanPitch, fanRampSpeed * 0.8f * Time.deltaTime);
                }
                else
                {
                    if (fanLoopSource.isPlaying)
                    {
                        fanLoopSource.volume = Mathf.MoveTowards(fanLoopSource.volume, 0f, fanRampSpeed * 1.5f * Time.deltaTime);
                        fanLoopSource.pitch = Mathf.MoveTowards(fanLoopSource.pitch, 0.4f, fanRampSpeed * Time.deltaTime);
                        if (fanLoopSource.volume <= 0.005f)
                        {
                            fanLoopSource.Stop();
                        }
                    }
                }
            }
        }

        #region Public Audio API

        /// <summary>
        /// Plays a crisp mechanical snap/latch sound when Motherboard, RAM, or GPU finishes docking.
        /// </summary>
        public void PlaySnapSound()
        {
            if (oneShotSource == null) return;
            if (snapClip == null) snapClip = CreateSnapSoundClip();
            oneShotSource.pitch = UnityEngine.Random.Range(0.96f, 1.04f);
            oneShotSource.PlayOneShot(snapClip, 0.85f);
        }

        /// <summary>
        /// Plays a plastic terminal latch click when power or data cables connect.
        /// </summary>
        public void PlayCableClick()
        {
            if (oneShotSource == null) return;
            if (cableClickClip == null) cableClickClip = CreateCableClickClip();
            oneShotSource.pitch = UnityEngine.Random.Range(0.97f, 1.03f);
            oneShotSource.PlayOneShot(cableClickClip, 0.80f);
        }

        /// <summary>
        /// Plays a heavy mechanical toggle switch sound when "POWER ON" is pressed.
        /// </summary>
        public void PlayPowerSwitch()
        {
            if (oneShotSource == null) return;
            if (powerSwitchClip == null) powerSwitchClip = CreatePowerSwitchClip();
            oneShotSource.pitch = 1.0f;
            oneShotSource.PlayOneShot(powerSwitchClip, 0.95f);
        }

        /// <summary>
        /// Starts or stops the soft airflow hum loop with realistic pitch ramping.
        /// </summary>
        public void PlayFanLoop(bool active)
        {
            isFanLoopActive = active;
            EnsureAudioSources();
            if (active && fanAirflowLoopClip == null)
            {
                fanAirflowLoopClip = CreateFanAirflowClip();
            }
        }

        /// <summary>
        /// Sets the pitch and volume target for the fan loop (e.g. Quiet, Standard, Full Speed profiles).
        /// </summary>
        public void SetFanLoopTarget(float volume, float pitch)
        {
            targetFanVolume = Mathf.Clamp(volume, 0f, 1f);
            targetFanPitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
        }

        /// <summary>
        /// Emits two distinct short alert beeps on boot failure (e.g., 880Hz motherboard diagnostic code).
        /// </summary>
        public void PlayErrorBeepTwice()
        {
            if (oneShotSource == null) return;
            if (doubleErrorBeepClip == null) doubleErrorBeepClip = CreateDoubleErrorBeepClip();
            oneShotSource.pitch = 1.0f;
            oneShotSource.PlayOneShot(doubleErrorBeepClip, 0.85f);
        }

        #endregion

        #region Procedural Audio Synthesis

        private void SynthesizeProceduralClips()
        {
            if (snapClip == null) snapClip = CreateSnapSoundClip();
            if (cableClickClip == null) cableClickClip = CreateCableClickClip();
            if (powerSwitchClip == null) powerSwitchClip = CreatePowerSwitchClip();
            if (doubleErrorBeepClip == null) doubleErrorBeepClip = CreateDoubleErrorBeepClip();
            if (fanAirflowLoopClip == null) fanAirflowLoopClip = CreateFanAirflowClip();
        }

        private AudioClip CreateSnapSoundClip()
        {
            int sampleRate = 44100;
            float duration = 0.08f;
            int totalSamples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[totalSamples];
            var rng = new System.Random(42);

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 60f); // Fast decay
                // High frequency metallic/plastic click (2400 Hz) + body thud (280 Hz)
                float click = Mathf.Sin(2f * Mathf.PI * 2400f * t) * 0.6f;
                float thud = Mathf.Sin(2f * Mathf.PI * 280f * t) * 0.4f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.15f * Mathf.Exp(-t * 90f);

                data[i] = Mathf.Clamp((click + thud + noise) * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Build_SnapSound", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateCableClickClip()
        {
            int sampleRate = 44100;
            float duration = 0.05f;
            int totalSamples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[totalSamples];
            var rng = new System.Random(88);

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 90f);
                float click = Mathf.Sin(2f * Mathf.PI * 1850f * t) * 0.7f;
                float click2 = Mathf.Sin(2f * Mathf.PI * 3400f * t) * 0.3f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.2f * Mathf.Exp(-t * 120f);

                data[i] = Mathf.Clamp((click + click2 + noise) * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Build_CableClick", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreatePowerSwitchClip()
        {
            int sampleRate = 44100;
            float duration = 0.11f;
            int totalSamples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 35f);
                // Heavy tactile click: Low thud 140Hz + metallic ping 3100Hz
                float lowThud = Mathf.Sin(2f * Mathf.PI * 140f * t) * 0.65f;
                float metallic = Mathf.Sin(2f * Mathf.PI * 3150f * t) * 0.35f * Mathf.Exp(-t * 80f);
                float sub = Mathf.Sin(2f * Mathf.PI * 75f * t) * 0.3f;

                data[i] = Mathf.Clamp((lowThud + metallic + sub) * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Build_PowerSwitch", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateDoubleErrorBeepClip()
        {
            int sampleRate = 44100;
            float beepDuration = 0.11f;
            float pauseDuration = 0.08f;
            float totalDuration = (beepDuration * 2f) + pauseDuration;
            int totalSamples = Mathf.FloorToInt(sampleRate * totalDuration);
            float[] data = new float[totalSamples];

            int beep1Samples = Mathf.FloorToInt(beepDuration * sampleRate);
            int pauseSamples = Mathf.FloorToInt(pauseDuration * sampleRate);
            int startBeep2 = beep1Samples + pauseSamples;

            for (int i = 0; i < totalSamples; i++)
            {
                // Beep 1
                if (i < beep1Samples)
                {
                    float t = (float)i / sampleRate;
                    float env = Mathf.Sin((float)i / beep1Samples * Mathf.PI); // Smooth envelope
                    float val = Mathf.Sin(2f * Mathf.PI * 880f * t);
                    // Square-sine buzzer tone
                    float squareTone = val > 0f ? 0.35f : -0.35f;
                    data[i] = squareTone * env;
                }
                // Pause (silence)
                else if (i < startBeep2)
                {
                    data[i] = 0f;
                }
                // Beep 2
                else
                {
                    int sampleInBeep2 = i - startBeep2;
                    float t = (float)sampleInBeep2 / sampleRate;
                    float env = Mathf.Sin((float)sampleInBeep2 / beep1Samples * Mathf.PI);
                    float val = Mathf.Sin(2f * Mathf.PI * 880f * t);
                    float squareTone = val > 0f ? 0.35f : -0.35f;
                    data[i] = squareTone * env;
                }
            }

            AudioClip clip = AudioClip.Create("Build_DoubleErrorBeep", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip CreateFanAirflowClip()
        {
            int sampleRate = 44100;
            float duration = 2.0f; // 2s seamless loop
            int totalSamples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[totalSamples];
            var rng = new System.Random(1337);

            // Filter state for pink/brown low-pass wind noise
            float b0 = 0f, b1 = 0f, b2 = 0f;

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // Simple 3-pole lowpass filter for soft wind whoosh
                b0 = 0.99f * b0 + white * 0.05f;
                b1 = 0.96f * b1 + white * 0.10f;
                b2 = 0.88f * b2 + white * 0.20f;
                float filteredNoise = (b0 + b1 + b2) * 0.35f;

                // Motor harmonics (120 Hz and 240 Hz subtle hums)
                float motor1 = Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.08f;
                float motor2 = Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.05f;

                data[i] = Mathf.Clamp(filteredNoise + motor1 + motor2, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Build_FanAirflowLoop", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        #endregion
    }
}
