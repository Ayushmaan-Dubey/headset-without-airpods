using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// The scanned room, drawn by the phone itself. Turn to look around. The Xbox left stick walks where you're looking.
// Tap = switch between one picture and two eyes.  Two fingers = back to the start.  Y = face forward again.
public class HeadsetRoom : MonoBehaviour
{
    public Camera window, leftEye, rightEye;
    public RoomGuests guests; // CHANGED: new. The agents
    public float eyeHeight = 1.6f;
    public float eyeGap = 0.063f;

    // CHANGED: new. The same controller walking as on the Mac.
    [Header("Walking")]
    public float moveSpeed = 1.2f;       // metres per second
    public float stickDeadzone = 0.15f;
    public float bodyRadius = 0.2f;      // how close you can get to things
    public bool walkWithSteps = false;   // true = real steps move you instead, using the back camera

    public float windowView = 60f, headsetView = 85f; // how much you see up and down, in degrees
    // The back camera sits in the corner of the phone. This is the way from there to the middle of the screen, in metres,
    // and from the screen back to your eyes when it's in a headset box. Measured roughly for an iPhone 14.
    public Vector3 cameraToScreen = new Vector3(0.055f, -0.02f, 0f);
    public float screenToEyes = 0.05f;

#if UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void HeadsetStart(int useCamera);
    [DllImport("__Internal")] static extern void HeadsetNewTimer(int way);
    [DllImport("__Internal")] static extern void HeadsetStop();
    [DllImport("__Internal")] static extern void HeadsetThreePictures();
    [DllImport("__Internal")] static extern void HeadsetRead(double[] numbers);
#else
    static void HeadsetStart(int useCamera) { }
    static void HeadsetNewTimer(int way) { }
    static void HeadsetStop() { }
    static void HeadsetThreePictures() { }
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

    // CHANGED: if it can't hold 60 a second, it tries these one by one, remembers how each did, and keeps the best.
    static readonly string[] Names = { "normal", "new timer", "lighter" };
    static readonly int[] Timer = { 0, 1, 1 };
    static readonly float[] Sharpness = { 1f, 1f, 0.7f };
    static readonly int[] Smoothing = { 4, 4, 2 };
    readonly float[] speeds = new float[3];
    bool settled;
    UniversalRenderPipelineAsset look;
    int step;
    float stepStart;
    int stepPictures;
    string tried = "";
    readonly FrameTiming[] timing = new FrameTiming[1];
    double cpuSum, gpuSum, drawSum, waitSum;
    int timed;

    void Try(int s)
    {
        step = s;
        settled = false;
        if (Timer[s] > 0) HeadsetNewTimer(Timer[s]);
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
        if (speed < 54f && !settled)
        {
            speeds[step] = speed;
            tried += Names[step] + " " + speed.ToString("0") + "   ";
            if (step < Names.Length - 1) { Try(step + 1); return; }
            // Nothing reached 60. Keep the sharpest one that did about as well as the best.
            float best = Mathf.Max(speeds);
            int pick = 0;
            while (speeds[pick] < best - 3f) pick++;
            Try(pick);
            settled = true;
        }
        else { stepStart = Time.unscaledTime; stepPictures = 0; }
    }

    void Start()
    {
        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;
        // CHANGED: was 2. iOS then gave the app only 2 pictures to draw on. With one on screen and one waiting,
        // drawing had to stop until the screen was done, which looks like the reason for 30 a second.
        QualitySettings.maxQueuedFrames = 3;
        look = UniversalRenderPipeline.asset;
        HeadsetThreePictures(); // CHANGED: new. Asks iOS directly too
        Try(0);
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        body = new Vector3(0f, eyeHeight, 0f);
        HeadsetStart(walkWithSteps ? 1 : 0);
        ShowEyes();
    }

