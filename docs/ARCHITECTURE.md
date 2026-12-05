# System Architecture & Workflow Overview

This document provides a technical overview of the **Unity AR PC Builder** software architecture, scene workflows, ARCore stabilization pipeline, native Android Google MediaPipe 21-joint hand-tracking integration, and mobile asset optimization strategy.

---

## 1. High-Level System Architecture

```mermaid
flowchart TB
    subgraph UI["Presentation & Responsive UI Layer"]
        PSU["PartSelectionUI<br/>(Catalog, Socket Filter, Part Cards)"]
        MUS["MobileUIScaler<br/>(720p Scaling, Safe Area, 3x3 Grid, Drawer)"]
        HUD["BuildSummaryUI & SystemControlsBarUI<br/>(Wattage, Power, Cables, BIOS, AR Toggle)"]
        KPI["KnowledgePartInspector<br/>(3D Callout Line, Info Card, Scan Pulse)"]
        AHT_UI["ARHandTrackingController HUD<br/>(21-Joint Holographic Skeleton & Air Cursor)"]
    end

    subgraph CORE["Core Simulation, Hardware & Input Layer"]
        UPI["UnifiedPointerInput<br/>(Unity Input System: Touch + Mouse + Pinch)"]
        CE["CompatibilityEngine<br/>(CPU Socket, RAM, Form Factor Rules)"]
        PSC["PartStagingController & MountSlot<br/>(3D Staging, Nudge/Rotate, Snap VFX)"]
        SYS["CableManager · ThermalPasteManager<br/>PCPowerController · VirtualMonitorBIOS"]
        FX["RGBLightingController · SpinningFan<br/>MobileLightingOptimizer · BuildAudioFeedback"]
        VA["WindowsVoiceAssistant<br/>(Bundled Neural MP3 Narration + Win TTS)"]
    end

    subgraph AR["AR Foundation 6.6 + Google ARCore 6-DoF Layer"]
        S1AR["InteractiveBuildARModeController<br/>(Scene 1 XROrigin Alignment & Floor Scan)"]
        S2AR["KnowledgeARModeController<br/>(Scene 2 ARAnchor, Fixed Focus, Drift Guard)"]
        ARF["ARSession · XROrigin · ARCameraManager<br/>ARPlaneManager · ARRaycastManager · ARAnchorManager"]
    end

    subgraph CV["Native On-Device Computer Vision (Android + Optional PC)"]
        JNI["ARHandTrackingController.cs<br/>(384x288 RGBA32, 21-Joint Filter, Pre-Pinch Lock)"]
        JAVA["MediaPipeHandBridge.java<br/>(MediaPipeHands.androidlib Background Worker)"]
        MP["Google MediaPipe Tasks Vision 0.10.26<br/>(HandLandmarker + hand_landmarker.task)"]
        PY["Tools/ar_hand_tracking_mediapipe.py<br/>(Optional Windows PC/Editor UDP 50555 Bridge)"]
    end

    PSU --> CE
    PSU --> PSC
    HUD --> SYS
    MUS -.adapts.-> PSU
    MUS -.adapts.-> HUD

    UPI --> PSC
    UPI --> KPI
    UPI --> S1AR
    UPI --> S2AR

    PSC --> SYS
    SYS --> FX
    KPI --> VA

    S1AR --> ARF
    S2AR --> ARF
    ARF --> JNI
    JNI <-->|Android JNI / Direct ByteBuffer| JAVA
    JAVA <--> MP
    PY -.UDP 21-Landmark JSON.-> JNI
    JNI --> AHT_UI
    JNI --> KPI
    JNI --> S2AR
```

---

## 2. Scene 1 — Interactive PC Build & Safety Interlock Workflow

Scene 1 (`Assets/Scenes/ExportsScene1.unity`) enforces realistic PC building rules so users learn proper assembly order, hardware compatibility, and electrical/thermal safety.

