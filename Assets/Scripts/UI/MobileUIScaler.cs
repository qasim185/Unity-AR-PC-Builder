using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace UI
{
    /// <summary>
    /// Automatically adapts UI scale, button height, font legibility, safe-area padding,
    /// and a collapsible Parts Drawer toggle on Android / iOS phones so every button and label
    /// is large, sharp, and easy to tap on 6-inch screens (e.g., Pixel 7a) without affecting PC layout.
    /// </summary>
    public class MobileUIScaler : MonoBehaviour
    {
        private static MobileUIScaler _instance;

        private GameObject partSelectionPanel;
        private RectTransform buildSummaryHud;
        private RectTransform systemControlsBar;
        private Button togglePartsButton;
        private TextMeshProUGUI togglePartsText;
        private Image togglePartsBg;
        private bool isPartsPanelOpen = true;
        private bool appliedForCurrentScene;
        private float retryTimer;

        public static bool IsMobileLayout => Application.isMobilePlatform;
        public static bool IsPartsDrawerOpen => _instance == null || _instance.isPartsPanelOpen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("MobileUIScaler");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<MobileUIScaler>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            appliedForCurrentScene = false;
            partSelectionPanel = null;
            buildSummaryHud = null;
            systemControlsBar = null;
            togglePartsButton = null;
            isPartsPanelOpen = true;
            retryTimer = 0f;

            if (IsMobileLayout)
            {
                ApplyMobileUIAdjustments();
            }
        }

        private void Update()
        {
            if (!IsMobileLayout) return;

            // Retry briefly after scene load in case runtime canvases (like KnowledgeViewCanvas) spawn in Start()
            if (!appliedForCurrentScene)
            {
                retryTimer += Time.unscaledDeltaTime;
                if (retryTimer >= 0.15f)
                {
                    retryTimer = 0f;
                    ApplyMobileUIAdjustments();
                }
            }
        }

        private void ApplyMobileUIAdjustments()
        {
            string sceneName = SceneManager.GetActiveScene().name;

            // 1. Scale all ScreenSpaceOverlay CanvasScalers up by ~1.5x for phone readability
            var scalers = FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include);
            bool foundPrimaryCanvas = false;

            foreach (var scaler in scalers)
            {
                if (scaler == null) continue;
                var canvas = scaler.GetComponent<Canvas>();
                if (canvas == null || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;

                // Skip world-space monitor canvases
                if (scaler.gameObject.name.Contains("Monitor")) continue;

                foundPrimaryCanvas = true;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

                if (sceneName.Contains("Knowledge"))
                {
                    // KnowledgeViewScene: large, crisp 1280x720 reference (~1.5x larger than 1920x1080)
                    scaler.referenceResolution = new Vector2(1280f, 720f);
                    scaler.matchWidthOrHeight = 1.0f;
                }
                else
                {
                    // ExportsScene1 (Interactive Build): 1340x720 matched to height -> ~1.5x bigger buttons & cards
                    scaler.referenceResolution = new Vector2(1340f, 720f);
                    scaler.matchWidthOrHeight = 1.0f;
                }
            }

            if (!foundPrimaryCanvas) return;

            if (!sceneName.Contains("Knowledge"))
            {
                ConfigureInteractiveBuildMobileLayout();
            }

            appliedForCurrentScene = true;
        }

        private void ConfigureInteractiveBuildMobileLayout()
        {
            var canvasGo = GameObject.Find("PartSelectionCanvas");
            if (canvasGo == null) return;
            Transform canvasT = canvasGo.transform;

            // Safe area horizontal inset in reference pixels (avoids Pixel 7a camera punch-hole)
            float safeLeftPx = 0f;
            float safeRightPx = 0f;
            if (Screen.height > 0)
            {
                float scale = 720f / Screen.height;
                safeLeftPx = Screen.safeArea.xMin * scale;
                safeRightPx = (Screen.width - Screen.safeArea.xMax) * scale;
            }

            // 1. PartSelectionPanel (left sidebar) — clean 384 ref px width with aligned internal 3x3 category grid & tall scroll list
            var panelT = canvasT.Find("PartSelectionPanel");
            if (panelT != null)
            {
                partSelectionPanel = panelT.gameObject;
                if (panelT is RectTransform prt)
                {
                    prt.sizeDelta = new Vector2(384f, 0f);
                    prt.anchoredPosition = new Vector2(safeLeftPx, 0f);
                    AlignPartSelectionPanelChildren(prt);
                }
            }

            // 2. BuildSummaryHUD (top bar) — taller and easier to read
            var summaryT = canvasT.Find("BuildSummaryHUD");
            if (summaryT is RectTransform srt)
            {
                buildSummaryHud = srt;
                srt.sizeDelta = new Vector2(srt.sizeDelta.x, 54f);
            }

            // 3. SystemControlsBar (action buttons row below BuildSummaryHUD) — taller 46px thumb-friendly buttons
            var barT = canvasT.Find("SystemControlsBar");
            if (barT is RectTransform brt)
            {
                systemControlsBar = brt;
                brt.localScale = Vector3.one;
                brt.sizeDelta = new Vector2(brt.sizeDelta.x, 46f);
                BoostButtonTextSizes(brt, 13f);
            }

            // 4. Knowledge View button (top-right) — larger & safe-area padded
            var kvT = canvasT.Find("Btn_KnowledgeView");
            if (kvT is RectTransform kvRt)
            {
                kvRt.sizeDelta = new Vector2(205f, 48f);
                kvRt.anchoredPosition = new Vector2(-12f - safeRightPx, -66f);
                BoostButtonTextSizes(kvRt, 14f);
            }

            // 5. StagingActionBar (bottom rotate/nudge/install bar) — taller & cleanly centered
            var stageT = canvasT.Find("StagingActionBar");
            if (stageT is RectTransform stRt)
            {
                stRt.sizeDelta = new Vector2(Mathf.Min(stRt.sizeDelta.x, 960f), 58f);
                stRt.anchoredPosition = new Vector2(0f, 34f);
                BoostButtonTextSizes(stRt, 14f);
            }

            // 6. FeedbackToast — bigger, readable
            var toastT = canvasT.Find("FeedbackToast");
            if (toastT is RectTransform ttRt)
            {
                ttRt.sizeDelta = new Vector2(560f, 56f);
                ttRt.anchoredPosition = new Vector2(0f, -124f);
            }

            // 7. Create a prominent, thumb-friendly "PARTS" Drawer Toggle Button so users can hide/show the sidebar anytime!
            CreatePartsDrawerToggleButton(canvasT, safeLeftPx);
            UpdateInteractiveBuildDrawerLayout(safeLeftPx, safeRightPx);
        }

        private void CreatePartsDrawerToggleButton(Transform canvasT, float safeLeftPx)
        {
            if (togglePartsButton != null) return;

            var existing = canvasT.Find("Btn_MobilePartsToggle");
            if (existing != null)
            {
                togglePartsButton = existing.GetComponent<Button>();
                togglePartsText = existing.GetComponentInChildren<TextMeshProUGUI>();
                togglePartsBg = existing.GetComponent<Image>();
                return;
            }

            var btnGo = new GameObject("Btn_MobilePartsToggle", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(canvasT, false);

            var rt = btnGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(8f + safeLeftPx, -8f);
            rt.sizeDelta = new Vector2(118f, 48f);

            togglePartsBg = btnGo.GetComponent<Image>();
            togglePartsBg.color = new Color(0.12f, 0.48f, 0.88f, 0.96f);

            togglePartsButton = btnGo.GetComponent<Button>();
            togglePartsButton.targetGraphic = togglePartsBg;
            togglePartsButton.onClick.AddListener(TogglePartsDrawer);

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(btnGo.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(4f, 2f);
            txtRt.offsetMax = new Vector2(-4f, -2f);

            togglePartsText = txtGo.GetComponent<TextMeshProUGUI>();
            togglePartsText.text = "HIDE PARTS";
            togglePartsText.fontSize = 14f;
            togglePartsText.fontStyle = FontStyles.Bold;
            togglePartsText.alignment = TextAlignmentOptions.Center;
            togglePartsText.color = Color.white;
            togglePartsText.raycastTarget = false;
        }

        public void TogglePartsDrawer()
        {
            SetPartsDrawerOpen(!isPartsPanelOpen);
        }

        public void SetPartsDrawerOpen(bool open)
        {
            isPartsPanelOpen = open;
            float scale = Screen.height > 0 ? (720f / Screen.height) : 1f;
            float safeLeftPx = Screen.safeArea.xMin * scale;
            float safeRightPx = (Screen.width - Screen.safeArea.xMax) * scale;
            UpdateInteractiveBuildDrawerLayout(safeLeftPx, safeRightPx);
        }

        private void UpdateInteractiveBuildDrawerLayout(float safeLeftPx, float safeRightPx)
        {
            if (partSelectionPanel != null)
            {
                partSelectionPanel.SetActive(isPartsPanelOpen);
            }

            if (togglePartsText != null)
            {
                togglePartsText.text = isPartsPanelOpen ? "HIDE PARTS" : "SHOW PARTS";
            }
            if (togglePartsBg != null)
            {
                togglePartsBg.color = isPartsPanelOpen
                    ? new Color(0.16f, 0.34f, 0.56f, 0.96f)
                    : new Color(0.10f, 0.58f, 0.92f, 0.98f);
            }

            float panelRightEdge = 392f; // 384px PartSelectionPanel + 8px gap
            float leftEdge = (isPartsPanelOpen ? panelRightEdge : 134f) + safeLeftPx;
            if (togglePartsButton != null && togglePartsButton.transform is RectTransform tRt)
            {
                tRt.anchoredPosition = new Vector2(isPartsPanelOpen ? (panelRightEdge + safeLeftPx) : (8f + safeLeftPx), -8f);
                if (isPartsPanelOpen)
                {
                    leftEdge = panelRightEdge + 126f + safeLeftPx;
                }
            }

            if (buildSummaryHud != null)
            {
                float rightInset = 10f + safeRightPx;
                buildSummaryHud.offsetMin = new Vector2(leftEdge, buildSummaryHud.offsetMin.y);
                buildSummaryHud.offsetMax = new Vector2(-rightInset, -6f);
            }

            if (systemControlsBar != null)
            {
                float barLeft = (isPartsPanelOpen ? panelRightEdge : 8f) + safeLeftPx;
                systemControlsBar.anchoredPosition = new Vector2(barLeft, -66f);
            }
        }

        /// <summary>
        /// Re-aligns HeaderContainer, ActiveCategoryBanner, CategoryBar (clean 3x3 grid for all 9 categories),
        /// and PartListScrollView inside PartSelectionPanel so NOTHING overflows horizontally or overlaps on 720p mobile layout.
        /// </summary>
        private static void AlignPartSelectionPanelChildren(RectTransform panelRt)
        {
            const float padX = 12f;

            // Header ("PC COMPONENTS")
            var headerT = panelRt.Find("HeaderContainer") as RectTransform;
            if (headerT != null)
            {
                headerT.anchorMin = new Vector2(0f, 1f);
                headerT.anchorMax = new Vector2(1f, 1f);
                headerT.pivot = new Vector2(0.5f, 1f);
                headerT.anchoredPosition = new Vector2(0f, -10f);
                headerT.sizeDelta = new Vector2(-padX * 2f, 36f);
                BoostButtonTextSizes(headerT, 18f);
            }

            // Active Category Banner ("PROCESSOR", "MOTHERBOARD", etc.)
            var bannerT = panelRt.Find("ActiveCategoryBanner") as RectTransform;
            if (bannerT != null)
            {
                bannerT.anchorMin = new Vector2(0f, 1f);
                bannerT.anchorMax = new Vector2(1f, 1f);
                bannerT.pivot = new Vector2(0.5f, 1f);
                bannerT.anchoredPosition = new Vector2(0f, -50f);
                bannerT.sizeDelta = new Vector2(-padX * 2f, 28f);
                BoostButtonTextSizes(bannerT, 13f);
            }

            // CategoryBar: switch 2x5 (380x222 overflow) -> crisp 3x3 grid (358x108) fitting 360px inner width cleanly!
            var catBarT = panelRt.Find("CategoryBar") as RectTransform;
            if (catBarT != null)
            {
                catBarT.anchorMin = new Vector2(0f, 1f);
                catBarT.anchorMax = new Vector2(1f, 1f);
                catBarT.pivot = new Vector2(0.5f, 1f);
                catBarT.anchoredPosition = new Vector2(0f, -84f);
                catBarT.sizeDelta = new Vector2(-padX * 2f, 114f);

                var grid = catBarT.GetComponent<GridLayoutGroup>();
                if (grid != null)
                {
                    grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                    grid.constraintCount = 3;
                    grid.cellSize = new Vector2(114f, 33f);
                    grid.spacing = new Vector2(8f, 6f);
                    grid.padding = new RectOffset(1, 1, 2, 2);
                    grid.childAlignment = TextAnchor.UpperCenter;
                }

                // Auto-size category labels so "MOTHERBOARD" and "STORAGE" never clip
                var catTexts = catBarT.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int i = 0; i < catTexts.Length; i++)
                {
                    if (catTexts[i] == null) continue;
                    catTexts[i].enableAutoSizing = true;
                    catTexts[i].fontSizeMin = 9f;
                    catTexts[i].fontSizeMax = 12.5f;
                    catTexts[i].textWrappingMode = TextWrappingModes.NoWrap;
                    catTexts[i].overflowMode = TextOverflowModes.Ellipsis;
                }
            }

            // PartListScrollView: fill full remaining height below CategoryBar (top=204px, bottom=12px -> ~504px tall!)
            var scrollT = panelRt.Find("PartListScrollView") as RectTransform;
            if (scrollT != null)
            {
                scrollT.anchorMin = new Vector2(0f, 0f);
                scrollT.anchorMax = new Vector2(1f, 1f);
                scrollT.pivot = new Vector2(0.5f, 0.5f);
                scrollT.offsetMin = new Vector2(padX, 12f);
                scrollT.offsetMax = new Vector2(-padX, -204f);

                var contentT = scrollT.Find("Viewport/Content") as RectTransform;
                if (contentT != null)
                {
                    var vlg = contentT.GetComponent<VerticalLayoutGroup>();
                    if (vlg != null)
                    {
                        vlg.padding = new RectOffset(2, 2, 4, 8);
                        vlg.spacing = 8f;
                        vlg.childControlWidth = true;
                        vlg.childForceExpandWidth = true;
                    }
                    LayoutRebuilder.ForceRebuildLayoutImmediate(contentT);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
        }

        private static void BoostButtonTextSizes(Transform root, float minFontSize)
        {
            var texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] == null) continue;
                texts[i].enableAutoSizing = true;
                texts[i].fontSizeMin = Mathf.Min(10f, minFontSize - 2f);
                texts[i].fontSizeMax = Mathf.Max(texts[i].fontSize, minFontSize);
            }
        }
    }
}
