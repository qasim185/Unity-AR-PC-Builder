using UnityEngine;
using UnityEngine.UI;

namespace Knowledge
{
    /// <summary>
    /// Procedural "Iron Man / JARVIS" Holographic Target Lock Reticle:
    /// - Two concentric glowing cyan (#00F0FF) segmented 3D rings tightly fitted to the clicked component's own MeshRenderer.bounds
    /// - 0.25s snap-in animation (1.6x -> 1.05x) + continuous counter-rotation
    /// - 4 glowing screen-space HUD corner brackets framing the component's projected bounding box
    /// </summary>
    public class SciFiTargetLock : MonoBehaviour
    {
        [Header("Visual Styling")]
        [SerializeField] private Color cyanColor = new Color(0f, 0.941f, 1f, 1f); // #00F0FF
        [SerializeField] private float snapDuration = 0.25f;
        [SerializeField] private float outerRotateSpeed = 38f;
        [SerializeField] private float innerRotateSpeed = -56f;
        [SerializeField] private float ringLineWidth = 0.008f;

        private Transform rigRoot;
        private Transform outerRingRoot;
        private Transform innerRingRoot;
        private Material ringMaterial;

        private RectTransform bracketContainer;
        private readonly RectTransform[] cornerBrackets = new RectTransform[4]; // TL, TR, BL, BR

        private KnowledgePartData lockedPart;
        private Camera activeCam;
        private Canvas targetCanvas;
        private float baseRadius = 0.2f;
        private float snapTimer = 0f;
        private bool isLocked = false;

        public bool IsLocked => isLocked;
        public float BaseRadius => baseRadius;
        public float CurrentScaleMultiplier { get; private set; } = 1.05f;

        private void Awake()
        {
            Build3DRingRig();
            SetVisible(false);
        }

        private void OnDestroy()
        {
            if (rigRoot != null) Destroy(rigRoot.gameObject);
            if (bracketContainer != null) Destroy(bracketContainer.gameObject);
            if (ringMaterial != null) Destroy(ringMaterial);
        }

        public void LockOn(KnowledgePartData part, Camera cam, Canvas hudCanvas)
        {
            if (part == null) return;

            lockedPart = part;
            activeCam = cam;
            targetCanvas = hudCanvas;

            if (rigRoot == null) Build3DRingRig();
            EnsureHUDBrackets(hudCanvas);

            Bounds b = GetTightPartBounds(part);
            baseRadius = Mathf.Max(b.extents.magnitude, 0.06f);
            rigRoot.position = b.center;

            snapTimer = 0f;
            CurrentScaleMultiplier = 1.6f;
            isLocked = true;
            SetVisible(true);
            UpdateRingScale(CurrentScaleMultiplier);
        }

        public void Unlock()
        {
            isLocked = false;
            lockedPart = null;
            SetVisible(false);
        }

        public void SetActiveCamera(Camera cam)
        {
            activeCam = cam;
        }

        /// <summary>
        /// Strictly calculates bounds from the clicked component's own MeshRenderer (never parent root bounds).
        /// </summary>
        private static Bounds GetTightPartBounds(KnowledgePartData part)
        {
            var ownMeshRenderer = part.GetComponent<MeshRenderer>();
            if (ownMeshRenderer != null)
            {
                return ownMeshRenderer.bounds;
            }
            return part.GetWorldBounds();
        }

        private void Update()
        {
            if (!isLocked || lockedPart == null) return;

            if (snapTimer < snapDuration)
            {
                snapTimer += Time.deltaTime;
                float t = Mathf.Clamp01(snapTimer / snapDuration);
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                CurrentScaleMultiplier = Mathf.Lerp(1.6f, 1.05f, ease);
            }
            else
            {
                CurrentScaleMultiplier = 1.05f;
            }

            Bounds b = GetTightPartBounds(lockedPart);
            baseRadius = Mathf.Max(b.extents.magnitude, 0.06f);
            rigRoot.position = b.center;

            if (activeCam != null)
            {
                rigRoot.rotation = Quaternion.LookRotation(rigRoot.position - activeCam.transform.position, activeCam.transform.up);
            }

            UpdateRingScale(CurrentScaleMultiplier);

            if (outerRingRoot != null)
            {
                outerRingRoot.Rotate(0f, 0f, outerRotateSpeed * Time.deltaTime, Space.Self);
            }
            if (innerRingRoot != null)
            {
                innerRingRoot.Rotate(0f, 0f, innerRotateSpeed * Time.deltaTime, Space.Self);
            }
        }

