using System;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using TMPro;
using Knowledge;

namespace Core
{
    /// <summary>
    /// Google MediaPipe 21-Joint Skeletal AR Hand Tracking & Gesture Controller for
    /// Scene 2 (Knowledge View AR Mode ONLY — disabled in Scene 1 Interactive Build):
    /// - Android APK: Runs Google's official MediaPipe Hand Landmarker (com.google.mediapipe:tasks-vision +
    ///   StreamingAssets/hand_landmarker.task) natively on-device via MediaPipeHandBridge.java on live ARCore frames.
    /// - Windows PC / Unity Editor: Receives full 21-landmark packets from Tools/ar_hand_tracking_mediapipe.py over UDP 50555.
    /// - High-accuracy skeletal pipeline:
    ///     * 384x288 MediaPipe input + per-joint 21-landmark temporal smoothing
    ///     * Adaptive One-Euro fingertip filter + Pre-Pinch Aim-Lock ring buffer (eliminates downward pinch slip!)
    ///     * Palm-size normalized pinch with hysteresis & 2-frame debounce
    ///     * Pinch Tap or 0.85s Index-Dwell -> Place PC on floor / Investigate specific 3D PC part
    ///     * Pinch + Drag Left/Right -> Spin / Rotate placed 3D PC on floor
    ///     * Two Real Hands Spread / Close -> Smooth Zoom / Scale 3D PC in & out
    /// - Exposes IsHandCurrentlyVisible so KnowledgeARModeController freezes anchor drift while hand occludes camera.
    /// - Compact bottom-right HUD toggle: HAND TRACK (ON / OFF). (AIR UI CLICK removed — tap UI normally on screen!)
    /// </summary>
    public class ARHandTrackingController : MonoBehaviour
    {
        private static ARHandTrackingController _instance;
        public static ARHandTrackingController Instance => _instance;

        /// <summary>
        /// True while MediaPipe currently detects at least one hand in front of the AR camera.
        /// Used by KnowledgeARModeController to guard against ARCore anchor drift during hand occlusion.
        /// </summary>
        public static bool IsHandCurrentlyVisible =>
            _instance != null && _instance.IsHandTrackingEnabled && _instance.trackedHandCount > 0;

#if UNITY_ANDROID && !UNITY_EDITOR
        // Higher-detail frame size for sharper fingertip separation at arm's length (~18ms on Pixel 7a XNNPACK)
        private const int FrameW = 384;
        private const int FrameH = 288;
        private const float FrameSubmitInterval = 0.033f; // Up to 30 Hz (Java worker drops if busy)
        private const int FloatsPerHand = 2 + (LandmarksPerHand * 3); // 65
#endif
        private const int UdpPort = 50555;
        private const int MaxHands = 2;
        private const int LandmarksPerHand = 21;
        private const float JointSmoothAlpha = 0.55f;

        // Standard Google MediaPipe 21-bone hand skeleton topology
        private static readonly int[,] BoneConnections = new int[,]
        {
            // Palm
            { 0, 1 }, { 0, 5 }, { 5, 9 }, { 9, 13 }, { 13, 17 }, { 0, 17 },
            // Thumb
            { 1, 2 }, { 2, 3 }, { 3, 4 },
            // Index finger
            { 5, 6 }, { 6, 7 }, { 7, 8 },
            // Middle finger
            { 9, 10 }, { 10, 11 }, { 11, 12 },
            // Ring finger
            { 13, 14 }, { 14, 15 }, { 15, 16 },
            // Pinky finger
            { 17, 18 }, { 18, 19 }, { 19, 20 }
        };

        // Public toggle (HAND TRACK ON/OFF only)
        public bool IsHandTrackingEnabled { get; private set; } = true;

        // Scene 2 AR controller references (ONLY Scene 2 — completely inactive in Scene 1!)
        private KnowledgeARModeController knowledgeAR;
        private KnowledgePartInspector knowledgeInspector;

#if UNITY_ANDROID && !UNITY_EDITOR
        // Pinned RGBA32 buffer passed to Android MediaPipeHandBridge (sbyte[] maps cleanly to Java byte[])
        private sbyte[] rgbaBuffer;
        private GCHandle rgbaHandle;
        private float nextSubmitTime;
        private AndroidJavaObject mpBridge;
        private bool mpInitAttempted;
        private float lastPolledSeq = -1f;
#endif

        // Optional MediaPipe Python UDP bridge receiver for Windows PC / Unity Editor (100% main-thread safe)
        private UdpClient udpClient;
        private Thread udpThread;
        private volatile bool udpRunning;
        private readonly object udpLock = new object();
        private string latestUdpJson;
        private long lastUdpReceiveUtcTicks;

        // Pre-allocated 21-joint hand state (zero per-frame allocations)
        private readonly HandSkeletonData[] trackedHands = new HandSkeletonData[MaxHands];
        private int trackedHandCount;
        private float lastHandSeenTime = -10f;
        private string activeBackendLabel = "MP";

        // Adaptive One-Euro filter + Pre-Pinch Aim-Lock ring buffer (prevents pinch downward slip!)
        private bool filterInitialized;
        private Vector2 filteredCursorPos;
        private Vector2 filteredCursorVel;
        private Vector2 cursorScreenPos;

        private const int AimHistorySize = 6;
        private readonly Vector2[] prePinchAimHistory = new Vector2[AimHistorySize];
        private int aimHistoryHead;
        private int aimHistoryCount;
        private bool aimLockedForPinch;
        private Vector2 lockedPinchAimPos;

        // Pinch hysteresis & debounce state (palm-size normalized -> consistent at any hand distance!)
        private const float PrePinchLockRatio = 0.56f;
        private const float PinchEnterRatio = 0.38f;
        private const float PinchReleaseRatio = 0.52f;
        private const int PinchConfirmFrames = 2;
        private int pinchConfirmCounter;
        private bool isPinching;
        private bool wasPinching;
        private float pinchStartTime;
        private Vector2 pinchDragStartPos;
        private Vector2 lastPinchDragPos;
        private bool pinchDragged;

        // Two-hand zoom state
        private bool wasTwoHands;
        private float smoothedTwoHandDist;
        private float lastTwoHandDist;

