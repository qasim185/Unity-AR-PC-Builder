package com.pcbuilder.mediapipe;

import android.app.Activity;
import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Matrix;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraManager;
import android.os.SystemClock;
import android.util.Log;

import com.google.mediapipe.framework.image.BitmapImageBuilder;
import com.google.mediapipe.framework.image.MPImage;
import com.google.mediapipe.tasks.components.containers.Category;
import com.google.mediapipe.tasks.components.containers.NormalizedLandmark;
import com.google.mediapipe.tasks.core.BaseOptions;
import com.google.mediapipe.tasks.core.Delegate;
import com.google.mediapipe.tasks.vision.core.RunningMode;
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarker;
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarkerResult;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicBoolean;

/**
 * Native Android bridge running Google MediaPipe Hand Landmarker (21 3D hand joints x up to 2 hands)
 * on live ARCore camera frames on a dedicated background worker thread (XNNPACK CPU delegate so
 * it never conflicts with Unity/ARCore's OpenGL ES context).
 */
public class MediaPipeHandBridge {
    private static final String TAG = "MediaPipeHandBridge";
    private static final int MAX_HANDS = 2;
    private static final int LANDMARKS_PER_HAND = 21;
    private static final int FLOATS_PER_HAND = 2 + (LANDMARKS_PER_HAND * 3); // handedness, score, 21*(x,y,z) = 65

    private volatile HandLandmarker handLandmarker;
    private volatile boolean initialized = false;
    private volatile boolean initializing = false;
    private volatile String statusMessage = "NOT_INIT";
    private volatile int rearSensorOrientation = 90;

    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final AtomicBoolean isProcessing = new AtomicBoolean(false);
    private final Object resultLock = new Object();

    private float[] latestResult = null;
    private long resultSeq = 0;
    private long lastTimestampMs = 0;
    private Bitmap rawBitmap = null;

    public void initialize(final Activity activity, final String modelAssetPath) {
        if (initialized || initializing || activity == null) {
            return;
        }
        initializing = true;
        statusMessage = "LOADING MODEL...";
        final Context appContext = activity.getApplicationContext();
        final String assetPath = (modelAssetPath == null || modelAssetPath.isEmpty())
                ? "hand_landmarker.task"
                : modelAssetPath;

        worker.execute(new Runnable() {
            @Override
            public void run() {
                try {
                    rearSensorOrientation = detectRearCameraSensorOrientation(appContext);

                    // Load hand_landmarker.task via AssetManager InputStream into a direct ByteBuffer.
                    // Works 100% reliably in BOTH "Build And Run" AND "Patch And Run" (Pram), even if compressed in APK!
                    ByteBuffer modelBuffer = loadAssetToDirectByteBuffer(appContext, assetPath);

                    BaseOptions baseOptions = BaseOptions.builder()
                            .setModelAssetBuffer(modelBuffer)
                            .setDelegate(Delegate.CPU)
                            .build();

                    HandLandmarker.HandLandmarkerOptions options =
                            HandLandmarker.HandLandmarkerOptions.builder()
                                    .setBaseOptions(baseOptions)
                                    .setRunningMode(RunningMode.VIDEO)
                                    .setNumHands(MAX_HANDS)
                                    .setMinHandDetectionConfidence(0.55f)
                                    .setMinHandPresenceConfidence(0.55f)
                                    .setMinTrackingConfidence(0.50f)
                                    .build();

                    handLandmarker = HandLandmarker.createFromOptions(appContext, options);
                    initialized = true;
                    statusMessage = "MEDIAPIPE READY";
                    Log.i(TAG, "Google MediaPipe HandLandmarker initialized! modelBytes=" + modelBuffer.capacity() + " rearSensorOrientation=" + rearSensorOrientation);
                } catch (Throwable t) {
                    initialized = false;
                    statusMessage = "ERR: " + t.getClass().getSimpleName() + ": " + t.getMessage();
                    Log.e(TAG, "Failed to initialize MediaPipe HandLandmarker", t);
                } finally {
                    initializing = false;
                }
            }
        });
    }

    public boolean isReady() {
        return initialized && handLandmarker != null;
    }

    public String getStatus() {
        return statusMessage;
    }

    public int getRearSensorOrientation() {
        return rearSensorOrientation;
    }

