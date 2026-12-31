using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Shows the agents on the phone. The Mac does all their thinking and moving, and this copies it.
// It also tells the Mac where your head is and which controller buttons you press.
// All the words are real 3D text in the room, so both eyes see them in the same place.
[DefaultExecutionOrder(50)] // runs after HeadsetRoom has moved your head
public class RoomGuests : MonoBehaviour
{
    [Serializable] public class Guest
    {
        public string who;
        public Transform model;
        public SkinnedMeshRenderer skin;
        [NonSerialized] public Transform[] bones;  // in the Mac's order
        [NonSerialized] public Words name, bubble;
        [NonSerialized] public Transform head;
    }

    public HeadsetRoom you;
    public Guest[] guests;
    public Transform scoutPhone;
    public Material plain, panel;                  // made by BuildForPhone, so Unity keeps their shaders in the app
    public TextAsset mac;                          // where the Mac is, and the secret code. Made by build.sh

    static readonly Color[] NameColors = { new Color(0.8f, 0.6f, 1f), new Color(1f, 0.85f, 0.2f), new Color(0.4f, 0.8f, 1f) };

    RoomClient client;
    readonly Playback playback = new Playback();
    readonly Queue<KeyValuePair<byte, byte[]>> news = new Queue<KeyValuePair<byte, byte[]>>();
    static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    RoomScene scene = new RoomScene();
    List<BodySetup> setup = new List<BodySetup>();
    bool wasConnected;
    float lostAt;

    class Dot { public Transform ball; public Material paint; public Words name; public bool used; }
    readonly Dictionary<int, Dot> dots = new Dictionary<int, Dot>();
    LineRenderer view;
    Words main, chat, big;
    Transform board;                               // floats in front of you and holds the main words

    public string State { get { return client == null ? "Mac: not set up" : client.pipe.Connected ? "Mac: connected" : "Mac: looking"; } }

    void Start()
    {
        foreach (Guest g in guests) g.model.gameObject.SetActive(false);
        scoutPhone.gameObject.SetActive(false);
        view = new GameObject("Scout view").AddComponent<LineRenderer>();
        view.material = new Material(plain);
        view.startWidth = view.endWidth = 0.012f;
        view.enabled = false;

        // CHANGED: new. The dark panel behind words now shows in front of everything, like the words do.
        // Before, furniture closer than the words hid the panel, which made them hard to read.
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        panel = new Material(font.material) { mainTexture = Texture2D.whiteTexture, renderQueue = 2990 };
        panel.SetColor("_Color", new Color(0f, 0f, 0f, 0.7f));

        board = new GameObject("Board").transform;
        main = new Words(board, panel, 0.045f, 34); // CHANGED: bigger, was 0.032
        chat = new Words(board, panel, 0.045f, 30); // CHANGED: bigger, was 0.032
        big = new Words(board, null, 0.12f, 20);
        main.at.localPosition = new Vector3(0f, -0.36f, 0f);
        chat.at.localPosition = new Vector3(0f, 0.3f, 0f);
        big.at.localPosition = new Vector3(0f, 0.08f, 0f);
        for (int i = 0; i < guests.Length; i++)
        {
            guests[i].name = new Words(null, null, 0.055f, 20);
            guests[i].bubble = new Words(null, panel, 0.042f, 30);
        }

        string[] lines = mac != null ? mac.text.Split('\n') : new string[0];
        if (lines.Length < 2 || lines[0].Trim().Length < 16) return;
        var hosts = new List<string>();
        for (int i = 1; i < lines.Length; i++) if (lines[i].Trim().Length > 0) hosts.Add(lines[i].Trim());
        if (hosts.Count == 0) return;
        client = new RoomClient(hosts.ToArray(), RoomWire.Port, lines[0].Trim())
        {
            Heard = (kind, body) =>
            {
                if (kind == RoomWire.Frame) playback.Add(RoomWire.ReadFrame(body), clock.Elapsed.TotalSeconds);
                else lock (news) news.Enqueue(new KeyValuePair<byte, byte[]>(kind, body));
            }
        };
        client.Start();
    }

    void OnApplicationPause(bool paused)
    {
        if (client == null) return;
        if (paused) client.Stop(); else client.Start();
    }

    void OnDestroy() { client?.Stop(); }

