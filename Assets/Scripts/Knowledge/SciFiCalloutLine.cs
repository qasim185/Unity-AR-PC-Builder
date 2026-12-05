using UnityEngine;
using UnityEngine.UI;

namespace Knowledge
{
    /// <summary>
    /// Dynamic 3D-to-UI Technical Leader Line Callout:
    /// Draws a crisp glowing cyan (#00F0FF) line starting at the clicked 3D part's projected center,
    /// angling out at 45 degrees, and terminating cleanly at the edge of the floating KnowledgeInfoHUD card.
    /// Continuously updates in LateUpdate() as the user orbits the camera or moves in AR mode.
    /// </summary>
    public class SciFiCalloutLine : MonoBehaviour
    {
        [Header("Visual Styling")]
        [SerializeField] private Color lineColor = new Color(0f, 0.941f, 1f, 0.92f); // #00F0FF
        [SerializeField] private float lineThickness = 2.5f;
        [SerializeField] private float diagonalLength = 56f;

        private RectTransform calloutRoot;
        private RectTransform anchorDot;
        private RectTransform diagSegment;
        private RectTransform horizSegment;
        private RectTransform endDot;

        private KnowledgePartData targetPart;
        private Camera activeCam;
        private RectTransform targetHudCard;
        private Canvas hudCanvas;
        private bool isAttached = false;

        public bool IsAttached => isAttached;

        private void OnDestroy()
        {
            if (calloutRoot != null) Destroy(calloutRoot.gameObject);
        }

        public void Attach(KnowledgePartData part, Camera cam, RectTransform hudCard, Canvas canvas)
        {
            targetPart = part;
            activeCam = cam;
            targetHudCard = hudCard;
            hudCanvas = canvas;

            EnsureVisuals(canvas);
            isAttached = part != null && hudCard != null;
            if (calloutRoot != null) calloutRoot.gameObject.SetActive(isAttached);
            UpdateCalloutLine();
        }

        public void Detach()
        {
            isAttached = false;
            targetPart = null;
            if (calloutRoot != null) calloutRoot.gameObject.SetActive(false);
        }

        public void SetActiveCamera(Camera cam)
        {
            activeCam = cam;
        }

        private void LateUpdate()
        {
            if (!isAttached) return;
            UpdateCalloutLine();
        }

        private void EnsureVisuals(Canvas canvas)
        {
            if (canvas == null || calloutRoot != null) return;

            var rootGo = new GameObject("SciFiCalloutLine_Root", typeof(RectTransform));
            rootGo.transform.SetParent(canvas.transform, false);
            rootGo.transform.SetAsFirstSibling();
            calloutRoot = rootGo.GetComponent<RectTransform>();
            calloutRoot.anchorMin = Vector2.zero;
            calloutRoot.anchorMax = Vector2.one;
            calloutRoot.offsetMin = Vector2.zero;
            calloutRoot.offsetMax = Vector2.zero;

            anchorDot = CreateDot(calloutRoot, "AnchorDot", 9f);
            diagSegment = CreateSegment(calloutRoot, "Diagonal45Segment");
            horizSegment = CreateSegment(calloutRoot, "HorizontalSegment");
            endDot = CreateDot(calloutRoot, "CardEdgeDot", 7f);
            calloutRoot.gameObject.SetActive(false);
        }

        private RectTransform CreateSegment(RectTransform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0f, 0.5f);
            var img = go.GetComponent<Image>();
            img.color = lineColor;
            img.raycastTarget = false;
            return rt;
        }

        private RectTransform CreateDot(RectTransform parent, string name, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            var img = go.GetComponent<Image>();
            img.color = lineColor;
            img.raycastTarget = false;
            return rt;
        }

        private void UpdateCalloutLine()
        {
            if (targetPart == null || activeCam == null || targetHudCard == null || calloutRoot == null) return;
            if (!targetHudCard.gameObject.activeInHierarchy)
            {
                calloutRoot.gameObject.SetActive(false);
                return;
            }

            Vector3 worldCenter = targetPart.GetWorldBounds().center;
            Vector3 sp = activeCam.WorldToScreenPoint(worldCenter);
            if (sp.z <= 0f)
            {
                calloutRoot.gameObject.SetActive(false);
                return;
            }

            calloutRoot.gameObject.SetActive(true);

            float scaleFactor = hudCanvas != null ? hudCanvas.scaleFactor : 1f;
            if (scaleFactor <= 0.001f) scaleFactor = 1f;

            // Start point in canvas coordinates
            Vector2 startPt = new Vector2(sp.x, sp.y) / scaleFactor;

            // End point: left-middle edge of the floating KnowledgeInfoHUD card in canvas coordinates
            Vector3[] cardCorners = new Vector3[4];
            targetHudCard.GetWorldCorners(cardCorners); // 0=BL, 1=TL, 2=TR, 3=BR
            Vector2 cardLeftMid = ((Vector2)(cardCorners[0] + cardCorners[1]) * 0.5f) / scaleFactor;

            // Angle out at 45 degrees from startPt toward cardLeftMid's Y level
            float dy = cardLeftMid.y - startPt.y;
            float dxSign = cardLeftMid.x >= startPt.x ? 1f : -1f;
            float dySign = dy >= 0f ? 1f : -1f;

            float diagStep = Mathf.Min(diagonalLength, Mathf.Abs(dy));
            if (diagStep < 18f) diagStep = Mathf.Min(diagonalLength, Mathf.Abs(cardLeftMid.x - startPt.x) * 0.35f);

            Vector2 elbowPt = new Vector2(startPt.x + dxSign * diagStep, startPt.y + dySign * diagStep);

            // Clamp elbow X so it doesn't overshoot past the card edge
            if (dxSign > 0f && elbowPt.x > cardLeftMid.x - 16f) elbowPt.x = cardLeftMid.x - 16f;
            if (dxSign < 0f && elbowPt.x < cardLeftMid.x + 16f) elbowPt.x = cardLeftMid.x + 16f;

            // Align card termination point vertically to the elbow if within card height for a clean horizontal run
            float cardBottomY = cardCorners[0].y / scaleFactor + 24f;
            float cardTopY = cardCorners[1].y / scaleFactor - 24f;
            Vector2 endPt = new Vector2(cardLeftMid.x, Mathf.Clamp(elbowPt.y, cardBottomY, cardTopY));
            elbowPt.y = endPt.y;

            anchorDot.anchoredPosition = startPt;
            endDot.anchoredPosition = endPt;
            PositionSegment(diagSegment, startPt, elbowPt);
            PositionSegment(horizSegment, elbowPt, endPt);
        }

        private void PositionSegment(RectTransform seg, Vector2 a, Vector2 b)
        {
            Vector2 dir = b - a;
            float len = dir.magnitude;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            seg.anchoredPosition = a;
            seg.sizeDelta = new Vector2(len, lineThickness);
            seg.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
    }
}