    /**
     * Submits a raw RGBA32 camera frame from Unity ARCore (XRCpuImage.Convert) for async inference.
     * Drops the frame cleanly without blocking Unity if MediaPipe is still finishing the previous frame.
     *
     * @param rgbaBytes          RGBA_8888 pixel bytes (width * height * 4)
     * @param width              Sensor image width
     * @param height             Sensor image height
     * @param displayRotationDeg Current display rotation in degrees (0=Portrait, 90=LandscapeLeft, 180, 270=LandscapeRight)
     */
    public boolean submitFrameRgba(final byte[] rgbaBytes, final int width, final int height, final int displayRotationDeg) {
        if (!initialized || handLandmarker == null || rgbaBytes == null || width <= 0 || height <= 0) {
            return false;
        }
        if (rgbaBytes.length < width * height * 4) {
            return false;
        }
        if (!isProcessing.compareAndSet(false, true)) {
            return false; // Busy with previous frame -> drop to prevent latency buildup
        }

        worker.execute(new Runnable() {
            @Override
            public void run() {
                Bitmap uprightBitmap = null;
                try {
                    if (rawBitmap == null || rawBitmap.getWidth() != width || rawBitmap.getHeight() != height) {
                        if (rawBitmap != null && !rawBitmap.isRecycled()) {
                            rawBitmap.recycle();
                        }
                        rawBitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
                    }

                    ByteBuffer buf = ByteBuffer.wrap(rgbaBytes, 0, width * height * 4);
                    rawBitmap.copyPixelsFromBuffer(buf);

                    int rotDeg = ((rearSensorOrientation - displayRotationDeg) % 360 + 360) % 360;
                    if (rotDeg != 0) {
                        Matrix m = new Matrix();
                        m.postRotate(rotDeg);
                        uprightBitmap = Bitmap.createBitmap(rawBitmap, 0, 0, width, height, m, false);
                    } else {
                        uprightBitmap = rawBitmap;
                    }

                    int uprightW = uprightBitmap.getWidth();
                    int uprightH = uprightBitmap.getHeight();

                    MPImage mpImage = new BitmapImageBuilder(uprightBitmap).build();

                    long ts = SystemClock.uptimeMillis();
                    if (ts <= lastTimestampMs) {
                        ts = lastTimestampMs + 1;
                    }
                    lastTimestampMs = ts;

                    HandLandmarker hl = handLandmarker;
                    if (hl == null) {
                        return;
                    }

                    HandLandmarkerResult result = hl.detectForVideo(mpImage, ts);
                    packResult(result, uprightW, uprightH);
                } catch (Throwable t) {
                    statusMessage = "RUN ERR: " + t.getMessage();
                    Log.w(TAG, "MediaPipe inference error", t);
                } finally {
                    if (uprightBitmap != null && uprightBitmap != rawBitmap && !uprightBitmap.isRecycled()) {
                        uprightBitmap.recycle();
                    }
                    isProcessing.set(false);
                }
            }
        });

        return true;
    }

    private void packResult(HandLandmarkerResult result, int uprightW, int uprightH) {
        List<List<NormalizedLandmark>> allHands = (result != null) ? result.landmarks() : null;
        List<List<Category>> allHandedness = (result != null) ? result.handedness() : null;

        int handCount = (allHands != null) ? Math.min(allHands.size(), MAX_HANDS) : 0;
        float[] packed = new float[4 + handCount * FLOATS_PER_HAND];

        resultSeq++;
        packed[0] = (float) handCount;
        packed[1] = (float) uprightW;
        packed[2] = (float) uprightH;
        packed[3] = (float) (resultSeq & 0x7FFFFF);

        for (int h = 0; h < handCount; h++) {
            int base = 4 + h * FLOATS_PER_HAND;

            float isRight = 1.0f;
            float score = 0.9f;
            if (allHandedness != null && h < allHandedness.size()) {
                List<Category> cats = allHandedness.get(h);
                if (cats != null && !cats.isEmpty()) {
                    Category c = cats.get(0);
                    String name = c.categoryName();
                    isRight = (name != null && name.equalsIgnoreCase("Left")) ? 0.0f : 1.0f;
                    score = c.score();
                }
            }
            packed[base] = isRight;
            packed[base + 1] = score;

            List<NormalizedLandmark> lms = allHands.get(h);
            int count = Math.min(lms.size(), LANDMARKS_PER_HAND);
            for (int k = 0; k < count; k++) {
                NormalizedLandmark lm = lms.get(k);
                int idx = base + 2 + k * 3;
                packed[idx] = lm.x();
                packed[idx + 1] = lm.y();
                packed[idx + 2] = lm.z();
            }
        }

        synchronized (resultLock) {
            latestResult = packed;
        }
    }

    public float[] getLatestResult() {
        synchronized (resultLock) {
            return latestResult;
        }
    }

    public void release() {
        initialized = false;
        worker.execute(new Runnable() {
            @Override
            public void run() {
                try {
                    if (handLandmarker != null) {
                        handLandmarker.close();
                        handLandmarker = null;
                    }
                    if (rawBitmap != null && !rawBitmap.isRecycled()) {
                        rawBitmap.recycle();
                        rawBitmap = null;
                    }
                } catch (Throwable ignored) {
                }
            }
        });
    }

    private static ByteBuffer loadAssetToDirectByteBuffer(Context context, String assetPath) throws IOException {
        try (InputStream is = context.getAssets().open(assetPath);
             ByteArrayOutputStream baos = new ByteArrayOutputStream(8 * 1024 * 1024)) {
            byte[] chunk = new byte[65536];
            int read;
            while ((read = is.read(chunk)) != -1) {
                baos.write(chunk, 0, read);
            }
            byte[] allBytes = baos.toByteArray();
            ByteBuffer direct = ByteBuffer.allocateDirect(allBytes.length);
            direct.put(allBytes);
            direct.rewind();
            return direct;
        }
    }

    private static int detectRearCameraSensorOrientation(Context context) {
        try {
            CameraManager cm = (CameraManager) context.getSystemService(Context.CAMERA_SERVICE);
            if (cm != null) {
                for (String id : cm.getCameraIdList()) {
                    CameraCharacteristics cc = cm.getCameraCharacteristics(id);
                    Integer facing = cc.get(CameraCharacteristics.LENS_FACING);
                    if (facing != null && facing == CameraCharacteristics.LENS_FACING_BACK) {
                        Integer orient = cc.get(CameraCharacteristics.SENSOR_ORIENTATION);
                        if (orient != null) {
                            return orient;
                        }
                    }
                }
            }
        } catch (Throwable ignored) {
        }
        return 90;
    }
}