    void LateUpdate()
    {
        if (client != null && client.pipe.Connected) client.pipe.SendNewest(RoomWire.Report, RoomWire.Write(MyReport()));
        ReadNews();

        bool here = client != null && client.pipe.Connected;
        if (here != wasConnected) { wasConnected = here; lostAt = Time.unscaledTime; }
        bool show = (here || Time.unscaledTime - lostAt < 3f) // a short break doesn't make everyone vanish
                    && playback.At(clock.Elapsed.TotalSeconds, out RoomFrame a, out RoomFrame b, out float part) && Pose(a, b, part);
        if (!show)
        {
            foreach (Guest g in guests) g.model.gameObject.SetActive(false);
            scoutPhone.gameObject.SetActive(false);
            view.enabled = false;
        }
        ShowWords(here || show);
    }

    int lastButtons;

    HeadReport MyReport()
    {
        var r = new HeadReport();
        Vector3 p = you.transform.position;
        Quaternion q = you.transform.rotation;
        r.head = new[] { p.x, p.y, p.z, q.x, q.y, q.z, q.w };
        Gamepad pad = Gamepad.current;
        int now = 0;
        if (pad != null)
        {
            if (pad.buttonWest.isPressed) now |= HeadReport.X;
            if (pad.buttonSouth.isPressed) now |= HeadReport.A;
            if (pad.buttonEast.isPressed) now |= HeadReport.B;
            if (pad.rightShoulder.isPressed) now |= HeadReport.RB;
        }
        r.buttons = now;
        // Only the newest report is sent, so a button change goes separately to make sure it's never skipped.
        if (now != lastButtons) { lastButtons = now; client.pipe.Send(RoomWire.Report, RoomWire.Write(r)); }
        return r;
    }

    void ReadNews()
    {
        while (true)
        {
            KeyValuePair<byte, byte[]> one;
            lock (news) { if (news.Count == 0) return; one = news.Dequeue(); }
            if (one.Key == RoomWire.Scene) scene = RoomWire.ReadScene(one.Value);
            else if (one.Key == RoomWire.Setup) { setup = RoomWire.ReadSetup(one.Value); foreach (BodySetup s in setup) Match(s); }
        }
    }

    // Finds our copy of each bone the Mac is going to talk about.
    void Match(BodySetup s)
    {
        foreach (Guest g in guests)
        {
            if (g.who != s.who) continue;
            var mine = new Dictionary<string, Transform>();
            foreach (Transform t in g.model.GetComponentsInChildren<Transform>(true))
                if (t != g.model) { string n = Plain(t.name); if (!mine.ContainsKey(n)) mine[n] = t; }
            g.bones = new Transform[s.bones.Length];
            int missing = 0;
            for (int i = 0; i < s.bones.Length; i++) if (!mine.TryGetValue(Plain(s.bones[i]), out g.bones[i])) missing++;
            mine.TryGetValue("Bip01 Head", out g.head);
            if (missing > 0) Debug.LogWarning(g.who + ": " + missing + " bones don't match.");
        }
    }

    static string Plain(string name) { return name.Replace("(Clone)", "").Trim(); }

    // ---------------- the agents' bodies ----------------

    bool Pose(RoomFrame a, RoomFrame b, float part)
    {
        foreach (Guest g in guests)
        {
            BodyFrame p = Find(a, g.who), q = Find(b, g.who);
            if (q == null) q = p;
            if (p == null) p = q;
            bool on = p != null && g.bones != null && p.bones.Length == g.bones.Length * 7 && q.bones.Length == p.bones.Length;
            if (g.model.gameObject.activeSelf != on) g.model.gameObject.SetActive(on);
            if (!on) continue;

            // A big jump means they were moved on purpose, so don't slide them across the room.
            float k = (Place(p.root, 0) - Place(q.root, 0)).sqrMagnitude > 1f ? 1f : part;
            g.model.SetPositionAndRotation(Vector3.Lerp(Place(p.root, 0), Place(q.root, 0), k), Quaternion.Slerp(Turn(p.root, 0), Turn(q.root, 0), k));
            g.model.localScale = new Vector3(q.scale[0], q.scale[1], q.scale[2]);
            for (int i = 0; i < g.bones.Length; i++)
            {
                if (g.bones[i] == null) continue;
                g.bones[i].localPosition = Vector3.Lerp(Place(p.bones, i * 7), Place(q.bones, i * 7), k);
                g.bones[i].localRotation = Quaternion.Slerp(Turn(p.bones, i * 7), Turn(q.bones, i * 7), k);
            }
            int shapes = Mathf.Min(g.skin.sharedMesh.blendShapeCount, Mathf.Min(p.shapes.Length, q.shapes.Length));
            for (int i = 0; i < shapes; i++) g.skin.SetBlendShapeWeight(i, Mathf.Lerp(p.shapes[i], q.shapes[i], k));
        }

        bool phone = a.hasPhone && b.hasPhone;
        if (scoutPhone.gameObject.activeSelf != phone) scoutPhone.gameObject.SetActive(phone);
        if (phone) scoutPhone.SetPositionAndRotation(Vector3.Lerp(Place(a.phone, 0), Place(b.phone, 0), part), Quaternion.Slerp(Turn(a.phone, 0), Turn(b.phone, 0), part));

        view.enabled = a.line.Length >= 6;
        if (view.enabled)
        {
            view.positionCount = a.line.Length / 3;
            for (int i = 0; i < view.positionCount; i++) view.SetPosition(i, Place(a.line, i * 3));
            view.material.SetColor("_BaseColor", new Color32(a.lineColor[0], a.lineColor[1], a.lineColor[2], 255));
        }
        return true;
    }