        // Dwell air-click assist (pointing steadily over a 3D PC part clicks cleanly)
        private Vector2 dwellAnchorPos;
        private float dwellTimer;
        private float dwellCooldown;
        private const float DwellDuration = 0.85f;
        private const float DwellRadiusPx = 42f;

        // Runtime Scene 2 AR HUD + 21-Joint Holographic Skeleton Overlay
        private Canvas overlayCanvas;
        private GameObject controlPanelGo;
        private Button btnToggleHandTrack;
        private TextMeshProUGUI txtToggleHandTrack;
        private Image imgToggleHandTrack;
        private TextMeshProUGUI txtGestureStatus;

        private GameObject skeletonRootGo;
        private readonly Image[,] jointImages = new Image[MaxHands, LandmarksPerHand];
        private readonly RectTransform[,] jointRects = new RectTransform[MaxHands, LandmarksPerHand];
        private readonly Image[,] boneImages = new Image[MaxHands, 21];
        private readonly RectTransform[,] boneRects = new RectTransform[MaxHands, 21];
        private readonly Image[] pinchLineImages = new Image[MaxHands];
        private readonly RectTransform[] pinchLineRects = new RectTransform[MaxHands];

        private GameObject cursorRootGo;
        private RectTransform cursorRect;
        private Image cursorRingImage;
        private Image cursorDwellFillImage;
        private TextMeshProUGUI cursorLabelText;

        private static Sprite circleRingSprite;
        private static Sprite solidCircleSprite;

        private class HandSkeletonData
        {
            public bool isRight = true;
            public float confidence = 0f;
            public bool hasSmoothed;
            public readonly Vector2[] screenPts = new Vector2[LandmarksPerHand];
            public readonly Vector3[] normPts = new Vector3[LandmarksPerHand];
            public float palmSizeNorm = 0.15f;
            public float pinchRatio = 1.0f;
            public bool indexExtended;
            public bool middleExtended;
            public bool ringExtended;
            public bool pinkyExtended;
        }

        [Serializable]
        private class UdpHandPacket
        {
            public int handCount = 0;
            public int width = 0;
            public int height = 0;
            public UdpHandItem[] hands = null;
        }

        [Serializable]
        private class UdpHandItem
        {
            public bool isRight = false;
            public float score = 0f;
            public float[] lm = null; // 63 floats: 21 * (x, y, z) normalized 0..1 (top-left origin)
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("ARHandTrackingController");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ARHandTrackingController>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            for (int h = 0; h < MaxHands; h++)
            {
                trackedHands[h] = new HandSkeletonData();
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            rgbaBuffer = new sbyte[FrameW * FrameH * 4];
            rgbaHandle = GCHandle.Alloc(rgbaBuffer, GCHandleType.Pinned);
#endif

            EnsureOverlayUI();
            StartUdpListener();

            SceneManager.sceneLoaded += OnSceneLoaded;
            RefreshSceneReferences();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            StopUdpListener();
            ReleaseAndroidMediaPipe();
#if UNITY_ANDROID && !UNITY_EDITOR
            if (rgbaHandle.IsAllocated) rgbaHandle.Free();
#endif
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RefreshSceneReferences();
            ResetGestureState();
            if (controlPanelGo != null) controlPanelGo.SetActive(false);
        }

        private void RefreshSceneReferences()
        {
            // Strictly Scene 2 (KnowledgeViewScene) ONLY — never hooks into Scene 1!
            knowledgeAR = FindAnyObjectByType<KnowledgeARModeController>(FindObjectsInactive.Include);
            knowledgeInspector = FindAnyObjectByType<KnowledgePartInspector>(FindObjectsInactive.Include);
        }

        private bool IsScene2ARModeActive()
        {
            if (knowledgeAR == null) return false;
            return knowledgeAR.IsARModeActive;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private ARCameraManager GetActiveARCameraManager()
        {
            if (knowledgeAR != null && knowledgeAR.IsARModeActive) return knowledgeAR.CameraManager;
            return null;
        }
#endif

        private void Update()
        {
            bool arActive = IsScene2ARModeActive();

            if (controlPanelGo != null && controlPanelGo.activeSelf != arActive)
            {
                controlPanelGo.SetActive(arActive);
                if (!arActive)
                {
                    ResetGestureState();
                }
            }

            if (!arActive)
            {
                HideVisuals();
                return;
            }

            if (!IsHandTrackingEnabled)
            {
                HideVisuals();
                if (txtGestureStatus != null) txtGestureStatus.text = "HAND TRACK: OFF";
                return;
            }

            // Priority A: MediaPipe Python UDP bridge (if streaming in Windows PC / Editor)
            bool updatedFromUdp = TryConsumeUdpHandPacket();

            // Priority B: Native on-device Google MediaPipe Hand Landmarker on Android ARCore
            if (!updatedFromUdp)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                UpdateAndroidMediaPipe();
#else
                if ((Time.unscaledTime - lastHandSeenTime) > 0.30f)
                {
                    if (trackedHandCount > 0) ResetGestureState();
                    if (txtGestureStatus != null) txtGestureStatus.text = "MP READY (Run Python Bridge)";
                }
#endif
            }

            // If tracking missed for >0.22s, cleanly hide skeleton & reset gesture state (ZERO phantom clicks)
            if (trackedHandCount == 0 || (Time.unscaledTime - lastHandSeenTime) > 0.22f)
            {
                if (trackedHandCount > 0)
                {
                    ResetGestureState();
                }
                else
                {
                    HideVisuals();
                }
                return;
            }

            UpdateGestureVisualsAndDwell();
        }

        #region Native Android Google MediaPipe Bridge (ARCore -> HandLandmarker 21 Joints)

        private void ReleaseAndroidMediaPipe()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (mpBridge != null)
            {
                try { mpBridge.Call("release"); } catch { }
                try { mpBridge.Dispose(); } catch { }
                mpBridge = null;
            }
            mpInitAttempted = false;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void EnsureAndroidMediaPipeInitialized()
        {
            if (mpInitAttempted) return;
            mpInitAttempted = true;
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    mpBridge = new AndroidJavaObject("com.pcbuilder.mediapipe.MediaPipeHandBridge");
                    mpBridge.Call("initialize", activity, "hand_landmarker.task");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ARHandTracking] MediaPipe Android init failed: {ex.Message}");
                if (txtGestureStatus != null) txtGestureStatus.text = "MP INIT ERR";
            }
        }