    void OnApplicationPause(bool paused)
    {
        if (paused) HeadsetStop(); else { HeadsetStart(walkWithSteps ? 1 : 0); HeadsetThreePictures(); Try(0); tried = ""; }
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
            // CHANGED: split up, to find out what holds it at 30
            cpuSum += timing[0].cpuMainThreadFrameTime;
            drawSum += timing[0].cpuRenderThreadFrameTime;
            waitSum += timing[0].cpuMainThreadPresentWaitTime;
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
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        pose.Update(numbers, dt);
        if (!pose.HasTurn) return;
        var turn = new Quaternion((float)pose.Turn[0], (float)pose.Turn[1], (float)pose.Turn[2], (float)pose.Turn[3]);
        var place = new Vector3((float)pose.Place[0], (float)pose.Place[1], (float)pose.Place[2]);
        if (!walkWithSteps)
        {
            Walk((float)HeadMath.Facing(pose.Turn) * Mathf.Rad2Deg, dt);
            // Your eyes sit a bit in front of your neck, so looking down moves them forward a little, like in real life.
            transform.SetPositionAndRotation(body + turn * neckToEyes - Vector3.up * neckToEyes.y, turn);
            return;
        }
        Vector3 toEyes = cameraToScreen + (twoEyes ? Vector3.back * screenToEyes : Vector3.zero);
        transform.SetPositionAndRotation(new Vector3(0f, eyeHeight, 0f) + place + turn * toEyes, turn);
    }

    // ---------------- walking with the controller, the same as PlayerMove on the Mac ----------------

    Vector3 body;
    static readonly Vector3 neckToEyes = new Vector3(0f, 0.075f, 0.09f);

    void Walk(float facing, float dt)
    {
        Gamepad pad = Gamepad.current;
        if (pad == null) return;
        if (pad.buttonNorth.wasPressedThisFrame) pose.StartOver();
        Vector2 stick = pad.leftStick.ReadValue();
        if (stick.magnitude < stickDeadzone) return;
        stick = Vector2.ClampMagnitude(stick, 1f);
        Vector3 move = Quaternion.Euler(0f, facing, 0f) * new Vector3(stick.x, 0f, stick.y) * moveSpeed * dt;
        body += StopAtWalls(Vector3.ClampMagnitude(move, 0.1f)); // a slow picture can't jump you through a wall
    }

    // Stops at walls and furniture, or slides along them.
    Vector3 StopAtWalls(Vector3 move)
    {
        if (Touching(body)) return move; // if you somehow start inside something, you can walk out
        for (int angle = 0; angle <= 80; angle += 20)
        {
            float slow = Mathf.Cos(angle * Mathf.Deg2Rad);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 tryMove = Quaternion.Euler(0f, angle * side, 0f) * move * slow;
                Vector3 spot = body + tryMove;
                if (Physics.Raycast(spot, Vector3.down, eyeHeight + 0.5f) && !Touching(spot)) return tryMove;
            }
        }
        return Vector3.zero;
    }

    bool Touching(Vector3 eye)
    {
        Vector3 feet = eye - Vector3.up * eyeHeight;
        return Physics.CheckCapsule(feet + Vector3.up * (0.35f + bodyRadius), feet + Vector3.up * (eyeHeight - bodyRadius), bodyRadius);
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
            if (mostFingers >= 2) { pose.StartOver(); body = new Vector3(0f, eyeHeight, 0f); }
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
               (walkWithSteps ? "   steps: " + tracking : "   controller: " + (Gamepad.current != null ? "connected" : "NOT connected") + "   " + (guests != null ? guests.State : "")) + "   phone: " + heat[Mathf.Clamp((int)numbers[24], 0, 3)];
        line += "\nwork: main " + (timed > 0 ? (cpuSum / timed).ToString("0.0") : "?") + "  draw " + (timed > 0 ? (drawSum / timed).ToString("0.0") : "?") +
                "  wait " + (timed > 0 ? (waitSum / timed).ToString("0.0") : "?") + "  graphics " +
                (timed > 0 ? (gpuSum / timed).ToString("0.0") : "?") + " ms   iOS allows " + numbers[30].ToString("0") + "/" + numbers[31].ToString("0") + "   using: " + Names[step] +
                (tried.Length > 0 ? "\ntried: " + tried : "") + (numbers[29] > 0 ? "   LOW POWER MODE IS ON" : "");
        cpuSum = gpuSum = drawSum = waitSum = 0;
        timed = 0;
        times.Clear();
    }

    GUIStyle style;

    void OnGUI()
    {
        if (twoEyes) return; // CHANGED: the test numbers only show in the one-picture view
        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter };
        style.fontSize = Mathf.RoundToInt(Screen.height * 0.03f);
        string words = !pose.HasTurn ? "Waiting for the phone's sensors..." : line + "\nX = send the team     Hold RB = talk     Left stick = walk     Y = face forward\nTap = one or two eyes     Two fingers = back to start";
        GUI.Label(new Rect(0f, Screen.height * 0.74f, Screen.width, Screen.height * 0.25f), words, style);
    }
}
