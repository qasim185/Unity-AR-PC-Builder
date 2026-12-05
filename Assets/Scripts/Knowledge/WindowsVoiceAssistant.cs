using System;
using System.Diagnostics;
using System.Text;
using UnityEngine;

namespace Knowledge
{
    /// <summary>
    /// Natural Neural Voice Assistant for Knowledge View:
    /// - Primary: Plays pre-generated neural AudioClips (en-GB-RyanNeural JARVIS voice) via Unity AudioSource with zero latency.
    /// - Fallback: Uses Windows Speech Synthesis (PowerShell System.Speech) if a part has no AudioClip assigned.
    /// - Immediately stops any active speech when switching parts, closing the HUD, or toggling Voice Guide OFF.
    /// </summary>
    public class WindowsVoiceAssistant : MonoBehaviour
    {
        [Header("Voice Settings")]
        public bool isVoiceEnabled = true;

        [Range(0f, 1f)]
        [SerializeField] private float voiceVolume = 0.95f;

        [Range(-4, 4)]
        [SerializeField] private int fallbackSpeechRate = 1;

        private AudioSource voiceAudioSource;
        private Process activeSpeechProcess;

        public event Action<bool> OnVoiceEnabledChanged;

        public bool IsSpeaking
        {
            get
            {
                if (voiceAudioSource != null && voiceAudioSource.isPlaying)
                {
                    return true;
                }
                try
                {
                    return activeSpeechProcess != null && !activeSpeechProcess.HasExited;
                }
                catch
                {
                    return false;
                }
            }
        }

        private void Awake()
        {
            EnsureAudioSource();
        }

        private void OnDisable()
        {
            StopSpeaking();
        }

        private void OnDestroy()
        {
            StopSpeaking();
        }

        private void EnsureAudioSource()
        {
            if (voiceAudioSource != null) return;
            var go = new GameObject("VoiceNarrationAudioSource");
            go.transform.SetParent(transform, false);
            voiceAudioSource = go.AddComponent<AudioSource>();
            voiceAudioSource.playOnAwake = false;
            voiceAudioSource.spatialBlend = 0f;
            voiceAudioSource.volume = voiceVolume;
        }

        public void ToggleVoice()
        {
            SetVoiceEnabled(!isVoiceEnabled);
        }

        public void SetVoiceEnabled(bool enabled)
        {
            isVoiceEnabled = enabled;
            if (!isVoiceEnabled)
            {
                StopSpeaking();
            }
            OnVoiceEnabledChanged?.Invoke(isVoiceEnabled);
        }

        public void SpeakPartSummary(KnowledgePartData part)
        {
            if (part == null) return;
            StopSpeaking();

            if (!isVoiceEnabled) return;

            // Primary path: studio-quality neural AudioClip (zero latency, natural JARVIS voice)
            if (part.voiceClip != null)
            {
                EnsureAudioSource();
                voiceAudioSource.volume = voiceVolume;
                voiceAudioSource.clip = part.voiceClip;
                voiceAudioSource.Play();
                return;
            }

            // Fallback path: Windows TTS if no clip is assigned
            string message = $"{part.partName}. {part.whatItDoes} Compatibility: {part.compatibilityInfo}";
            Speak(message);
        }

        public void Speak(string text)
        {
            StopSpeaking();

            if (!isVoiceEnabled || string.IsNullOrWhiteSpace(text)) return;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                string sanitized = text.Replace("'", "''").Replace("\r", " ").Replace("\n", " ");
                string psScript =
                    "Add-Type -AssemblyName System.Speech; " +
                    "$synth = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                    $"$synth.Rate = {fallbackSpeechRate}; " +
                    "$synth.Volume = 100; " +
                    $"$prompt = $synth.SpeakAsync('{sanitized}'); " +
                    "while (-not $prompt.IsCompleted) { Start-Sleep -Milliseconds 50 }; " +
                    "$synth.Dispose();";

                string encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));

                var startInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {encodedCommand}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                activeSpeechProcess = Process.Start(startInfo);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[WindowsVoiceAssistant] Could not start Windows TTS: {ex.Message}");
            }
#endif
        }

        public void StopSpeaking()
        {
            if (voiceAudioSource != null && voiceAudioSource.isPlaying)
            {
                voiceAudioSource.Stop();
            }

            if (activeSpeechProcess == null) return;

            try
            {
                if (!activeSpeechProcess.HasExited)
                {
                    activeSpeechProcess.Kill();
                }
            }
            catch
            {
                // Ignore if process already exited
            }
            finally
            {
                try { activeSpeechProcess.Dispose(); } catch { }
                activeSpeechProcess = null;
            }
        }
    }
}
