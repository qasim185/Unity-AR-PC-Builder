using System;
using UnityEngine;

namespace Building
{
    /// <summary>
    /// Generates and plays procedural PC boot audio effects including:
    /// - Motherboard POST beep (1000 Hz tone)
    /// - Power relay mechanical switch click
    /// - Power-down relay switch click
    /// </summary>
    public class PCBootAudio : MonoBehaviour
    {
        private static PCBootAudio _instance;
        public static PCBootAudio Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<PCBootAudio>();
                    if (_instance == null)
                    {
                        var go = new GameObject("PCBootAudio");
                        _instance = go.AddComponent<PCBootAudio>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        private AudioSource audioSource;
        private AudioClip postBeepClip;
        private AudioClip clickClip;
        private AudioClip errorBeepClip;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f; // 2D clean sound

            GenerateProceduralClips();
        }

        private void GenerateProceduralClips()
        {
            // 1. Success POST Beep: 1000 Hz sine wave, 0.18s
            int sampleRate = 44100;
            int beepSamples = (int)(sampleRate * 0.18f);
            float[] beepData = new float[beepSamples];
            float freq = 1000f;
            for (int i = 0; i < beepSamples; i++)
            {
                float t = (float)i / sampleRate;
                float envelope = 1f;
                // Quick attack and decay
                if (i < sampleRate * 0.01f) envelope = (float)i / (sampleRate * 0.01f);
                else if (i > beepSamples - sampleRate * 0.02f) envelope = (float)(beepSamples - i) / (sampleRate * 0.02f);

                beepData[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.45f * envelope;
            }
            postBeepClip = AudioClip.Create("POST_Beep", beepSamples, 1, sampleRate, false);
            postBeepClip.SetData(beepData, 0);

            // 2. Mechanical Relay Click: 0.035s burst
            int clickSamples = (int)(sampleRate * 0.035f);
            float[] clickData = new float[clickSamples];
            var rng = new System.Random(42);
            for (int i = 0; i < clickSamples; i++)
            {
                float t = (float)i / clickSamples;
                float env = Mathf.Exp(-t * 20f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float resonant = Mathf.Sin(2f * Mathf.PI * 2500f * ((float)i / sampleRate));
                clickData[i] = (noise * 0.4f + resonant * 0.6f) * env * 0.6f;
            }
            clickClip = AudioClip.Create("Relay_Click", clickSamples, 1, sampleRate, false);
            clickClip.SetData(clickData, 0);

            // 3. Error Beep: Double 400 Hz tone
            int errSamples = (int)(sampleRate * 0.35f);
            float[] errData = new float[errSamples];
            float errFreq = 450f;
            for (int i = 0; i < errSamples; i++)
            {
                float t = (float)i / sampleRate;
                // Two beeps separated by silence
                bool isBeep1 = t < 0.14f;
                bool isBeep2 = t > 0.18f && t < 0.32f;
                if (isBeep1 || isBeep2)
                {
                    errData[i] = Mathf.Sin(2f * Mathf.PI * errFreq * t) * 0.4f;
                }
                else
                {
                    errData[i] = 0f;
                }
            }
            errorBeepClip = AudioClip.Create("Error_Beep", errSamples, 1, sampleRate, false);
            errorBeepClip.SetData(errData, 0);
        }

        public void PlayBootSound()
        {
            if (audioSource == null) return;
            // Play click immediately, then POST beep
            audioSource.PlayOneShot(clickClip, 0.7f);
            Invoke(nameof(PlayPostBeep), 0.15f);
        }

        private void PlayPostBeep()
        {
            if (audioSource != null && postBeepClip != null)
            {
                audioSource.PlayOneShot(postBeepClip, 0.5f);
            }
        }

        public void PlayShutdownSound()
        {
            if (audioSource == null) return;
            CancelInvoke();
            audioSource.PlayOneShot(clickClip, 0.65f);
        }

        public void PlayErrorSound()
        {
            if (audioSource != null && errorBeepClip != null)
            {
                audioSource.PlayOneShot(errorBeepClip, 0.5f);
            }
        }
    }
}
