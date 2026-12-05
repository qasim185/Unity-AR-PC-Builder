using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Core;

namespace UI
{
    public class EducationInfoUI : MonoBehaviour
    {
        private static EducationInfoUI _instance;
        public static EducationInfoUI Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<EducationInfoUI>();
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Panel Root & Animation")]
        [SerializeField] private RectTransform panelRect;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Button closeButton;

        [Header("Text Elements")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI categoryBadgeText;
        [SerializeField] private TextMeshProUGUI socketBadgeText;
        [SerializeField] private TextMeshProUGUI powerText;
        [SerializeField] private TextMeshProUGUI explanationText;
        [SerializeField] private TextMeshProUGUI compatibilityListText;

        [Header("Animation Settings")]
        [SerializeField] private float slideDuration = 0.25f;
        [SerializeField] private float panelWidth = 360f;

        private Coroutine animationCoroutine;
        private bool isOpen = false;

        public bool IsOpen => isOpen;

        public RectTransform PanelRect => panelRect;
        public CanvasGroup CanvasGroup => canvasGroup;
        public Button CloseButton => closeButton;
        public TextMeshProUGUI TitleText => titleText;
        public TextMeshProUGUI CategoryBadgeText => categoryBadgeText;
        public TextMeshProUGUI SocketBadgeText => socketBadgeText;
        public TextMeshProUGUI PowerText => powerText;
        public TextMeshProUGUI ExplanationText => explanationText;
        public TextMeshProUGUI CompatibilityListText => compatibilityListText;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            AutoBindReferences();

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(ClosePanel);
            }

            // Start closed
            if (panelRect != null)
            {
                panelRect.anchoredPosition = new Vector2(panelWidth + 20f, 0f);
            }
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
            isOpen = false;
        }

        public void SetReferences(
            RectTransform panel,
            CanvasGroup cg,
            Button closeBtn,
            TextMeshProUGUI title,
            TextMeshProUGUI category,
            TextMeshProUGUI socket,
            TextMeshProUGUI power,
            TextMeshProUGUI explanation,
            TextMeshProUGUI compatList)
        {
            panelRect = panel;
            canvasGroup = cg;
            closeButton = closeBtn;
            titleText = title;
            categoryBadgeText = category;
            socketBadgeText = socket;
            powerText = power;
            explanationText = explanation;
            compatibilityListText = compatList;

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(ClosePanel);
            }
        }

        private void AutoBindReferences()
        {
            if (panelRect == null) panelRect = GetComponent<RectTransform>();
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (closeButton == null) closeButton = transform.Find("HeaderContainer/CloseButton")?.GetComponent<Button>();
        }

        /// <summary>
        /// Populates the educational drawer with part specification and compatibility guide, then slides it open.
        /// </summary>
        public void InspectPart(PartInfoData data)
        {
            if (data == null) return;

            AutoBindReferences();

            if (titleText != null)
            {
                titleText.text = data.partName;
            }

            if (categoryBadgeText != null)
            {
                categoryBadgeText.text = (data.category == PCPartCategory.CPU) ? "PROCESSOR" : data.category.ToString().ToUpper();
            }

            if (socketBadgeText != null)
            {
                socketBadgeText.text = string.IsNullOrEmpty(data.socketType)
                    ? "INTERFACE: STANDARD"
                    : "PROCESSOR SOCKET: " + data.socketType.ToUpper();
            }

            if (powerText != null)
            {
                powerText.text = data.powerConsumptionWatts > 0
                    ? $"TDP / POWER: {data.powerConsumptionWatts}W"
                    : "POWER: BUS POWERED";
            }

            if (explanationText != null)
            {
                explanationText.text = data.educationalDescription;
            }

            if (compatibilityListText != null)
            {
                if (data.compatibleWithList != null && data.compatibleWithList.Length > 0)
                {
                    var lines = new string[data.compatibleWithList.Length];
                    for (int i = 0; i < data.compatibleWithList.Length; i++)
                    {
                        lines[i] = $"<color=#22C55E>•</color>  {data.compatibleWithList[i]}";
                    }
                    compatibilityListText.text = string.Join("\n", lines);
                }
                else
                {
                    compatibilityListText.text = "Universal standard mounting interface.";
                }
            }

            OpenPanel();
        }

        /// <summary>
        /// Convenience method to inspect a part by name.
        /// </summary>
        public void InspectPartByName(string partName, PCPartCategory category = PCPartCategory.CPU)
        {
            var data = PartInfoData.GetInfoForPart(partName, category);
            InspectPart(data);
        }

        public void OpenPanel()
        {
            isOpen = true;
            if (canvasGroup != null)
            {
                canvasGroup.interactable = true;
                canvasGroup.blocksRaycasts = true;
            }

            AnimateSlide(0f, 1f);
        }

        public void ClosePanel()
        {
            isOpen = false;
            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }

            AnimateSlide(panelWidth + 20f, 0f);
        }

        public void TogglePanel()
        {
            if (isOpen) ClosePanel();
            else OpenPanel();
        }

        private void AnimateSlide(float targetX, float targetAlpha)
        {
            if (animationCoroutine != null)
            {
                StopCoroutine(animationCoroutine);
            }
            animationCoroutine = StartCoroutine(SlideRoutine(targetX, targetAlpha));
        }

        private IEnumerator SlideRoutine(float targetX, float targetAlpha)
        {
            if (panelRect == null) yield break;

            float startX = panelRect.anchoredPosition.x;
            float startAlpha = canvasGroup != null ? canvasGroup.alpha : 1f;
            float elapsed = 0f;

            while (elapsed < slideDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / slideDuration);
                float smoothT = Mathf.SmoothStep(0f, 1f, t);

                panelRect.anchoredPosition = new Vector2(Mathf.Lerp(startX, targetX, smoothT), panelRect.anchoredPosition.y);
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, smoothT);
                }

                yield return null;
            }

            panelRect.anchoredPosition = new Vector2(targetX, panelRect.anchoredPosition.y);
            if (canvasGroup != null)
            {
                canvasGroup.alpha = targetAlpha;
            }
            animationCoroutine = null;
        }
    }
}