```mermaid
flowchart LR
    A["1. Select Category<br/>(PartSelectionUI)"] --> B{"Motherboard<br/>Installed?"}
    B -->|Yes & CPU Selected| C["CompatibilityEngine<br/>Filters by Socket<br/>(AM4 / AM5 / LGA)"]
    B -->|Other Parts| D["Display Category<br/>Hardware Cards"]
    C --> E["2. Stage 3D Part<br/>(AssemblyStagingPoint)"]
    D --> E

    E --> F["3. Align / Rotate / Nudge<br/>(StagingActionBar + Touch/Mouse)"]
    F --> G{"System<br/>Powered OFF?"}
    G -->|Powered ON| X1["Blocked!<br/>Toast: Power off PC first"]
    G -->|Powered OFF| H["4. Snap into MountSlot<br/>(Holographic Ring VFX + SFX)"]

    H --> I["5. Apply Thermal Paste<br/>(ThermalPasteManager)"]
    I --> J["6. Install CPU Cooler<br/>& Case Fans"]
    J --> K["7. Connect Power Cables<br/>(CableManager: 24-Pin, EPS, PCIe)"]

    K --> L{"8. Power ON<br/>Safety Gate"}
    L -->|Missing Cables or<br/>Missing Cooler| X2["Boot Blocked /<br/>Thermal Shutdown Guard"]
    L -->|All Checks Pass| M["PC Boots Live!<br/>Spinning Fans · RGB · Boot Audio<br/>VirtualDeskMonitor POST/BIOS"]
    M --> N["Hardware Lock Active<br/>(No Part/Cable Edits<br/>Until Power OFF)"]
```

---

## 3. Scene 2 — AR Floor Anchor & Native MediaPipe 21-Joint Hand Tracking Pipeline

Scene 2 (`Assets/Scenes/KnowledgeViewScene.unity`) runs **Google MediaPipe Hand Landmarker** natively on-device inside the Android APK while keeping ARCore's 6-DoF floor tracking rock-steady against lens focus breathing and hand occlusion.

```mermaid
sequenceDiagram
    autonumber
    participant ARCore as ARCore Camera<br/>(Fixed Focus · ARAnchor)
    participant Unity as ARHandTrackingController.cs<br/>(Unity Main Thread)
    participant Java as MediaPipeHandBridge.java<br/>(Background Executor)
    participant MP as MediaPipe HandLandmarker<br/>(XNNPACK CPU · 21 Joints)
    participant Scene2 as KnowledgeARModeController<br/>& KnowledgePartInspector

    ARCore->>Unity: TryAcquireLatestCpuImage() -> 384x288 RGBA32 (Pinned sbyte[])
    Unity->>Java: submitFrameRgba(bytes, 384, 288, displayRotationDeg)
    Note over Java: Drops frame if busy (zero lag queue)<br/>Auto-rotates upright via SENSOR_ORIENTATION
    Java->>MP: detectForVideo(MPImage, monotonicTimestampMs)
    MP-->>Java: HandLandmarkerResult (up to 2 hands × 21 3D landmarks)
    Java-->>Unity: getLatestResult() -> packed float[134] (single JNI poll)

    Note over Unity: Aspect-Fill Center-Crop Mapping<br/>21-Joint Temporal Smoothing (EMA)<br/>Adaptive One-Euro Filter + 6-Frame Pre-Pinch Aim Lock

    alt Hand Visible in Camera View
        Unity->>Scene2: IsHandCurrentlyVisible = true (Freezes ARAnchor drift!)
        Unity->>Unity: Render Glowing 21-Joint Skeleton + Air Cursor + Pinch Beam
    end

    alt Quick Pinch Tap OR 0.85s Steady Index Dwell
        Unity->>Scene2: TryInspectAtScreenPoint(lockedPrePinchAimPos)
        Scene2->>Scene2: Raycast + 2.8cm AR SphereCast -> Highlight + Callout + Neural Voice MP3
    else Pinch + Horizontal Drag (> 42px)
        Unity->>Scene2: RotatePlacedPC(deltaYaw)
    else Two Real Hands Spread / Close
        Unity->>Scene2: ScalePlacedPC(deltaScale)
    end
```