        private void UpdateAndroidMediaPipe()
        {
            EnsureAndroidMediaPipeInitialized();
            if (mpBridge == null) return;

            bool ready = mpBridge.Call<bool>("isReady");
            if (!ready)
            {
                if (txtGestureStatus != null)
                {
                    string st = mpBridge.Call<string>("getStatus");
                    txtGestureStatus.text = string.IsNullOrEmpty(st) ? "MEDIAPIPE: LOADING..." : st;
                }
                return;
            }

            // 1. Submit latest ARCore CPU camera frame (non-blocking; Java worker drops if busy)
            if (Time.unscaledTime >= nextSubmitTime)
            {
                nextSubmitTime = Time.unscaledTime + FrameSubmitInterval;
                var camMgr = GetActiveARCameraManager();
                if (camMgr != null && camMgr.TryAcquireLatestCpuImage(out XRCpuImage cpuImage))
                {
                    try
                    {
                        var convParams = new XRCpuImage.ConversionParams
                        {
                            inputRect = new RectInt(0, 0, cpuImage.width, cpuImage.height),
                            outputDimensions = new Vector2Int(FrameW, FrameH),
                            outputFormat = TextureFormat.RGBA32,
                            transformation = XRCpuImage.Transformation.None
                        };

                        int reqBytes = cpuImage.GetConvertedDataSize(convParams);
                        if (reqBytes <= rgbaBuffer.Length)
                        {
                            cpuImage.Convert(convParams, rgbaHandle.AddrOfPinnedObject(), rgbaBuffer.Length);
                            int dispRot = GetDisplayRotationDegrees();
                            mpBridge.Call<bool>("submitFrameRgba", rgbaBuffer, FrameW, FrameH, dispRot);
                        }
                    }
                    catch
                    {
                        // Ignore transient ARCore frame drop
                    }
                    finally
                    {
                        cpuImage.Dispose();
                    }
                }
            }

            // 2. Poll latest completed 21-joint MediaPipe inference result
            float[] packed = mpBridge.Call<float[]>("getLatestResult");
            if (packed == null || packed.Length < 4)
            {
                if (txtGestureStatus != null && trackedHandCount == 0)
                    txtGestureStatus.text = "MEDIAPIPE: Show hand";
                return;
            }

            float seq = packed[3];
            if (Mathf.Approximately(seq, lastPolledSeq)) return;
            lastPolledSeq = seq;

            int handCount = Mathf.Clamp(Mathf.RoundToInt(packed[0]), 0, MaxHands);
            int uprightW = Mathf.Max(1, Mathf.RoundToInt(packed[1]));
            int uprightH = Mathf.Max(1, Mathf.RoundToInt(packed[2]));

            activeBackendLabel = "MP";
            IngestPackedHands(packed, handCount, uprightW, uprightH);
        }

        private static int GetDisplayRotationDegrees()
        {
            switch (Screen.orientation)
            {
                case ScreenOrientation.Portrait: return 0;
                case ScreenOrientation.LandscapeLeft: return 90;
                case ScreenOrientation.PortraitUpsideDown: return 180;
                case ScreenOrientation.LandscapeRight: return 270;
                default: return 0;
            }
        }

        private void IngestPackedHands(float[] packed, int handCount, int camW, int camH)
        {
            if (handCount <= 0)
            {
                trackedHandCount = 0;
                for (int h = 0; h < MaxHands; h++) trackedHands[h].hasSmoothed = false;
                if (txtGestureStatus != null) txtGestureStatus.text = "MEDIAPIPE: Show hand";
                return;
            }

            trackedHandCount = handCount;
            lastHandSeenTime = Time.unscaledTime;

            for (int h = 0; h < MaxHands; h++)
            {
                if (h >= handCount)
                {
                    trackedHands[h].hasSmoothed = false;
                    continue;
                }

                int baseIdx = 4 + h * FloatsPerHand;
                if (baseIdx + FloatsPerHand > packed.Length)
                {
                    trackedHandCount = h;
                    break;
                }

                var hand = trackedHands[h];
                hand.isRight = packed[baseIdx] >= 0.5f;
                hand.confidence = packed[baseIdx + 1];

                for (int k = 0; k < LandmarksPerHand; k++)
                {
                    int idx = baseIdx + 2 + k * 3;
                    Vector3 rawNorm = new Vector3(packed[idx], packed[idx + 1], packed[idx + 2]);
                    Vector2 rawScreen = MapUprightCameraNormToScreen(rawNorm.x, rawNorm.y, camW, camH);

                    if (!hand.hasSmoothed)
                    {
                        hand.normPts[k] = rawNorm;
                        hand.screenPts[k] = rawScreen;
                    }
                    else
                    {
                        hand.normPts[k] = Vector3.Lerp(hand.normPts[k], rawNorm, JointSmoothAlpha);
                        hand.screenPts[k] = Vector2.Lerp(hand.screenPts[k], rawScreen, JointSmoothAlpha);
                    }
                }
                hand.hasSmoothed = true;

                AnalyzeHandKinematics(hand);
            }

            ProcessSkeletalGestures();
        }
#endif

        /// <summary>
        /// Maps MediaPipe's top-left normalized coordinates (0..1) from the upright camera image
        /// onto exact Unity Screen pixels, compensating for ARCameraBackground's aspect-fill center crop.
        /// </summary>
        private static Vector2 MapUprightCameraNormToScreen(float nx, float ny, int camW, int camH)
        {
            float camAspect = (float)camW / Mathf.Max(1, camH);
            float scrW = Mathf.Max(1f, Screen.width);
            float scrH = Mathf.Max(1f, Screen.height);
            float scrAspect = scrW / scrH;

            float sx = nx;
            float sy = ny;

            if (scrAspect > camAspect + 0.01f)
            {
                float visibleV = camAspect / scrAspect;
                sy = (ny - (1f - visibleV) * 0.5f) / visibleV;
            }
            else if (scrAspect < camAspect - 0.01f)
            {
                float visibleU = scrAspect / camAspect;
                sx = (nx - (1f - visibleU) * 0.5f) / visibleU;
            }

            return new Vector2(
                Mathf.Clamp(sx, -0.05f, 1.05f) * scrW,
                Mathf.Clamp(1f - sy, -0.05f, 1.05f) * scrH);
        }

