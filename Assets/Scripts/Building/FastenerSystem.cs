using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Core;

namespace Building
{
    public class FastenerSystem : MonoBehaviour
    {
        private static FastenerSystem _instance;
        public static FastenerSystem Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<FastenerSystem>();
                    if (_instance == null)
                    {
                        var go = new GameObject("FastenerSystem");
                        _instance = go.AddComponent<FastenerSystem>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Side Panel Enclosure")]
        [SerializeField] private Transform sidePanelTransform;
        [SerializeField] private bool sidePanelClosed = true;
        [SerializeField] private Vector3 panelOpenOffset = new Vector3(0.12f, 0f, 0f);
        private Vector3 panelClosedPos;
        private Coroutine activeToggleCoroutine;

        [Header("Audio Feedback")]
        [SerializeField] private AudioSource audioSource;

        public bool AllScrewsFastened => true;
        public bool SidePanelClosed => CasePanelController.Instance != null ? !CasePanelController.Instance.IsPanelOpen : sidePanelClosed;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        private void Start()
        {
            FindSidePanel();
            CleanupAllScrewObjects();
        }

        public void CleanupAllScrewObjects()
        {
            // Remove any legacy screw children under FastenerSystem
            var toDestroy = new List<GameObject>();
            foreach (Transform child in transform)
            {
                if (child.name.StartsWith("Screw_") || child.name.Contains("Screw"))
                {
                    toDestroy.Add(child.gameObject);
                }
            }

            foreach (var go in toDestroy)
            {
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }
        }

        public void BindToCasing(GameObject casingGo)
        {
            sidePanelTransform = null;
            if (casingGo == null) casingGo = CasingManager.GetActiveCasingOrFallback();
            if (casingGo == null) return;

            Transform found = casingGo.transform.Find("glass_Material_003_0");
            if (found == null)
            {
                for (int i = 0; i < casingGo.transform.childCount; i++)
                {
                    var child = casingGo.transform.GetChild(i);
                    if (child.GetComponent<MountSlot>() != null) continue;
                    string n = child.name.ToLowerInvariant();
                    if (n.Contains("glass") || n.Contains("panel") || n.Contains("plane") || child.GetComponent<MeshRenderer>() != null)
                    {
                        found = child;
                        break;
                    }
                }
            }

            sidePanelTransform = found;
            if (sidePanelTransform != null)
            {
                panelClosedPos = sidePanelTransform.position;
                sidePanelClosed = sidePanelTransform.gameObject.activeSelf;
            }
        }

        private void FindSidePanel()
        {
            if (sidePanelTransform == null || !sidePanelTransform.gameObject.activeInHierarchy)
            {
                BindToCasing(CasingManager.GetActiveCasingOrFallback());
            }
        }

        public bool ToggleSidePanel()
        {
            if (CasePanelController.Instance != null)
            {
                CasePanelController.Instance.TogglePanel();
                sidePanelClosed = !CasePanelController.Instance.IsPanelOpen;
                return sidePanelClosed;
            }

            sidePanelClosed = !sidePanelClosed;
            if (activeToggleCoroutine != null) StopCoroutine(activeToggleCoroutine);
            activeToggleCoroutine = StartCoroutine(AnimateSidePanelToggle(sidePanelClosed));
            return sidePanelClosed;
        }

        private IEnumerator AnimateSidePanelToggle(bool close)
        {
            PlayPanelSlideAudio();

            if (sidePanelTransform == null) FindSidePanel();

            if (sidePanelTransform != null)
            {
                sidePanelTransform.gameObject.SetActive(true);

                Vector3 startPos = sidePanelTransform.position;
                Vector3 endPos = close ? panelClosedPos : panelClosedPos + panelOpenOffset;

                float elapsed = 0f;
                float duration = 0.4f;

                while (elapsed < duration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    float ease = 1f - Mathf.Pow(1f - t, 3f);
                    sidePanelTransform.position = Vector3.Lerp(startPos, endPos, ease);
                    yield return null;
                }

                sidePanelTransform.position = endPos;
                if (!close)
                {
                    sidePanelTransform.gameObject.SetActive(false);
                }
            }

            activeToggleCoroutine = null;
            string msg = close ? "Side panel closed." : "Side panel opened.";
            UI.FeedbackToastUI.Show(msg, false);
        }

        public void PlayPanelSlideAudio()
        {
            if (audioSource == null) return;

            int sampleRate = 44100;
            float duration = 0.20f;
            int samples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float decay = 1f - t;
                data[i] = Mathf.Sin(2f * Mathf.PI * 420f * (float)i / sampleRate) * decay * 0.25f;
            }

            var clip = AudioClip.Create("PanelSlideAudio", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            audioSource.PlayOneShot(clip, 0.6f);
        }

        // Backward compatibility stubs
        public void FastenAll() { }
        public void UnfastenAll() { }
    }
}