### Why AR Tracking Stays Stable When Hands Enter the Camera View
1. **Fixed Infinity Focus (`autoFocusRequested = false`):** Prevents the phone's rear camera lens from focus-breathing onto close hands, keeping the background room/floor sharp and preserving camera focal intrinsics for ARCore SLAM.
2. **Native `ARAnchor` + Post-Placement Plane Freeze:** Once the user places the PC on a tracked horizontal floor, a real ARCore `ARAnchor` locks the world pose and `ARPlaneManager` switches to `PlaneDetectionMode.None` until Reset Camera is pressed.
3. **Hand-Occlusion Drift Guard (`SyncStableFloorAnchor`):** Automatically pauses anchor position adjustments while `ARHandTrackingController.IsHandCurrentlyVisible` is true and rejects sudden `> 25 cm` SLAM relocalization spikes.

---

## 4. APK & Mobile Asset Optimization Pipeline

```mermaid
flowchart LR
    RAW["Original Project Build<br/>• 9 GLB Bundles: 2,060.6 MB RGBA32<br/>• ASUS TUF Mesh: 225.8 MB<br/>• Unused Sentis AI: ~28 MB<br/>Total Build Report: ~1.9 GB"]
    --> OPT1["In-Place GLB Texture Downscale<br/>(512px / 768px Lanczos)<br/>Zero Broken Prefabs/fileIDs<br/>-1,867.3 MB (-90.6%)"]
    --> OPT2["Mesh & Geometry Cleanup<br/>• MSI B450 Mesh: 2.85 MB<br/>• RTX 3060 Ti Z-Fight Fix<br/>• Remove com.unity.ai.inference"]
    --> OPT3["Mobile URP & UI Optimization<br/>• MobileLightingOptimizer (GLES3)<br/>• MobileUIScaler (720p + 3x3 Grid)<br/>• Bundled hand_landmarker.task (7.5 MB)"]
    --> FINAL["Optimized Android ARM64 Build<br/>• GLB Textures: 193.3 MB RGBA32<br/>• data.unity3d: ~110 MB<br/>• Stable 60 FPS + Native MediaPipe"]
```

---

## 5. Module Reference Map

| Layer | Key Files | Responsibility |
| :--- | :--- | :--- |
| **Scene 1 Assembly** | `PartStagingController.cs`, `MountSlot.cs`, `PartSpawner.cs`, `CasingManager.cs` | 3D part staging, manual rotate/nudge, calibrated mount slot snapping, chassis switching |
| **Hardware Rules** | `CompatibilityEngine.cs`, `CableManager.cs`, `ThermalPasteManager.cs`, `PCPowerController.cs` | Socket validation, PSU cable wiring, thermal paste + cooler checks, power-on safety lock |
| **Visuals & Audio** | `VirtualMonitorBIOS.cs`, `RGBLightingController.cs`, `SpinningFan.cs`, `BuildAudioFeedback.cs`, `MobileLightingOptimizer.cs` | In-world BIOS screen, RGB fans, WAV/MP3 audio feedback, mobile OpenGL ES 3.0 lighting stability |
| **Responsive UI** | `PartSelectionUI.cs`, `PartCardUI.cs`, `MobileUIScaler.cs`, `BuildSummaryUI.cs`, `SystemControlsBarUI.cs` | Hardware catalog cards, `128×128` icons (`Resources/PartIcons`), mobile safe-area 720p scaling & drawer |
| **Scene 2 Knowledge** | `KnowledgePartInspector.cs`, `KnowledgePartData.cs`, `SciFiCalloutLine.cs`, `WindowsVoiceAssistant.cs` | Part raycast + AR SphereCast, holographic scan pulse, 3D callout line, auto-binding updated GLB boards, neural voice MP3 playback |
| **AR Core (Both Scenes)** | `InteractiveBuildARModeController.cs`, `KnowledgeARModeController.cs`, `UnifiedPointerInput.cs` | 6-DoF floor scanning, hollow cyan reticle, `ARAnchor` locking, touch orbit/pinch/drag input |
| **MediaPipe Hand Tracking** | `ARHandTrackingController.cs`, `MediaPipeHandBridge.java`, `MediaPipeHands.androidlib/build.gradle`, `Tools/ar_hand_tracking_mediapipe.py` | On-device Android 21-joint `HandLandmarker` via direct `ByteBuffer`, 21-joint smoothing, pre-pinch aim lock, holographic skeleton overlay, optional PC UDP bridge |