        #endregion

        #region Optional MediaPipe Python UDP Receiver (Windows PC / Unity Editor)

        private void StartUdpListener()
        {
            try
            {
                udpClient = new UdpClient(UdpPort);
                udpClient.Client.ReceiveTimeout = 500;
                udpRunning = true;
                udpThread = new Thread(UdpListenLoop) { IsBackground = true };
                udpThread.Start();
            }
            catch
            {
                udpRunning = false;
            }
        }

        private void StopUdpListener()
        {
            udpRunning = false;
            try { udpClient?.Close(); } catch { }
            udpClient = null;
        }

        private void UdpListenLoop()
        {
            var ep = new IPEndPoint(IPAddress.Any, 0);
            while (udpRunning && udpClient != null)
            {
                try
                {
                    byte[] data = udpClient.Receive(ref ep);
                    string json = Encoding.UTF8.GetString(data);
                    long nowTicks = DateTime.UtcNow.Ticks;
                    lock (udpLock)
                    {
                        latestUdpJson = json;
                        lastUdpReceiveUtcTicks = nowTicks;
                    }
                }
                catch
                {
                    // Timeout or socket closed
                }
            }
        }

        private bool TryConsumeUdpHandPacket()
        {
            string rawJson;
            long ticks;
            lock (udpLock)
            {
                rawJson = latestUdpJson;
                ticks = lastUdpReceiveUtcTicks;
                latestUdpJson = null;
            }

            if (string.IsNullOrEmpty(rawJson) || ticks <= 0) return false;
            if ((DateTime.UtcNow.Ticks - ticks) > 4_000_000L) return false;

            try
            {
                var pkt = JsonUtility.FromJson<UdpHandPacket>(rawJson);
                if (pkt == null) return false;

                activeBackendLabel = "MP-PC";
                int count = (pkt.hands != null) ? Mathf.Min(pkt.handCount, Mathf.Min(pkt.hands.Length, MaxHands)) : 0;
                int camW = pkt.width > 0 ? pkt.width : 640;
                int camH = pkt.height > 0 ? pkt.height : 480;

                if (count <= 0)
                {
                    trackedHandCount = 0;
                    for (int h = 0; h < MaxHands; h++) trackedHands[h].hasSmoothed = false;
                    if (txtGestureStatus != null) txtGestureStatus.text = "MEDIAPIPE (PC): Show hand";
                    return true;
                }

                trackedHandCount = count;
                lastHandSeenTime = Time.unscaledTime;

                for (int h = 0; h < MaxHands; h++)
                {
                    if (h >= count)
                    {
                        trackedHands[h].hasSmoothed = false;
                        continue;
                    }

                    var src = pkt.hands[h];
                    var dst = trackedHands[h];
                    dst.isRight = src.isRight;
                    dst.confidence = src.score;

                    if (src.lm != null && src.lm.Length >= LandmarksPerHand * 3)
                    {
                        for (int k = 0; k < LandmarksPerHand; k++)
                        {
                            Vector3 rawNorm = new Vector3(src.lm[k * 3], src.lm[k * 3 + 1], src.lm[k * 3 + 2]);
                            Vector2 rawScreen = MapUprightCameraNormToScreen(rawNorm.x, rawNorm.y, camW, camH);
                            if (!dst.hasSmoothed)
                            {
                                dst.normPts[k] = rawNorm;
                                dst.screenPts[k] = rawScreen;
                            }
                            else
                            {
                                dst.normPts[k] = Vector3.Lerp(dst.normPts[k], rawNorm, JointSmoothAlpha);
                                dst.screenPts[k] = Vector2.Lerp(dst.screenPts[k], rawScreen, JointSmoothAlpha);
                            }
                        }
                        dst.hasSmoothed = true;
                    }

                    AnalyzeHandKinematics(dst);
                }

                ProcessSkeletalGestures();
                return true;
            }
            catch
            {
                return false;
            }
        }

        #endregion

        #region 21-Joint Skeletal Gesture Recognition (Pre-Pinch Aim Lock + One-Euro Smoothing)

        private static void AnalyzeHandKinematics(HandSkeletonData hand)
        {
            // Palm reference scale: Wrist (0) -> Middle Finger MCP (9)
            Vector2 wrist = hand.normPts[0];
            Vector2 middleMcp = hand.normPts[9];
            hand.palmSizeNorm = Mathf.Max(0.04f, Vector2.Distance(wrist, middleMcp));

            // Scale-invariant Thumb-Tip (4) to Index-Tip (8) pinch ratio
            Vector2 thumbTip = hand.normPts[4];
            Vector2 indexTip = hand.normPts[8];
            hand.pinchRatio = Vector2.Distance(thumbTip, indexTip) / hand.palmSizeNorm;

            // Finger extension tests
            hand.indexExtended = IsFingerExtended(hand.normPts, 0, 6, 8);
            hand.middleExtended = IsFingerExtended(hand.normPts, 0, 10, 12);
            hand.ringExtended = IsFingerExtended(hand.normPts, 0, 14, 16);
            hand.pinkyExtended = IsFingerExtended(hand.normPts, 0, 18, 20);
        }

        private static bool IsFingerExtended(Vector3[] pts, int wristIdx, int pipIdx, int tipIdx)
        {
            float dPip = Vector2.Distance(pts[wristIdx], pts[pipIdx]);
            float dTip = Vector2.Distance(pts[wristIdx], pts[tipIdx]);
            return dTip > dPip * 1.15f;
        }

        private Vector2 FilterCursorPosition(Vector2 rawPos, float dt)
        {
            if (!filterInitialized || dt <= 0.0001f || dt > 0.25f)
            {
                filterInitialized = true;
                filteredCursorPos = rawPos;
                filteredCursorVel = Vector2.zero;
                return rawPos;
            }

            Vector2 rawVel = (rawPos - filteredCursorPos) / dt;
            float alphaD = ComputeAlpha(dt, 2.4f);
            filteredCursorVel = Vector2.Lerp(filteredCursorVel, rawVel, alphaD);

            // Speed-adaptive cutoff: extra rock-steady when aiming closely, snappy when moving fast
            float speedNorm = filteredCursorVel.magnitude / Mathf.Max(1f, Screen.height);
            float cutoff = 1.6f + speedNorm * 7.0f;
            float alpha = ComputeAlpha(dt, cutoff);

            filteredCursorPos = Vector2.Lerp(filteredCursorPos, rawPos, alpha);
            return filteredCursorPos;
        }