        private void LateUpdate()
        {
            if (!isLocked || lockedPart == null || activeCam == null || bracketContainer == null) return;
            UpdateCornerBrackets();
        }

        private void UpdateRingScale(float multiplier)
        {
            if (outerRingRoot != null)
            {
                outerRingRoot.localScale = Vector3.one * (baseRadius * multiplier);
            }
            if (innerRingRoot != null)
            {
                innerRingRoot.localScale = Vector3.one * (baseRadius * multiplier * 0.80f);
            }
        }

        private void SetVisible(bool visible)
        {
            if (rigRoot != null) rigRoot.gameObject.SetActive(visible);
            if (bracketContainer != null) bracketContainer.gameObject.SetActive(visible);
        }

        private void Build3DRingRig()
        {
            var rigGo = new GameObject("SciFiTargetLock_3DRig");
            rigGo.transform.SetParent(transform, false);
            rigRoot = rigGo.transform;

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            ringMaterial = new Material(shader);
            ringMaterial.color = cyanColor;
            if (ringMaterial.HasProperty("_BaseColor")) ringMaterial.SetColor("_BaseColor", cyanColor);

            var outerGo = new GameObject("OuterSegmentedRing");
            outerGo.transform.SetParent(rigRoot, false);
            outerRingRoot = outerGo.transform;
            CreateSegmentedRing(outerRingRoot, 4, 58f, 1.0f, ringLineWidth);

            var innerGo = new GameObject("InnerSegmentedRing");
            innerGo.transform.SetParent(rigRoot, false);
            innerRingRoot = innerGo.transform;
            CreateSegmentedRing(innerRingRoot, 3, 76f, 1.0f, ringLineWidth * 0.72f);
        }

        private void CreateSegmentedRing(Transform parent, int segmentCount, float arcDegrees, float radius, float width)
        {
            float step = 360f / segmentCount;
            int pointsPerArc = 16;

            for (int s = 0; s < segmentCount; s++)
            {
                var segGo = new GameObject($"Arc_{s}");
                segGo.transform.SetParent(parent, false);
                var lr = segGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.loop = false;
                lr.positionCount = pointsPerArc;
                lr.startWidth = width;
                lr.endWidth = width;
                lr.sharedMaterial = ringMaterial;
                lr.startColor = cyanColor;
                lr.endColor = cyanColor;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;

                float startAngle = s * step;
                for (int i = 0; i < pointsPerArc; i++)
                {
                    float frac = (float)i / (pointsPerArc - 1);
                    float rad = (startAngle + frac * arcDegrees) * Mathf.Deg2Rad;
                    lr.SetPosition(i, new Vector3(Mathf.Cos(rad) * radius, Mathf.Sin(rad) * radius, 0f));
                }
            }
        }

        private void EnsureHUDBrackets(Canvas hudCanvas)
        {
            if (hudCanvas == null || bracketContainer != null) return;

            var containerGo = new GameObject("SciFiCornerBrackets", typeof(RectTransform));
            containerGo.transform.SetParent(hudCanvas.transform, false);
            containerGo.transform.SetAsFirstSibling();
            bracketContainer = containerGo.GetComponent<RectTransform>();
            bracketContainer.anchorMin = Vector2.zero;
            bracketContainer.anchorMax = Vector2.one;
            bracketContainer.offsetMin = Vector2.zero;
            bracketContainer.offsetMax = Vector2.zero;

            cornerBrackets[0] = CreateCornerBracket(bracketContainer, "Bracket_TL", 1f, -1f);
            cornerBrackets[1] = CreateCornerBracket(bracketContainer, "Bracket_TR", -1f, -1f);
            cornerBrackets[2] = CreateCornerBracket(bracketContainer, "Bracket_BL", 1f, 1f);
            cornerBrackets[3] = CreateCornerBracket(bracketContainer, "Bracket_BR", -1f, 1f);
        }

