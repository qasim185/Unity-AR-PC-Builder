using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace UI
{
    public class FeedbackToastUI : MonoBehaviour
    {
        private static FeedbackToastUI _instance;
        public static FeedbackToastUI Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<FeedbackToastUI>();
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("UI References")]
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Image backgroundImage;
        [SerializeField] private Image accentBorderImage;
        [SerializeField] private TextMeshProUGUI messageText;

        [Header("Modern Colors")]
        [SerializeField] private Color successAccentColor = new Color(0.13f, 0.77f, 0.36f, 1f); // #22C55E Modern Green
        [SerializeField] private Color errorAccentColor = new Color(0.94f, 0.27f, 0.27f, 1f);   // #EF4444 Modern Red
        [SerializeField] private Color panelColor = new Color(0.082f, 0.094f, 0.129f, 0.96f);   // Dark panel #151821
        [SerializeField] private Color successTextColor = Color.white;
        [SerializeField] private Color errorTextColor = new Color(1f, 0.92f, 0.92f, 1f);

        [Header("Timing")]
        [SerializeField] private float displayDuration = 2.5f;
        [SerializeField] private float fadeInDuration = 0.2f;
        [SerializeField] private float fadeOutDuration = 0.3f;

        private Coroutine activeCoroutine;
        private RectTransform rectTransform;
        private Vector2 originalPosition;

        public CanvasGroup CanvasGroup => canvasGroup;
        public Image BackgroundImage => backgroundImage;
        public Image AccentBorderImage => accentBorderImage;
        public TextMeshProUGUI MessageText => messageText;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            rectTransform = GetComponent<RectTransform>();
            if (rectTransform != null)
            {
                originalPosition = rectTransform.anchoredPosition;
            }

            AutoBindReferences();

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
        }

        public void SetReferences(CanvasGroup cg, Image bg, Image accent, TextMeshProUGUI text)
        {
            canvasGroup = cg;
            backgroundImage = bg;
            accentBorderImage = accent;
            messageText = text;
        }

        private void AutoBindReferences()
        {
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                {
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            if (backgroundImage == null)
            {
                backgroundImage = GetComponent<Image>();
            }

            if (accentBorderImage == null)
            {
                var borderT = transform.Find("AccentBorder");
                if (borderT != null) accentBorderImage = borderT.GetComponent<Image>();
            }

            if (messageText == null)
            {
                messageText = GetComponentInChildren<TextMeshProUGUI>();
            }
        }

        /// <summary>
        /// Global helper to show feedback toast from anywhere.
        /// </summary>
        public static void Show(string message, bool isError = false)
        {
            if (Instance != null)
            {
                Instance.ShowMessage(message, isError);
            }
            else
            {
                Debug.Log($"[FeedbackToast] {(isError ? "[ERROR] " : "[INFO] ")}{message}");
            }
        }

        /// <summary>
        /// Displays notification message, fading in, waiting 2.5 seconds, then fading out smoothly.
        /// </summary>
        public void ShowMessage(string message, bool isError = false)
        {
            AutoBindReferences();

            if (activeCoroutine != null)
            {
                StopCoroutine(activeCoroutine);
            }
            activeCoroutine = StartCoroutine(ToastAnimationRoutine(message, isError));
        }

        private IEnumerator ToastAnimationRoutine(string message, bool isError)
        {
            if (messageText != null)
            {
                messageText.text = message;
                messageText.color = isError ? errorTextColor : successTextColor;
            }

            if (accentBorderImage != null)
            {
                accentBorderImage.color = isError ? errorAccentColor : successAccentColor;
            }

            if (backgroundImage != null)
            {
                backgroundImage.color = panelColor;
            }

            // Animate Fade In with subtle position slide down
            float elapsed = 0f;
            Vector2 startPos = originalPosition + new Vector2(0f, 20f);
            Vector2 targetPos = originalPosition;

            while (elapsed < fadeInDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeInDuration);
                float smoothT = Mathf.SmoothStep(0f, 1f, t);

                if (canvasGroup != null) canvasGroup.alpha = smoothT;
                if (rectTransform != null) rectTransform.anchoredPosition = Vector2.Lerp(startPos, targetPos, smoothT);

                yield return null;
            }

            if (canvasGroup != null) canvasGroup.alpha = 1f;
            if (rectTransform != null) rectTransform.anchoredPosition = targetPos;

            // Stay visible for 2.5 seconds
            yield return new WaitForSecondsRealtime(displayDuration);

            // Animate Fade Out with subtle slide up
            elapsed = 0f;
            while (elapsed < fadeOutDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeOutDuration);
                float smoothT = Mathf.SmoothStep(0f, 1f, t);

                if (canvasGroup != null) canvasGroup.alpha = 1f - smoothT;
                if (rectTransform != null) rectTransform.anchoredPosition = Vector2.Lerp(targetPos, startPos, smoothT);

                yield return null;
            }

            if (canvasGroup != null) canvasGroup.alpha = 0f;
            if (rectTransform != null) rectTransform.anchoredPosition = originalPosition;
            activeCoroutine = null;
        }
    }
}