        private static float ComputeAlpha(float dt, float cutoffHz)
        {
            float tau = 1f / (2f * Mathf.PI * Mathf.Max(0.1f, cutoffHz));
            return 1f / (1f + tau / Mathf.Max(0.001f, dt));
        }

        private void RecordCleanAimSample(Vector2 pos)
        {
            prePinchAimHistory[aimHistoryHead] = pos;
            aimHistoryHead = (aimHistoryHead + 1) % AimHistorySize;
            if (aimHistoryCount < AimHistorySize) aimHistoryCount++;
        }

        private Vector2 GetPrePinchAimPosition(Vector2 fallback)
        {
            if (aimHistoryCount <= 0) return fallback;
            // Pick sample from ~3 frames before pinch closure began so downward index dip doesn't shift the click!
            int stepsBack = Mathf.Min(aimHistoryCount, 3);
            int idx = (aimHistoryHead - stepsBack + AimHistorySize) % AimHistorySize;
            return prePinchAimHistory[idx];
        }

        private void ProcessSkeletalGestures()
        {
            if (trackedHandCount <= 0) return;

            HandSkeletonData primary = trackedHands[0];
            if (trackedHandCount >= 2 && !trackedHands[0].isRight && trackedHands[1].isRight)
            {
                primary = trackedHands[1];
            }

            Vector2 liveIndexTip = FilterCursorPosition(primary.screenPts[8], Time.unscaledDeltaTime);

            // --- 1. TWO-HAND SPREAD / CLOSE -> ZOOM 3D PC IN & OUT ---
            if (trackedHandCount >= 2)
            {
                cursorScreenPos = liveIndexTip;
                dwellTimer = 0f;
                wasPinching = false;
                isPinching = false;
                pinchConfirmCounter = 0;
                aimLockedForPinch = false;

                Vector2 p0 = trackedHands[0].normPts[9];
                Vector2 p1 = trackedHands[1].normPts[9];
                float rawDist = Vector2.Distance(p0, p1);

                if (!wasTwoHands)
                {
                    smoothedTwoHandDist = rawDist;
                    lastTwoHandDist = rawDist;
                    wasTwoHands = true;
                }
                else
                {
                    smoothedTwoHandDist = Mathf.Lerp(smoothedTwoHandDist, rawDist, 0.30f);
                    float delta = smoothedTwoHandDist - lastTwoHandDist;
                    if (Mathf.Abs(delta) > 0.006f)
                    {
                        ApplyARZoomDelta(delta * 1.15f);
                        lastTwoHandDist = smoothedTwoHandDist;
                    }
                }

                if (txtGestureStatus != null) txtGestureStatus.text = "2-HAND ZOOM (Spread/Close)";
                return;
            }
            wasTwoHands = false;

            // --- 2. PRE-PINCH AIM LOCK (Prevents index fingertip dipping off small PC parts as you pinch!) ---
            if (!isPinching && primary.pinchRatio > PrePinchLockRatio)
            {
                aimLockedForPinch = false;
                RecordCleanAimSample(liveIndexTip);
                cursorScreenPos = liveIndexTip;
            }
            else if (!aimLockedForPinch)
            {
                // Thumb & index started converging -> freeze click aim at the clean pre-pinch fingertip spot!
                lockedPinchAimPos = GetPrePinchAimPosition(liveIndexTip);
                aimLockedForPinch = true;
                cursorScreenPos = lockedPinchAimPos;
            }
            else if (!pinchDragged)
            {
                // Keep cursor rock-steady on target during a tap pinch until user intentionally drags to spin
                cursorScreenPos = lockedPinchAimPos;
            }
            else
            {
                cursorScreenPos = liveIndexTip;
            }

            // --- 3. SINGLE-HAND PINCH WITH HYSTERESIS & DEBOUNCE ---
            if (!isPinching)
            {
                if (primary.pinchRatio < PinchEnterRatio)
                {
                    pinchConfirmCounter++;
                    if (pinchConfirmCounter >= PinchConfirmFrames)
                    {
                        isPinching = true;
                        pinchConfirmCounter = 0;
                    }
                }
                else
                {
                    pinchConfirmCounter = 0;
                }
            }
            else
            {
                if (primary.pinchRatio > PinchReleaseRatio)
                {
                    isPinching = false;
                    aimLockedForPinch = false;
                }
            }

            if (isPinching && !wasPinching)
            {
                pinchStartTime = Time.unscaledTime;
                pinchDragStartPos = liveIndexTip;
                lastPinchDragPos = liveIndexTip;
                pinchDragged = false;
            }
            else if (isPinching && wasPinching)
            {
                Vector2 deltaPx = liveIndexTip - lastPinchDragPos;
                lastPinchDragPos = liveIndexTip;

                // Require deliberate horizontal/drag travel (> 42px) before entering Spin PC mode
                if ((liveIndexTip - pinchDragStartPos).sqrMagnitude > 1764f)
                {
                    pinchDragged = true;
                }

                if (pinchDragged && Mathf.Abs(deltaPx.x) > 0.8f)
                {
                    ApplyARRotateDelta(deltaPx.x * 0.42f);
                }
            }
            else if (!isPinching && wasPinching)
            {
                float heldTime = Time.unscaledTime - pinchStartTime;
                if (!pinchDragged && heldTime < 0.70f && dwellCooldown <= 0f)
                {
                    // Click at the exact pre-pinch locked aim point!
                    ExecuteScene2AirClickAt(lockedPinchAimPos);
                    dwellCooldown = 0.40f;
                }
                pinchDragged = false;
            }
            wasPinching = isPinching;

            if (txtGestureStatus != null)
            {
                if (isPinching)
                {
                    txtGestureStatus.text = pinchDragged ? "PINCH DRAG: SPIN PC" : "PINCH: INSPECT PART";
                }
                else if (primary.indexExtended && !primary.middleExtended && !primary.ringExtended)
                {
                    txtGestureStatus.text = $"{activeBackendLabel}: POINTING";
                }
                else if (primary.indexExtended && primary.middleExtended && primary.ringExtended)
                {
                    txtGestureStatus.text = $"{activeBackendLabel}: OPEN HAND";
                }
                else
                {
                    txtGestureStatus.text = $"{activeBackendLabel}: HAND TRACKED";
                }
            }
        }