    static BodyFrame Find(RoomFrame f, string who) { foreach (BodyFrame b in f.bodies) if (b.who == who) return b; return null; }
    static Vector3 Place(float[] f, int i) { return new Vector3(f[i], f[i + 1], f[i + 2]); }
    static Quaternion Turn(float[] f, int i) { return new Quaternion(f[i + 3], f[i + 4], f[i + 5], f[i + 6]); }

    // ---------------- markers and words ----------------

    void ShowWords(bool connected)
    {
        Vector3 eyes = you.transform.position;
        Vector3 ahead = you.transform.forward;

        // The main words float 1.3 metres ahead and follow your head softly, so they don't feel stuck to your face.
        Quaternion level = Quaternion.LookRotation(ahead, Mathf.Abs(ahead.y) > 0.95f ? you.transform.up : Vector3.up);
        float ease = 1f - Mathf.Exp(-7f * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        board.rotation = Quaternion.Slerp(board.rotation, level, ease);
        board.position = eyes + board.rotation * Vector3.forward * 1.3f;

        foreach (Dot d in dots.Values) d.used = false;
        // CHANGED: only the marker you look at most directly shows its name, plus the one being asked about.
        int nearest = -1;
        float best = 12f; // degrees from the middle of your view
        if (connected)
            foreach (RoomMarker m in scene.markers)
            {
                float a = Vector3.Angle(ahead, new Vector3(m.x, m.y, m.z) - eyes);
                if (a < best) { best = a; nearest = m.id; }
            }
        if (connected)
            foreach (RoomMarker m in scene.markers)
            {
                if (!dots.TryGetValue(m.id, out Dot d)) dots[m.id] = d = NewDot();
                d.used = true;
                d.ball.position = new Vector3(m.x, m.y, m.z);
                d.paint.SetColor("_BaseColor", new Color32(m.r, m.g, m.b, 255));
                float far = Vector3.Distance(eyes, d.ball.position);
                d.name.Show(m.asked || m.id == nearest ? m.name : "", Color.white);
                d.name.Face(d.ball.position + Vector3.up * (0.05f + 0.03f * far), eyes, Mathf.Clamp(far / 1.6f, 0.5f, 2f));
            }
        var gone = new List<int>();
        foreach (var d in dots) if (!d.Value.used) gone.Add(d.Key);
        foreach (int id in gone) { Destroy(dots[id].ball.gameObject); dots[id].name.Remove(); dots.Remove(id); }

        for (int i = 0; i < guests.Length; i++)
        {
            Guest g = guests[i];
            bool on = g.model.gameObject.activeSelf && g.head != null;
            int n = Array.IndexOf(RoomWire.Names, g.who);
            g.name.Show(on ? g.who : "", NameColors[Mathf.Max(0, n)]);
            string thought = on && n >= 0 ? scene.thinking[n] : "";
            g.bubble.Show(thought, Color.white);
            if (!on) continue;
            float size = Mathf.Clamp(Vector3.Distance(eyes, g.head.position) / 2f, 0.6f, 1.6f);
            Vector3 top = g.head.position + Vector3.up * 0.3f;
            g.name.Face(top, eyes, size);
            g.bubble.Face(top + Vector3.up * (0.06f * size + g.bubble.Tall * size * 0.5f + 0.02f), eyes, size);
        }

        string words;
        if (client == null) words = "";
        else if (!connected) words = "Looking for your Mac...\nPress Play in Unity.";
        else if (scene.question.Length > 0)
        {
            string done = "";
            for (int i = 0; i < scene.swingsNeeded; i++) done += i < scene.swings ? " * " : " - ";
            words = scene.question + "\nNod = yes   Shake = no  " + done;
        }
        else words = scene.subtitle.Length > 0 ? scene.subtitle : scene.status;
        main.Show(words, Color.white);
        chat.Show(connected ? scene.chat : "", scene.listening ? new Color(0.5f, 1f, 0.6f) : Color.white);
        big.Show(connected ? scene.big : "", new Color32(scene.bigColor[0], scene.bigColor[1], scene.bigColor[2], 255));
    }

    Dot NewDot()
    {
        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(ball.GetComponent<Collider>());
        ball.name = "Marker";
        ball.transform.localScale = Vector3.one * 0.05f;
        var d = new Dot { ball = ball.transform, paint = new Material(plain), name = new Words(null, panel, 0.036f, 28) };
        ball.GetComponent<Renderer>().sharedMaterial = d.paint;
        return d;
    }

    // Text that stands in the room, with an optional dark panel behind it.
    public class Words
    {
        public readonly Transform at;
        readonly TextMesh text;
        readonly Transform back;
        readonly int wide;
        string shown = "";
        static Font font;
        static float unit;     // how tall one line is before resizing

        public float Tall { get; private set; }

        // tall = the height of one line in metres. wide = letters before it starts a new line.
        public Words(Transform parent, Material panel, float tall, int wide)
        {
            this.wide = wide;
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            at = new GameObject("Words").transform;
            if (parent != null) at.SetParent(parent, false);
            var letters = new GameObject("Letters");
            letters.transform.SetParent(at, false);
            text = letters.AddComponent<TextMesh>();
            text.font = font;
            text.fontSize = 80;
            text.characterSize = 0.1f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.richText = false;
            letters.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            if (unit <= 0f)
            {
                text.text = "Ag";
                unit = letters.GetComponent<MeshRenderer>().bounds.size.y;
                if (unit <= 0.01f || unit > 10f) unit = 0.92f; // about right for this font and size
                text.text = "";
            }
            letters.transform.localScale = Vector3.one * (tall / unit);
            if (panel != null)
            {
                GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.GetComponent<Renderer>().sharedMaterial = panel;
                back = q.transform;
                back.SetParent(at, false);
                back.localPosition = new Vector3(0f, 0f, 0.004f);
            }
            line = tall;
            at.gameObject.SetActive(false);
        }

        readonly float line;

        public void Show(string words, Color color)
        {
            bool on = words.Length > 0;
            if (at.gameObject.activeSelf != on) at.gameObject.SetActive(on);
            if (!on) return;
            if (text.color != color) text.color = color;
            if (words == shown) return;
            shown = words;
            string wrapped = Wrap(words, wide, out int lines, out int longest);
            text.text = wrapped;
            Tall = lines * line * 1.12f + line * 0.9f;
            if (back != null) back.localScale = new Vector3(longest * line * 0.52f + line * 1.6f, Tall, 1f);
        }

        // Turns the text toward your eyes, standing up straight.
        public void Face(Vector3 place, Vector3 eyes, float size)
        {
            Vector3 away = place - eyes;
            if (away.sqrMagnitude < 0.0001f) return;
            at.SetPositionAndRotation(place, Quaternion.LookRotation(away));
            at.localScale = Vector3.one * size;
        }

        public void Remove() { Destroy(at.gameObject); }
    }

    public static string Wrap(string words, int wide, out int lines, out int longest)
    {
        var all = new System.Text.StringBuilder();
        lines = 0; longest = 0;
        foreach (string part in words.Split('\n'))
        {
            string row = "";
            foreach (string word in part.Split(' '))
            {
                if (row.Length > 0 && row.Length + 1 + word.Length > wide) { Row(all, row, ref lines, ref longest); row = word; }
                else row = row.Length > 0 ? row + " " + word : word;
            }
            Row(all, row, ref lines, ref longest);
        }
        return all.ToString();
    }

    static void Row(System.Text.StringBuilder all, string row, ref int lines, ref int longest)
    {
        if (lines > 0) all.Append('\n');
        all.Append(row);
        lines++;
        if (row.Length > longest) longest = row.Length;
    }
}
