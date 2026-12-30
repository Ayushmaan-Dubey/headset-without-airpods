using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// The scanned room, drawn by the phone itself. Turn to look around, and really walk to move.
// Tap = switch between one picture and two eyes.  Two fingers = start over from where you are now.
public class HeadsetRoom : MonoBehaviour
{
    public Camera window, leftEye, rightEye;
    public float eyeHeight = 1.6f;
    public float eyeGap = 0.063f;
    public float windowView = 60f, headsetView = 85f; // how much you see up and down, in degrees
    // The back camera sits in the corner of the phone. This is the way from there to the middle of the screen, in metres,
    // and from the screen back to your eyes when it's in a headset box. Measured roughly for an iPhone 14.
    public Vector3 cameraToScreen = new Vector3(0.055f, -0.02f, 0f);
    public float screenToEyes = 0.05f;

#if UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void HeadsetStart();
    [DllImport("__Internal")] static extern void HeadsetStop();
    [DllImport("__Internal")] static extern void HeadsetRead(double[] numbers);
#else
    static void HeadsetStart() { }
    static void HeadsetStop() { }
    static void HeadsetRead(double[] numbers) { }
#endif

    readonly double[] numbers = new double[32];
    readonly HeadPose pose = new HeadPose();
    bool twoEyes;
    bool wasTouching;
    int mostFingers;

    // Numbers for the test
    readonly List<float> times = new List<float>();
    float nextNumbers;
    string line = "";
    int late, all;

    // CHANGED: new. If it can't hold 60 a second, it tries lighter pictures by itself and remembers how each one did.
    static readonly float[] Sharpness = { 1f, 0.8f, 0.65f };
    static readonly int[] Smoothing = { 4, 2, 1 };
    UniversalRenderPipelineAsset look;
    int step;
    float stepStart;
    int stepPictures;
    string tried = "";
    readonly FrameTiming[] timing = new FrameTiming[1];
    double cpuSum, gpuSum;
    int timed;

    void Try(int s)
    {
        step = s;
        if (look != null) { look.renderScale = Sharpness[s]; look.msaaSampleCount = Smoothing[s]; }
        stepStart = Time.unscaledTime + 1.5f; // the first moments after a change don't count
        stepPictures = 0;
    }

    void CheckSpeed()
    {
        float t = Time.unscaledTime - stepStart;
        if (t < 0f) return;
        stepPictures++;
        if (t < 3f) return;
        float speed = stepPictures / t;
        if (speed < 54f && step < Sharpness.Length - 1)
        {
            tried += Sharpness[step] * 100f + "% sharp = " + speed.ToString("0") + "   ";
            Try(step + 1);
        }
        else { stepStart = Time.unscaledTime; stepPictures = 0; }
    }

    void Start()
    {
        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;
        // CHANGED: was 1. That made the app wait for each picture to finish, which I think locked it to 30 a second.
        QualitySettings.maxQueuedFrames = 2;
        look = UniversalRenderPipeline.asset;
        Try(0);
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        HeadsetStart();
        ShowEyes();
    }

    void OnApplicationPause(bool paused)
    {
        if (paused) HeadsetStop(); else HeadsetStart();
    }

    void ShowEyes()
    {
        window.enabled = !twoEyes;
        leftEye.enabled = rightEye.enabled = twoEyes;
        window.fieldOfView = windowView;
        leftEye.fieldOfView = rightEye.fieldOfView = headsetView;
        leftEye.rect = new Rect(0f, 0f, 0.5f, 1f);
        rightEye.rect = new Rect(0.5f, 0f, 0.5f, 1f);
        leftEye.transform.localPosition = new Vector3(-eyeGap * 0.5f, 0f, 0f);
        rightEye.transform.localPosition = new Vector3(eyeGap * 0.5f, 0f, 0f);
    }

    void Update()
    {
        Touches();
        float dt = Time.unscaledDeltaTime;
        CheckSpeed();
        // CHANGED: new. How long the phone's processor and graphics chip really work on each picture.
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
        {
            cpuSum += timing[0].cpuMainThreadFrameTime + timing[0].cpuRenderThreadFrameTime;
            gpuSum += timing[0].gpuFrameTime;
            timed++;
        }
        if (all++ > 120) { times.Add(dt); if (dt > 0.025f) late++; } // skips the first 2 seconds of loading
        if (Time.unscaledTime >= nextNumbers) { nextNumbers = Time.unscaledTime + 1f; Numbers(); }
    }

    // As late as possible, so the picture uses the newest sensor numbers.
    void LateUpdate()
    {
        HeadsetRead(numbers);
        pose.Update(numbers, Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        if (!pose.HasTurn) return;
        var turn = new Quaternion((float)pose.Turn[0], (float)pose.Turn[1], (float)pose.Turn[2], (float)pose.Turn[3]);
        var place = new Vector3((float)pose.Place[0], (float)pose.Place[1], (float)pose.Place[2]);
        Vector3 toEyes = cameraToScreen + (twoEyes ? Vector3.back * screenToEyes : Vector3.zero);
        transform.SetPositionAndRotation(new Vector3(0f, eyeHeight, 0f) + place + turn * toEyes, turn);
    }

    void Touches()
    {
        Touchscreen screen = Touchscreen.current;
        if (screen == null) return;
        int fingers = 0;
        foreach (var t in screen.touches) if (t.press.isPressed) fingers++;
        if (fingers > mostFingers) mostFingers = fingers;
        if (wasTouching && fingers == 0) // decide when the last finger lifts
        {
            if (mostFingers >= 2) pose.StartOver();
            else { twoEyes = !twoEyes; ShowEyes(); }
            mostFingers = 0;
        }
        wasTouching = fingers > 0;
    }

    void Numbers()
    {
        if (times.Count == 0) return;
        float sum = 0f, worst = 0f;
        foreach (float t in times) { sum += t; if (t > worst) worst = t; }
        string[] why = { "", " (starting)", " (moving too fast)", " (not enough to see)", " (finding its place)" };
        string tracking = numbers[12] >= 2 ? "good" : numbers[12] >= 1 ? "weak" + why[Mathf.Clamp((int)numbers[13], 0, 4)] : "OFF";
        string[] heat = { "cool", "warm", "hot", "TOO HOT" };
        line = Mathf.RoundToInt(times.Count / sum) + " pictures a second   slowest " + (worst * 1000f).ToString("0") + " ms   late " + late +
               "   walking: " + tracking + "   phone: " + heat[Mathf.Clamp((int)numbers[24], 0, 3)];
        line += "\nwork: processor " + (timed > 0 ? (cpuSum / timed).ToString("0.0") : "?") + " ms, graphics " +
                (timed > 0 ? (gpuSum / timed).ToString("0.0") : "?") + " ms   sharpness " + (Sharpness[step] * 100f).ToString("0") + "%" +
                (tried.Length > 0 ? "   tried: " + tried : "") + (numbers[29] > 0 ? "   LOW POWER MODE IS ON" : "");
        cpuSum = gpuSum = 0;
        timed = 0;
        times.Clear();
    }

    GUIStyle style;

    void OnGUI()
    {
        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter };
        style.fontSize = Mathf.RoundToInt(Screen.height * 0.03f);
        string words = !pose.HasTurn ? "Waiting for the phone's sensors..." : line + "\nTap = one picture or two eyes     Two fingers = start over";
        GUI.Label(new Rect(0f, Screen.height * 0.82f, Screen.width, Screen.height * 0.17f), words, style);
    }
}