        private void UpdateGestureVisualsAndDwell()
        {
            if (dwellCooldown > 0f) dwellCooldown -= Time.unscaledDeltaTime;

            bool twoHands = trackedHandCount >= 2;
            HandSkeletonData primary = trackedHands[0];
            if (twoHands && !trackedHands[0].isRight && trackedHands[1].isRight)
            {
                primary = trackedHands[1];
            }

            // Strictly 3D PC part targeting (NO mid-air UI clicking!)
            bool over3DPart = IsOverInspectable3DPart(cursorScreenPos);
            bool allowDwell = !twoHands && !isPinching && !pinchDragged && primary.indexExtended && dwellCooldown <= 0f;

            if (allowDwell && over3DPart)
            {
                if (Vector2.Distance(cursorScreenPos, dwellAnchorPos) <= DwellRadiusPx)
                {
                    dwellTimer += Time.unscaledDeltaTime;
                    if (dwellTimer >= DwellDuration)
                    {
                        ExecuteScene2AirClickAt(cursorScreenPos);
                        dwellTimer = 0f;
                        dwellCooldown = 0.90f;
                    }
                }
                else
                {
                    dwellAnchorPos = cursorScreenPos;
                    dwellTimer = 0f;
                }
            }
            else
            {
                dwellAnchorPos = cursorScreenPos;
                dwellTimer = 0f;
            }

            // 1. Update Live 21-Joint Holographic Hand Skeleton Overlay
            UpdateSkeletonOverlay(twoHands);

            // 2. Update Holographic Air Cursor
            if (cursorRootGo != null && cursorRect != null)
            {
                if (!cursorRootGo.activeSelf) cursorRootGo.SetActive(true);
                cursorRect.position = cursorScreenPos;

                if (cursorRingImage != null)
                {
                    if (twoHands) cursorRingImage.color = new Color(0.20f, 1.0f, 0.55f, 0.98f);
                    else if (isPinching) cursorRingImage.color = new Color(1.0f, 0.82f, 0.12f, 1.0f);
                    else if (over3DPart) cursorRingImage.color = new Color(0.18f, 1.0f, 0.92f, 1.0f);
                    else cursorRingImage.color = new Color(0.0f, 0.88f, 1.0f, 0.88f);
                }

                if (cursorDwellFillImage != null)
                {
                    cursorDwellFillImage.fillAmount = Mathf.Clamp01(dwellTimer / DwellDuration);
                }

                if (cursorLabelText != null)
                {
                    if (twoHands) cursorLabelText.text = "ZOOM";
                    else if (isPinching) cursorLabelText.text = pinchDragged ? "SPIN" : "PINCH";
                    else if (over3DPart) cursorLabelText.text = "PART";
                    else cursorLabelText.text = "";
                }
            }
        }

        private void UpdateSkeletonOverlay(bool twoHands)
        {
            if (skeletonRootGo == null) return;
            if (!skeletonRootGo.activeSelf) skeletonRootGo.SetActive(true);

            Color boneCol = twoHands
                ? new Color(0.22f, 1.0f, 0.62f, 0.85f)
                : (isPinching ? new Color(1.0f, 0.84f, 0.18f, 0.90f) : new Color(0.08f, 0.88f, 1.0f, 0.82f));

            Color jointCol = twoHands
                ? new Color(0.65f, 1.0f, 0.82f, 1.0f)
                : new Color(0.75f, 0.98f, 1.0f, 1.0f);

            int boneCount = BoneConnections.GetLength(0);

            for (int h = 0; h < MaxHands; h++)
            {
                bool active = h < trackedHandCount;
                var hand = trackedHands[h];

                for (int b = 0; b < boneCount; b++)
                {
                    var img = boneImages[h, b];
                    if (img == null) continue;
                    if (!active)
                    {
                        if (img.gameObject.activeSelf) img.gameObject.SetActive(false);
                        continue;
                    }

                    int aIdx = BoneConnections[b, 0];
                    int bIdx = BoneConnections[b, 1];
                    PositionSegment(boneRects[h, b], hand.screenPts[aIdx], hand.screenPts[bIdx], 4.5f);
                    img.color = boneCol;
                    if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                }

                for (int k = 0; k < LandmarksPerHand; k++)
                {
                    var img = jointImages[h, k];
                    if (img == null) continue;
                    if (!active)
                    {
                        if (img.gameObject.activeSelf) img.gameObject.SetActive(false);
                        continue;
                    }

                    var rt = jointRects[h, k];
                    rt.position = hand.screenPts[k];

                    bool isTip = (k == 4 || k == 8 || k == 12 || k == 16 || k == 20);
                    float sz = (k == 8 || k == 4) ? 15f : (isTip ? 12f : 9f);
                    rt.sizeDelta = new Vector2(sz, sz);

                    if ((k == 4 || k == 8) && isPinching && !twoHands)
                        img.color = new Color(1.0f, 0.88f, 0.15f, 1.0f);
                    else if (k == 8)
                        img.color = new Color(0.15f, 1.0f, 0.95f, 1.0f);
                    else
                        img.color = jointCol;

                    if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                }

                var pinchImg = pinchLineImages[h];
                if (pinchImg != null)
                {
                    bool showPinchBeam = active && !twoHands && hand.pinchRatio < 0.72f;
                    if (pinchImg.gameObject.activeSelf != showPinchBeam)
                        pinchImg.gameObject.SetActive(showPinchBeam);
                    if (showPinchBeam)
                    {
                        float strength = Mathf.InverseLerp(0.72f, PinchEnterRatio, hand.pinchRatio);
                        PositionSegment(pinchLineRects[h], hand.screenPts[4], hand.screenPts[8], Mathf.Lerp(3f, 7f, strength));
                        pinchImg.color = Color.Lerp(new Color(0.2f, 0.95f, 1f, 0.45f), new Color(1f, 0.85f, 0.1f, 0.98f), strength);
                    }
                }
            }
        }