        private RectTransform CreateCornerBracket(RectTransform parent, string name, float dirX, float dirY)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;

            float armLen = 20f;
            float thickness = 2.5f;

            var hGo = new GameObject("H", typeof(RectTransform), typeof(Image));
            hGo.transform.SetParent(rt, false);
            var hRt = hGo.GetComponent<RectTransform>();
            hRt.pivot = new Vector2(dirX > 0 ? 0f : 1f, 0.5f);
            hRt.anchoredPosition = Vector2.zero;
            hRt.sizeDelta = new Vector2(armLen, thickness);
            var hImg = hGo.GetComponent<Image>();
            hImg.color = cyanColor;
            hImg.raycastTarget = false;

            var vGo = new GameObject("V", typeof(RectTransform), typeof(Image));
            vGo.transform.SetParent(rt, false);
            var vRt = vGo.GetComponent<RectTransform>();
            vRt.pivot = new Vector2(0.5f, dirY > 0 ? 0f : 1f);
            vRt.anchoredPosition = Vector2.zero;
            vRt.sizeDelta = new Vector2(thickness, armLen);
            var vImg = vGo.GetComponent<Image>();
            vImg.color = cyanColor;
            vImg.raycastTarget = false;

            return rt;
        }

        private void UpdateCornerBrackets()
        {
            Bounds b = GetTightPartBounds(lockedPart);
            Vector3 c = b.center;
            Vector3 e = b.extents;

            Vector3[] corners =
            {
                c + new Vector3(-e.x, -e.y, -e.z),
                c + new Vector3( e.x, -e.y, -e.z),
                c + new Vector3(-e.x,  e.y, -e.z),
                c + new Vector3( e.x,  e.y, -e.z),
                c + new Vector3(-e.x, -e.y,  e.z),
                c + new Vector3( e.x, -e.y,  e.z),
                c + new Vector3(-e.x,  e.y,  e.z),
                c + new Vector3( e.x,  e.y,  e.z)
            };

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            bool anyInFront = false;

            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 sp = activeCam.WorldToScreenPoint(corners[i]);
                if (sp.z > 0f)
                {
                    anyInFront = true;
                    if (sp.x < minX) minX = sp.x;
                    if (sp.y < minY) minY = sp.y;
                    if (sp.x > maxX) maxX = sp.x;
                    if (sp.y > maxY) maxY = sp.y;
                }
            }

            if (!anyInFront)
            {
                bracketContainer.gameObject.SetActive(false);
                return;
            }
            bracketContainer.gameObject.SetActive(true);

            float scaleFactor = targetCanvas != null ? targetCanvas.scaleFactor : 1f;
            if (scaleFactor <= 0.001f) scaleFactor = 1f;

            Vector2 center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f) / scaleFactor;
            Vector2 halfSize = new Vector2(Mathf.Max((maxX - minX) * 0.5f, 28f), Mathf.Max((maxY - minY) * 0.5f, 28f)) / scaleFactor;
            halfSize *= CurrentScaleMultiplier;

            cornerBrackets[0].anchoredPosition = new Vector2(center.x - halfSize.x, center.y + halfSize.y);
            cornerBrackets[1].anchoredPosition = new Vector2(center.x + halfSize.x, center.y + halfSize.y);
            cornerBrackets[2].anchoredPosition = new Vector2(center.x - halfSize.x, center.y - halfSize.y);
            cornerBrackets[3].anchoredPosition = new Vector2(center.x + halfSize.x, center.y - halfSize.y);
        }
    }
}
