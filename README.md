# Unity AR PC Builder

![Unity](https://img.shields.io/badge/Unity-6000.6%20(URP)-black?logo=unity)
![Platform](https://img.shields.io/badge/Platform-Android%20(ARCore)%20%7C%20Windows-3DDC84?logo=android)
![AR Foundation](https://img.shields.io/badge/AR%20Foundation-6.6.2-0096D6)
![MediaPipe](https://img.shields.io/badge/Google%20MediaPipe-21--Joint%20Hand%20Tracking-4285F4?logo=google)

An interactive **3D & Augmented Reality PC Building Simulator and Hardware Explorer** built with **Unity 6 (URP)**, **AR Foundation + Google ARCore**, and **native on-device Google MediaPipe 21-Joint Hand Tracking**.

Users can assemble a custom gaming PC part-by-part with real socket/power/thermal compatibility checks, place their build onto a real physical floor or desk in **6-DoF AR**, and explore internal PC hardware in **Knowledge View** with voice-guided explanations and mid-air hand gestures.

---

## Screenshots

### Scene 1 — Interactive 3D PC Builder & Component Catalog
![Interactive PC Builder UI](docs/screenshots/scene1_interactive_build.png)

### Scene 1 — Open-Chassis 3D Workbench View
![3D Workbench View](docs/screenshots/scene1_workbench_3d.png)

### Scene 2 — 3D Knowledge View (Full System Overview & AR/Voice HUD)
![Knowledge View Overview](docs/screenshots/scene2_knowledge_view.png)

### Scene 2 — Exploded Hardware & Chassis Inspection
![Knowledge View Hardware Close-up](docs/screenshots/scene2_pc_closeup.png)

---

## Key Features

### 1. Interactive PC Builder (`Assets/Scenes/ExportsScene1.unity`)
- **Full Step-by-Step Assembly Workflow:** Stage, align, rotate, nudge, and install 3D hardware components into calibrated chassis mount slots with holographic snap VFX and audio feedback.
- **Real Hardware Compatibility & Safety Interlocks:**
  - **CPU & Motherboard Socket Matching:** Dynamically filters compatible processors (AM4, AM5, LGA 1151 / 1155 / 1156 / 1700) based on the installed motherboard.
  - **Power-Off Safety Lock:** Blocks installing, swapping, removing, re-adjusting, or uncabling parts while the PC is powered ON.
  - **Cable & Cooling Interlocks:** Enforces connected PSU power cables, thermal paste application on CPU, and an installed CPU cooler/heatsink before power-on, plus automatic thermal shutdown protection.
- **Cable Management & RGB Lighting:** Connect/disconnect 24-pin ATX, EPS CPU, and PCIe GPU power cables; live spinning case/GPU fans and RGB lighting effects.
- **Virtual Desk BIOS Monitor:** Interactive in-world monitor displaying real-time boot POST status, BIOS firmware diagnostics, and thermal benchmarks.
- **Mobile-Responsive UI (`MobileUIScaler.cs`):** Automatically scales HUD elements for 6-inch mobile screens with safe-area padding, a compact 3×3 category grid, crisp custom `128×128` hardware icons, and a collapsible `HIDE/SHOW PARTS` drawer.
- **Scene 1 AR Mode (`InteractiveBuildARModeController.cs`):** Place your active PC build onto a real floor or desk in 6-DoF ARCore space, walk around it, drag to spin, pinch to resize, and continue building in AR.

### 2. 3D Knowledge View (`Assets/Scenes/KnowledgeViewScene.unity`)
- **Interactive Hardware Inspector (`KnowledgePartInspector.cs`):** Click or tap any PC component (GPU, Motherboard, CPU, RAM, NVMe SSD, HDD, PSU, Cooler, Case Fans, Chassis) to highlight it with a holographic scan pulse, draw a dynamic callout line, and open its educational breakdown (function + compatibility guide).
- **Neural Voice Guide (`WindowsVoiceAssistant.cs`):** Plays bundled studio-quality neural audio narration clips (`Assets/Audio/KnowledgeVoices/*.mp3`) for every component in both Studio and AR modes on Android & Windows.
- **6-DoF AR Floor Placement (`KnowledgeARModeController.cs`):** Strips studio floor geometry cleanly, scans real horizontal floors with a minimal cyan ring reticle, anchors the PC with a native `ARAnchor`, and locks fixed camera focus (`autoFocusRequested = false`) + occlusion drift guard so AR tracking stays rock-steady even when hands enter the camera view.

### 3. Native Google MediaPipe 21-Joint AR Hand Tracking (Scene 2 AR Mode)
- **Zero Python Server Required on Android:** Runs Google's official **`com.google.mediapipe:tasks-vision:0.10.26`** (`HandLandmarker`, `RunningMode.VIDEO`, XNNPACK CPU delegate) natively inside the APK via a custom Unity 6 `.androidlib` plugin (`Assets/Plugins/Android/MediaPipeHands.androidlib/`) and bundled `hand_landmarker.task` (`hand_detector.tflite` + `hand_landmarks_detector.tflite`).
- **Live 21-Joint Holographic Skeleton Overlay:** Draws real-time glowing cyan bones, joints, fingertip aiming cursor, and gold thumb-index pinch beam aligned pixel-for-pixel over the user's real hands on the AR camera feed (with aspect-fill center-crop compensation for Portrait & Landscape).
- **Precision Skeletal Gesture Engine (`ARHandTrackingController.cs`):**
  - **21-joint temporal smoothing** + **adaptive One-Euro cursor filter**
  - **Pre-Pinch Aim-Lock ring buffer** (locks aim right before thumb & index close together to prevent downward pinch slip on small parts)
  - **Scale-invariant palm-normalized pinch** (`dist(4,8) / dist(0,9)`) with hysteresis & debounce

| Mid-Air Hand Gesture (Scene 2 AR) | Action |
| :--- | :--- |
| **Point Index Finger** | Moves holographic Air Cursor directly at your fingertip |
| **Pinch Tap** *or* **0.85s Steady Point** | Places PC during floor scan, or investigates the targeted 3D PC part |
| **Pinch + Drag Left / Right** | Spins / rotates the anchored 3D PC on the floor |
| **Two Hands Spread / Close** | Smoothly zooms / scales the 3D PC larger or smaller |
| **`HAND TRACK: ON / OFF` Toggle** | Enable or disable camera hand tracking anytime in AR Mode |

- **Optional Windows PC / Editor Bridge:** `Tools/ar_hand_tracking_mediapipe.py` streams all 21 landmarks × 2 hands over UDP (`127.0.0.1:50555`) for desktop webcam testing in Unity Editor.

---

## Hardware Component Catalog

- **Processors (CPUs):** AMD Ryzen 5 5600X (AM4), AMD Ryzen 5 7600 (AM5), AMD Ryzen 7000 Series, Intel Core i9 (9th Gen), Intel Core i5-661, Intel Celeron G1610
- **Motherboards:** MSI B450 TOMAHAWK MAX, ASUS ROG STRIX B550-A GAMING, ASUS ROG STRIX Z490-E GAMING, ASUS ROG STRIX X570-E GAMING, ASUS ROG MAXIMUS IX FORMULA, NZXT N7 Z490
- **Graphics Cards (GPUs):** GeForce RTX 3080 Gaming, GeForce RTX 3060 Ti, Radeon RX Vega 64, Radeon RX 580 Gaming, GeForce GTX 750 Ti, Radeon R7 Series
- **Memory & Storage:** Dual-channel DDR4/DDR5 RAM modules, M.2 NVMe SSDs, SATA HDDs
- **Power, Cooling & Chassis:** ATX Power Supplies, Tower Air Coolers / Heatsinks, RGB & Standard Case Fans, Multiple Tempered-Glass Mid-Tower Casings

---

## Mobile & APK Optimization Highlights

- **~91% Texture Footprint Reduction:** Downscaled embedded textures inside all 9 `.glb` hardware bundles (`2,060.6 MB → 193.3 MB` uncompressed Unity RGBA32, reducing packaged `data.unity3d` to ~110 MB) with zero prefab/material breakage.
- **Geometry & Flicker Cleanup:** Replaced oversized 225 MB motherboard mesh with a normalized 2.85 MB mesh, repaired Z-fighting duplicate triangles and inverted normals on the RTX 3060 Ti mesh, and added `MobileLightingOptimizer.cs` to prevent OpenGL ES 3.0 lighting flicker on mobile GPUs.
- **Lean Dependencies:** Removed unused `com.unity.ai.inference` (~28 MB of unused compute shaders).

---

## Project Structure

```text
Unity_PC_Builder/
├── Assets/
│   ├── Audio/KnowledgeVoices/            # Neural voice narration clips (.mp3) for Knowledge View
│   ├── Knowview/                         # Scene 2 full PC GLB & materials
│   ├── Models/                           # Modular 3D PC hardware GLBs, prefabs & normalized meshes
│   ├── Plugins/Android/
│   │   └── MediaPipeHands.androidlib/    # Native Android Gradle plugin + MediaPipeHandBridge.java + hand_landmarker.task
│   ├── Prefabs/UI/                       # PartCardUI & modular UI prefabs
│   ├── Resources/PartIcons/              # 9 custom 128x128 anti-aliased hardware category icons
│   ├── Scenes/
│   │   ├── ExportsScene1.unity           # Scene 1: Interactive 3D & AR PC Builder
│   │   └── KnowledgeViewScene.unity      # Scene 2: 3D & AR Knowledge View + MediaPipe Hand Tracking
│   ├── Scripts/
│   │   ├── Audio/                        # Build SFX & fan audio feedback
│   │   ├── Building/                     # Staging, MountSlots, Cables, Thermal Paste, BIOS, Scene 1 AR
│   │   ├── Core/                         # CompatibilityEngine, UnifiedPointerInput, ARHandTrackingController
│   │   ├── Editor/                       # ARCore setup & asset utilities
│   │   ├── Knowledge/                    # KnowledgePartInspector, KnowledgeARModeController, VoiceAssistant
│   │   └── UI/                           # PartSelectionUI, MobileUIScaler, BuildSummary, Controls Bar
│   └── Settings/                         # URP PC & Mobile render pipeline assets
├── Packages/                             # Unity 6 packages (URP 17.6, AR Foundation 6.6.2, ARCore 6.6.2, glTFast)
├── ProjectSettings/                      # Input System, XR Plug-in Management, Android ARM64 settings
├── Tools/
│   └── ar_hand_tracking_mediapipe.py     # Optional Windows PC / Unity Editor MediaPipe 21-joint UDP bridge
└── docs/screenshots/                     # Live Unity captures used in this README
```

---

## Getting Started

### Prerequisites
- **Unity:** `6000.6.10f1` (Unity 6) with **Android Build Support** (SDK, NDK, OpenJDK)
- **Android Device:** ARCore-supported ARM64 device (Android 8.0 / API 26+, tested on Google Pixel 7a)

### Opening & Building for Android
1. Clone this repository and open the project folder in **Unity Hub** (`Unity 6000.6.10f1`).
2. Wait for Unity to import assets and resolve packages (`AR Foundation 6.6.2`, `ARCore 6.6.2`, `glTFast`, `URP`).
3. Open **File → Build Profiles → Android**, connect your Android phone via USB or Wireless ADB, and click **Build And Run**.
   - On the first Android build, Gradle automatically downloads `com.google.mediapipe:tasks-vision:0.10.26` from Google Maven (`google()`).

### Optional: Testing MediaPipe Hand Tracking in Unity Editor (Windows PC)
```bash
pip install opencv-python mediapipe
python Tools/ar_hand_tracking_mediapipe.py
```
Enter Play Mode in `KnowledgeViewScene.unity`, toggle **AR Mode: ON**, and hold your hand in front of your webcam to see the live 21-joint skeleton & gestures inside Unity.