        private static void PositionSegment(RectTransform rt, Vector2 pA, Vector2 pB, float thicknessPx)
        {
            Vector2 diff = pB - pA;
            float dist = diff.magnitude;
            rt.position = (pA + pB) * 0.5f;
            rt.sizeDelta = new Vector2(Mathf.Max(1f, dist), thicknessPx);
            float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
            rt.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void ExecuteScene2AirClickAt(Vector2 screenPos)
        {
            if (knowledgeAR == null || !knowledgeAR.IsARModeActive) return;

            if (!knowledgeAR.IsPlacedOnFloor)
            {
                knowledgeAR.TryPlaceAtScreenPoint(screenPos);
                return;
            }

            if (knowledgeInspector != null)
            {
                knowledgeInspector.TryInspectAtScreenPoint(screenPos);
            }
        }

        private void ApplyARRotateDelta(float deltaYawDegrees)
        {
            if (knowledgeAR != null && knowledgeAR.IsARModeActive)
            {
                knowledgeAR.RotatePlacedPC(deltaYawDegrees);
            }
        }

        private void ApplyARZoomDelta(float deltaScale)
        {
            if (knowledgeAR != null && knowledgeAR.IsARModeActive)
            {
                knowledgeAR.ScalePlacedPC(deltaScale);
            }
        }

        private bool IsOverInspectable3DPart(Vector2 screenPos)
        {
            if (knowledgeAR == null || !knowledgeAR.IsARModeActive || !knowledgeAR.IsPlacedOnFloor) return false;

            Camera cam = knowledgeAR.ActiveCamera ?? Camera.main;
            if (cam == null) return false;

            Ray ray = cam.ScreenPointToRay(screenPos);
            int mask = ~(1 << LayerMask.NameToLayer("Ignore Raycast"));
            if (Physics.Raycast(ray, out RaycastHit hit, 60f, mask) &&
                hit.collider.GetComponentInParent<KnowledgePartData>() != null)
            {
                return true;
            }

            if (Physics.SphereCast(ray, 0.028f, out RaycastHit sHit, 60f, mask) &&
                sHit.collider.GetComponentInParent<KnowledgePartData>() != null)
            {
                return true;
            }

            return false;
        }

        private void HideVisuals()
        {
            if (cursorRootGo != null && cursorRootGo.activeSelf) cursorRootGo.SetActive(false);
            if (skeletonRootGo != null && skeletonRootGo.activeSelf) skeletonRootGo.SetActive(false);
        }

        private void ResetGestureState()
        {
            trackedHandCount = 0;
            for (int h = 0; h < MaxHands; h++) trackedHands[h].hasSmoothed = false;
            filterInitialized = false;
            aimHistoryCount = 0;
            aimHistoryHead = 0;
            aimLockedForPinch = false;
            isPinching = false;
            wasPinching = false;
            pinchConfirmCounter = 0;
            wasTwoHands = false;
            pinchDragged = false;
            dwellTimer = 0f;
            HideVisuals();
        }

        #endregion

        #region Scene 2 AR Hand Tracking Toggle HUD, 21-Joint Skeleton & Air Cursor

        private void EnsureOverlayUI()
        {
            if (overlayCanvas != null) return;
            EnsureProceduralSprites();

            var canvasGo = new GameObject("ARHandTrackingCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(canvasGo);
            overlayCanvas = canvasGo.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 500;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Application.isMobilePlatform ? new Vector2(1280f, 720f) : new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1.0f;

            // --- 1. Live 21-Joint Holographic Hand Skeleton Pool ---
            skeletonRootGo = new GameObject("ARHandSkeletonLayer", typeof(RectTransform));
            skeletonRootGo.transform.SetParent(canvasGo.transform, false);
            var skRt = skeletonRootGo.GetComponent<RectTransform>();
            skRt.anchorMin = Vector2.zero;
            skRt.anchorMax = Vector2.one;
            skRt.sizeDelta = Vector2.zero;

            int boneCount = BoneConnections.GetLength(0);
            for (int h = 0; h < MaxHands; h++)
            {
                for (int b = 0; b < boneCount; b++)
                {
                    var bGo = new GameObject($"Hand{h}_Bone{b}", typeof(RectTransform), typeof(Image));
                    bGo.transform.SetParent(skeletonRootGo.transform, false);
                    var brt = bGo.GetComponent<RectTransform>();
                    brt.pivot = new Vector2(0.5f, 0.5f);
                    var bImg = bGo.GetComponent<Image>();
                    bImg.raycastTarget = false;
                    boneRects[h, b] = brt;
                    boneImages[h, b] = bImg;
                    bGo.SetActive(false);
                }

                var pGo = new GameObject($"Hand{h}_PinchBeam", typeof(RectTransform), typeof(Image));
                pGo.transform.SetParent(skeletonRootGo.transform, false);
                var prt = pGo.GetComponent<RectTransform>();
                prt.pivot = new Vector2(0.5f, 0.5f);
                var pImg = pGo.GetComponent<Image>();
                pImg.raycastTarget = false;
                pinchLineRects[h] = prt;
                pinchLineImages[h] = pImg;
                pGo.SetActive(false);

                for (int k = 0; k < LandmarksPerHand; k++)
                {
                    var jGo = new GameObject($"Hand{h}_Joint{k}", typeof(RectTransform), typeof(Image));
                    jGo.transform.SetParent(skeletonRootGo.transform, false);
                    var jrt = jGo.GetComponent<RectTransform>();
                    jrt.pivot = new Vector2(0.5f, 0.5f);
                    jrt.sizeDelta = new Vector2(10f, 10f);
                    var jImg = jGo.GetComponent<Image>();
                    jImg.sprite = solidCircleSprite;
                    jImg.raycastTarget = false;
                    jointRects[h, k] = jrt;
                    jointImages[h, k] = jImg;
                    jGo.SetActive(false);
                }
            }
            skeletonRootGo.SetActive(false);

            // --- 2. Compact Bottom-Right AR Hand Control Bar (Scene 2 AR Mode ONLY — HAND TRACK ON/OFF only!) ---
            controlPanelGo = new GameObject("ARHandControlBar", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            controlPanelGo.transform.SetParent(canvasGo.transform, false);
            var panelRt = controlPanelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(1f, 0f);
            panelRt.anchorMax = new Vector2(1f, 0f);
            panelRt.pivot = new Vector2(1f, 0f);
            panelRt.anchoredPosition = new Vector2(-18f, 18f);
            panelRt.sizeDelta = new Vector2(228f, 96f);

            controlPanelGo.GetComponent<Image>().color = new Color(0.04f, 0.09f, 0.15f, 0.90f);
            var vLayout = controlPanelGo.GetComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(10, 10, 8, 8);
            vLayout.spacing = 7f;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            // Live Gesture Status Readout
            var statusGo = new GameObject("GestureStatus", typeof(RectTransform), typeof(TextMeshProUGUI));
            statusGo.transform.SetParent(controlPanelGo.transform, false);
            statusGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 24f);
            txtGestureStatus = statusGo.GetComponent<TextMeshProUGUI>();
            txtGestureStatus.text = "MEDIAPIPE: READY";
            txtGestureStatus.fontSize = 12.5f;
            txtGestureStatus.fontStyle = FontStyles.Bold;
            txtGestureStatus.alignment = TextAlignmentOptions.Center;
            txtGestureStatus.color = new Color(0.35f, 0.96f, 1f, 1f);
            txtGestureStatus.raycastTarget = false;

            // Single Toggle: HAND TRACK ON/OFF
            CreateToggleButton(controlPanelGo.transform, "BtnHandTrackToggle", "HAND TRACK: ON",
                out btnToggleHandTrack, out txtToggleHandTrack, out imgToggleHandTrack);
            btnToggleHandTrack.onClick.AddListener(ToggleHandTracking);

            UpdateToggleButtonVisuals();
            controlPanelGo.SetActive(false);

            // --- 3. Holographic Air Cursor ---
            cursorRootGo = new GameObject("ARHandAirCursor", typeof(RectTransform));
            cursorRootGo.transform.SetParent(canvasGo.transform, false);
            cursorRect = cursorRootGo.GetComponent<RectTransform>();
            cursorRect.sizeDelta = new Vector2(58f, 58f);

            var ringGo = new GameObject("OuterRing", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(cursorRootGo.transform, false);
            var ringRt = ringGo.GetComponent<RectTransform>();
            ringRt.anchorMin = Vector2.zero;
            ringRt.anchorMax = Vector2.one;
            ringRt.sizeDelta = Vector2.zero;
            cursorRingImage = ringGo.GetComponent<Image>();
            cursorRingImage.sprite = circleRingSprite;
            cursorRingImage.color = new Color(0f, 0.94f, 1f, 0.95f);
            cursorRingImage.raycastTarget = false;

            var fillGo = new GameObject("DwellFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(cursorRootGo.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0.18f, 0.18f);
            fillRt.anchorMax = new Vector2(0.82f, 0.82f);
            fillRt.sizeDelta = Vector2.zero;
            cursorDwellFillImage = fillGo.GetComponent<Image>();
            cursorDwellFillImage.sprite = solidCircleSprite;
            cursorDwellFillImage.type = Image.Type.Filled;
            cursorDwellFillImage.fillMethod = Image.FillMethod.Radial360;
            cursorDwellFillImage.fillAmount = 0f;
            cursorDwellFillImage.color = new Color(0.20f, 1.0f, 0.65f, 0.68f);
            cursorDwellFillImage.raycastTarget = false;

            var lblGo = new GameObject("CursorLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            lblGo.transform.SetParent(cursorRootGo.transform, false);
            var lblRt = lblGo.GetComponent<RectTransform>();
            lblRt.anchorMin = new Vector2(0.5f, 0f);
            lblRt.anchorMax = new Vector2(0.5f, 0f);
            lblRt.pivot = new Vector2(0.5f, 1f);
            lblRt.anchoredPosition = new Vector2(0f, -4f);
            lblRt.sizeDelta = new Vector2(96f, 20f);
            cursorLabelText = lblGo.GetComponent<TextMeshProUGUI>();
            cursorLabelText.fontSize = 12f;
            cursorLabelText.fontStyle = FontStyles.Bold;
            cursorLabelText.alignment = TextAlignmentOptions.Center;
            cursorLabelText.color = Color.white;
            cursorLabelText.raycastTarget = false;

            cursorRootGo.SetActive(false);
        }

        private static void CreateToggleButton(Transform parent, string name, string label, out Button btn, out TextMeshProUGUI txt, out Image img)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 44f);

            img = go.GetComponent<Image>();
            img.color = new Color(0.08f, 0.56f, 0.48f, 0.96f);

            btn = go.GetComponent<Button>();
            btn.targetGraphic = img;

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 2f);
            trt.offsetMax = new Vector2(-6f, -2f);

            txt = txtGo.GetComponent<TextMeshProUGUI>();
            txt.text = label;
            txt.fontSize = 14f;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = Color.white;
            txt.raycastTarget = false;
        }

        public void ToggleHandTracking()
        {
            IsHandTrackingEnabled = !IsHandTrackingEnabled;
            if (!IsHandTrackingEnabled) ResetGestureState();
            UpdateToggleButtonVisuals();
        }

        private void UpdateToggleButtonVisuals()
        {
            if (txtToggleHandTrack != null)
            {
                txtToggleHandTrack.text = IsHandTrackingEnabled ? "HAND TRACK: ON" : "HAND TRACK: OFF";
            }
            if (imgToggleHandTrack != null)
            {
                imgToggleHandTrack.color = IsHandTrackingEnabled
                    ? new Color(0.08f, 0.58f, 0.48f, 0.96f)
                    : new Color(0.24f, 0.28f, 0.34f, 0.92f);
            }
        }

        private static void EnsureProceduralSprites()
        {
            if (circleRingSprite != null && solidCircleSprite != null) return;

            const int sz = 64;
            var ringTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var solidTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float center = (sz - 1) * 0.5f;
            float outerR = sz * 0.46f;
            float innerR = sz * 0.36f;

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    float ringAlpha = (d <= outerR && d >= innerR) ? 1f : 0f;
                    float solidAlpha = d <= outerR ? 1f : 0f;
                    ringTex.SetPixel(x, y, new Color(1f, 1f, 1f, ringAlpha));
                    solidTex.SetPixel(x, y, new Color(1f, 1f, 1f, solidAlpha));
                }
            }
            ringTex.Apply();
            solidTex.Apply();

            circleRingSprite = Sprite.Create(ringTex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
            solidCircleSprite = Sprite.Create(solidTex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        }

        #endregion
    }
}
