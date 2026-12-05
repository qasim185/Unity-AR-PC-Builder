"""
AR 21-Joint MediaPipe Hand Tracking Companion Bridge (Windows PC / Unity Editor)
--------------------------------------------------------------------------------
Streams ALL 21 3D hand landmarks for up to 2 hands from Google MediaPipe Hands
to Unity's ARHandTrackingController over UDP 127.0.0.1:50555 so Unity renders
the live 21-joint holographic skeleton & runs the exact same gesture engine.

(Note: Android APK builds run Google MediaPipe Hand Landmarker natively on-device
via MediaPipeHands.androidlib + StreamingAssets/hand_landmarker.task — no Python needed on phone!)

Install dependencies:
    pip install opencv-python mediapipe

Run while Unity Editor is in Play Mode + AR Mode (Scene 1 or Scene 2):
    python Tools/ar_hand_tracking_mediapipe.py
"""

import json
import socket
import sys
import time

try:
    import cv2
    import mediapipe as mp
except ImportError:
    print("Missing dependencies! Install with:\n    pip install opencv-python mediapipe")
    sys.exit(1)

UDP_IP = "127.0.0.1"
UDP_PORT = 50555


def main():
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    cap = cv2.VideoCapture(0)
    if not cap.isOpened():
        print("[ERROR] Could not open webcam (index 0).")
        sys.exit(1)

    mp_hands = mp.solutions.hands
    mp_draw = mp.solutions.drawing_utils
    hands = mp_hands.Hands(
        static_image_mode=False,
        max_num_hands=2,
        min_detection_confidence=0.65,
        min_tracking_confidence=0.60,
    )

    print(f"[AR MediaPipe Bridge] Streaming 21-joint hand skeletons to udp://{UDP_IP}:{UDP_PORT} (press 'q' to quit)...")

    try:
        while True:
            ok, frame = cap.read()
            if not ok:
                time.sleep(0.01)
                continue

            frame = cv2.flip(frame, 1)  # Mirror webcam for natural cursor aiming
            h_px, w_px = frame.shape[:2]
            rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
            res = hands.process(rgb)

            hand_items = []
            if res.multi_hand_landmarks:
                for idx, hand_lm in enumerate(res.multi_hand_landmarks[:2]):
                    is_right = True
                    score = 0.95
                    if res.multi_handedness and idx < len(res.multi_handedness):
                        cls = res.multi_handedness[idx].classification[0]
                        is_right = cls.label.lower() != "left"
                        score = float(cls.score)

                    flat_lm = []
                    for pt in hand_lm.landmark:
                        flat_lm.append(round(float(pt.x), 4))
                        flat_lm.append(round(float(pt.y), 4))
                        flat_lm.append(round(float(pt.z), 4))

                    hand_items.append({
                        "isRight": is_right,
                        "score": round(score, 3),
                        "lm": flat_lm,
                    })
                    mp_draw.draw_landmarks(frame, hand_lm, mp_hands.HAND_CONNECTIONS)

            payload = {
                "handCount": len(hand_items),
                "width": int(w_px),
                "height": int(h_px),
                "hands": hand_items,
            }
            sock.sendto(json.dumps(payload, separators=(",", ":")).encode("utf-8"), (UDP_IP, UDP_PORT))

            label = f"MEDIAPIPE 21-JOINT: {len(hand_items)} HAND(S)" if hand_items else "MEDIAPIPE: Show hand"
            color = (0, 240, 255) if hand_items else (180, 180, 180)
            cv2.putText(frame, label, (16, 36), cv2.FONT_HERSHEY_SIMPLEX, 0.85, color, 2)

            cv2.imshow("Google MediaPipe 21-Joint Hand Tracking (Unity AR Bridge)", frame)
            if cv2.waitKey(1) & 0xFF == ord("q"):
                break
    finally:
        hands.close()
        cap.release()
        cv2.destroyAllWindows()
        sock.close()


if __name__ == "__main__":
    main()
