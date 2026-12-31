using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

// How the Mac and the phone talk. The SAME file is in both projects, so change both together.
// Mac to phone: how each agent is standing, the markers, and the words to show.
// Phone to Mac: where your head is and which buttons are down.
// Both sides need the same secret code, so nobody else on the Wi-Fi can join.
// No Unity code in here, so it can be tested without Unity.

public class BodySetup { public string who = ""; public string[] bones = new string[0]; public int shapes; }

public class BodyFrame
{
    public string who = "";
    public float[] root = new float[7];           // place x y z, rotation x y z w
    public float[] scale = { 1, 1, 1 };
    public float[] bones = new float[0];          // for each bone: place x y z, rotation x y z w
    public byte[] shapes = new byte[0];           // face shapes, 0 to 100
}

public class RoomFrame
{
    public double time;                           // the Mac's clock, in seconds
    public List<BodyFrame> bodies = new List<BodyFrame>();
    public bool hasPhone;                         // the small phone the Scout holds up
    public float[] phone = new float[7];
    public float[] line = new float[0];           // the lines that show what a picture covers: x y z for each corner
    public byte[] lineColor = { 255, 255, 255 };
}

public class RoomMarker { public int id; public string name = ""; public float x, y, z; public byte r, g, b; public bool asked; }

public class RoomScene
{
    public List<RoomMarker> markers = new List<RoomMarker>();
    public string status = "", question = "", subtitle = "", chat = "", big = "";
    public int swings, swingsNeeded;              // how far along your nod or shake is
    public bool listening;
    public byte[] bigColor = { 255, 255, 255 };
    public string[] thinking = { "", "", "" };    // Advisor, Scout, Skeptic
}

public class HeadReport
{
    public const int X = 1, A = 2, B = 4, RB = 8;
    public float[] head = { 0, 0, 0, 0, 0, 0, 1 };
    public int buttons;
}

public static class RoomWire
{
    public const int Port = 8091;
    public const byte Setup = 1, Frame = 2, Scene = 3, Report = 10;
    public static readonly string[] Names = { "Advisor", "Scout", "Skeptic" };
    const int Biggest = 1 << 20;

    // ---------------- turning things into bytes and back ----------------

    static byte[] Pack(Action<BinaryWriter> fill)
    {
        var m = new MemoryStream();
        var w = new BinaryWriter(m, Encoding.UTF8);
        fill(w);
        w.Flush();
        return m.ToArray();
    }

    static T Open<T>(byte[] b, Func<BinaryReader, T> read) { return read(new BinaryReader(new MemoryStream(b), Encoding.UTF8)); }

    static void Put(BinaryWriter w, float[] f) { w.Write(f.Length); foreach (float x in f) w.Write(x); }
    static void Put(BinaryWriter w, byte[] b) { w.Write(b.Length); w.Write(b); }
    static int Count(BinaryReader r) { int n = r.ReadInt32(); if (n < 0 || n > 100000) throw new IOException("bad size"); return n; }
    static float[] Floats(BinaryReader r) { var f = new float[Count(r)]; for (int i = 0; i < f.Length; i++) f[i] = r.ReadSingle(); return f; }
    static float[] Seven(BinaryReader r) { float[] f = Floats(r); if (f.Length != 7) throw new IOException("bad place"); return f; }
    static byte[] Bytes(BinaryReader r) { int n = Count(r); byte[] b = r.ReadBytes(n); if (b.Length != n) throw new IOException("cut off"); return b; }

    public static byte[] Write(List<BodySetup> all)
    {
        return Pack(w =>
        {
            w.Write(all.Count);
            foreach (BodySetup s in all) { w.Write(s.who); w.Write(s.shapes); w.Write(s.bones.Length); foreach (string n in s.bones) w.Write(n); }
        });
    }

    public static List<BodySetup> ReadSetup(byte[] b)
    {
        return Open(b, r =>
        {
            var all = new List<BodySetup>();
            int n = Count(r);
            for (int i = 0; i < n; i++)
            {
                var s = new BodySetup { who = r.ReadString(), shapes = r.ReadInt32() };
                s.bones = new string[Count(r)];
                for (int k = 0; k < s.bones.Length; k++) s.bones[k] = r.ReadString();
                all.Add(s);
            }
            return all;
        });
    }

    public static byte[] Write(RoomFrame f)
    {
        return Pack(w =>
        {
            w.Write(f.time);
            w.Write(f.bodies.Count);
            foreach (BodyFrame b in f.bodies) { w.Write(b.who); Put(w, b.root); Put(w, b.scale); Put(w, b.bones); Put(w, b.shapes); }
            w.Write(f.hasPhone);
            Put(w, f.phone);
            Put(w, f.line);
            Put(w, f.lineColor);
        });
    }

    public static RoomFrame ReadFrame(byte[] b)
    {
        return Open(b, r =>
        {
            var f = new RoomFrame { time = r.ReadDouble() };
            int n = Count(r);
            for (int i = 0; i < n; i++)
                f.bodies.Add(new BodyFrame { who = r.ReadString(), root = Seven(r), scale = Floats(r), bones = Floats(r), shapes = Bytes(r) });
            f.hasPhone = r.ReadBoolean();
            f.phone = Seven(r);
            f.line = Floats(r);
            f.lineColor = Bytes(r);
            return f;
        });
    }

    public static byte[] Write(RoomScene s)
    {
        return Pack(w =>
        {
            w.Write(s.markers.Count);
            foreach (RoomMarker m in s.markers)
            {
                w.Write(m.id); w.Write(m.name); w.Write(m.x); w.Write(m.y); w.Write(m.z);
                w.Write(m.r); w.Write(m.g); w.Write(m.b); w.Write(m.asked);
            }
            w.Write(s.status); w.Write(s.question); w.Write(s.subtitle); w.Write(s.chat); w.Write(s.big);
            w.Write(s.swings); w.Write(s.swingsNeeded); w.Write(s.listening);
            Put(w, s.bigColor);
            foreach (string t in s.thinking) w.Write(t);
        });
    }

    public static RoomScene ReadScene(byte[] b)
    {
        return Open(b, r =>
        {
            var s = new RoomScene();
            int n = Count(r);
            for (int i = 0; i < n; i++)
                s.markers.Add(new RoomMarker
                {
                    id = r.ReadInt32(), name = r.ReadString(), x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle(),
                    r = r.ReadByte(), g = r.ReadByte(), b = r.ReadByte(), asked = r.ReadBoolean()
                });
            s.status = r.ReadString(); s.question = r.ReadString(); s.subtitle = r.ReadString(); s.chat = r.ReadString(); s.big = r.ReadString();
            s.swings = r.ReadInt32(); s.swingsNeeded = r.ReadInt32(); s.listening = r.ReadBoolean();
            s.bigColor = Bytes(r);
            for (int i = 0; i < 3; i++) s.thinking[i] = r.ReadString();
            return s;
        });
    }

    public static byte[] Write(HeadReport h) { return Pack(w => { Put(w, h.head); w.Write(h.buttons); }); }
    public static HeadReport ReadReport(byte[] b) { return Open(b, r => new HeadReport { head = Seven(r), buttons = r.ReadInt32() }); }

    // ---------------- sending and receiving ----------------

    public static void SendMessage(Stream s, byte kind, byte[] body)
    {
        var all = new byte[5 + body.Length];
        Buffer.BlockCopy(BitConverter.GetBytes(body.Length), 0, all, 0, 4);
        all[4] = kind;
        Buffer.BlockCopy(body, 0, all, 5, body.Length);
        s.Write(all, 0, all.Length);
    }

    public static byte[] ReadMessage(Stream s, out byte kind)
    {
        byte[] head = Exactly(s, 5);
        int size = BitConverter.ToInt32(head, 0);
        if (size < 0 || size > Biggest) throw new IOException("bad message");
        kind = head[4];
        return Exactly(s, size);
    }

    public static byte[] Exactly(Stream s, int count)
    {
        var b = new byte[count];
        int have = 0;
        while (have < count)
        {
            int got = s.Read(b, have, count - have);
            if (got <= 0) throw new IOException("the other side left");
            have += got;
        }
        return b;
    }

    public static bool SameCode(byte[] a, byte[] b)
    {
        int off = a.Length ^ b.Length;
        for (int i = 0; i < a.Length && i < b.Length; i++) off |= a[i] ^ b[i];
        return off == 0;
    }
}

// One side of the connection. It always sends the newest picture of things and never lets old ones pile up.
public class RoomPipe
{
    readonly object gate = new object();
    readonly Queue<KeyValuePair<byte, byte[]>> mustSend = new Queue<KeyValuePair<byte, byte[]>>();
    byte newestKind;
    byte[] newest;
    TcpClient link;
    public bool Connected { get { lock (gate) return link != null; } }

    // For things that must all arrive, in order.
    public void Send(byte kind, byte[] body)
    {
        lock (gate) { if (link == null) return; if (mustSend.Count < 200) mustSend.Enqueue(new KeyValuePair<byte, byte[]>(kind, body)); Monitor.PulseAll(gate); }
    }

    // For things where only the newest one matters.
    public void SendNewest(byte kind, byte[] body)
    {
        lock (gate) { if (link == null) return; newestKind = kind; newest = body; Monitor.PulseAll(gate); }
    }

    public void Close()
    {
        lock (gate) { try { link?.Close(); } catch { } link = null; mustSend.Clear(); newest = null; Monitor.PulseAll(gate); }
    }

    // Runs until the other side leaves.
    public void Run(TcpClient c, Action joined, Action<byte, byte[]> heard)
    {
        lock (gate) { try { link?.Close(); } catch { } link = c; mustSend.Clear(); newest = null; Monitor.PulseAll(gate); }
        NetworkStream s = c.GetStream();
        new Thread(() => SendLoop(c, s)) { IsBackground = true, Name = "Room sender" }.Start();
        try
        {
            joined?.Invoke();
            while (true) { byte[] body = RoomWire.ReadMessage(s, out byte kind); heard(kind, body); }
        }
        catch { }
        try { c.Close(); } catch { }
        lock (gate) { if (link == c) { link = null; mustSend.Clear(); newest = null; } Monitor.PulseAll(gate); }
    }

    void SendLoop(TcpClient c, NetworkStream s)
    {
        try
        {
            while (true)
            {
                byte kind; byte[] body;
                lock (gate)
                {
                    while (link == c && mustSend.Count == 0 && newest == null) Monitor.Wait(gate, 1000);
                    if (link != c) return;
                    if (mustSend.Count > 0) { var m = mustSend.Dequeue(); kind = m.Key; body = m.Value; }
                    else { kind = newestKind; body = newest; newest = null; }
                }
                RoomWire.SendMessage(s, kind, body);
            }
        }
        catch { try { c.Close(); } catch { } }
    }
}

// The Mac's side. Waits for the phone.
public class RoomServer
{
    public readonly RoomPipe pipe = new RoomPipe();
    public Action Joined;
    public Action<byte, byte[]> Heard;
    readonly byte[] code;
    readonly int port;
    TcpListener door;
    volatile bool running;
    int wrong;

    public RoomServer(int port, string code) { this.port = port; this.code = Encoding.ASCII.GetBytes(code); }

    public void Start()
    {
        door = new TcpListener(IPAddress.Any, port);
        door.Start();
        running = true;
        new Thread(() =>
        {
            while (running)
            {
                try { TcpClient c = door.AcceptTcpClient(); new Thread(() => Greet(c)) { IsBackground = true, Name = "Room guest" }.Start(); }
                catch { if (running) Thread.Sleep(100); }
            }
        }) { IsBackground = true, Name = "Room door" }.Start();
    }

    void Greet(TcpClient c)
    {
        try
        {
            c.NoDelay = true;
            c.ReceiveTimeout = 3000;      // the phone reports many times a second, so silence means it's gone
            c.SendTimeout = 3000;
            byte[] said = RoomWire.Exactly(c.GetStream(), code.Length);
            if (wrong > 50 || !RoomWire.SameCode(said, code)) { Interlocked.Increment(ref wrong); Thread.Sleep(300); c.Close(); return; }
            c.GetStream().WriteByte((byte)'K');
            pipe.Run(c, Joined, (k, b) => Heard?.Invoke(k, b));
        }
        catch { try { c.Close(); } catch { } }
    }

    public void Stop() { running = false; try { door?.Stop(); } catch { } pipe.Close(); }
}

// The phone's side. Keeps trying until it finds the Mac.
public class RoomClient
{
    public readonly RoomPipe pipe = new RoomPipe();
    public Action<byte, byte[]> Heard;
    public volatile string Trying = "";
    readonly string[] hosts;
    readonly int port;
    readonly byte[] code;
    volatile bool running;

    public RoomClient(string[] hosts, int port, string code) { this.hosts = hosts; this.port = port; this.code = Encoding.ASCII.GetBytes(code); }

    public void Start()
    {
        if (running) return;
        running = true;
        new Thread(Loop) { IsBackground = true, Name = "Find the Mac" }.Start();
    }

    public void Stop() { running = false; pipe.Close(); }

    void Loop()
    {
        int next = 0;
        while (running)
        {
            string host = hosts[next % hosts.Length];
            Trying = host;
            var c = new TcpClient(AddressFamily.InterNetwork);
            try
            {
                IAsyncResult wait = c.BeginConnect(host, port, null, null);
                if (!wait.AsyncWaitHandle.WaitOne(2500)) throw new IOException("no answer");
                c.EndConnect(wait);
                c.NoDelay = true;
                c.ReceiveTimeout = 4000;
                c.SendTimeout = 3000;
                NetworkStream s = c.GetStream();
                s.Write(code, 0, code.Length);
                if (RoomWire.Exactly(s, 1)[0] != 'K') throw new IOException("wrong code");
                pipe.Run(c, null, (k, b) => Heard?.Invoke(k, b));   // stays in here while connected
                next--;                                            // try the same one first next time
            }
            catch { try { c.Close(); } catch { } }
            next++;
            if (next < 0) next = 0;
            if (running) Thread.Sleep(400);
        }
    }
}

// Plays the Mac's updates back smoothly. It stays a little behind on purpose,
// so a short Wi-Fi pause is over before you'd ever see it.
public class Playback
{
    public double Behind = 0.12;                   // seconds
    readonly List<RoomFrame> frames = new List<RoomFrame>();
    readonly Queue<KeyValuePair<double, double>> gaps = new Queue<KeyValuePair<double, double>>();
    readonly object gate = new object();
    double offset;
    bool started;

    public void Add(RoomFrame f, double now)
    {
        lock (gate)
        {
            if (frames.Count > 0 && f.time < frames[frames.Count - 1].time - 1) { frames.Clear(); gaps.Clear(); started = false; } // Play was pressed again
            frames.Add(f);
            if (frames.Count > 120) frames.RemoveAt(0);
            // The fastest arrival lately shows the real difference between the two clocks.
            gaps.Enqueue(new KeyValuePair<double, double>(now, now - f.time));
            while (gaps.Peek().Key < now - 5) gaps.Dequeue();
            double least = double.MaxValue;
            foreach (var g in gaps) if (g.Value < least) least = g.Value;
            offset = started ? offset + (least - offset) * 0.1 : least;
            started = true;
        }
    }

    // The two updates around the moment to show, and how far between them we are.
    public bool At(double now, out RoomFrame a, out RoomFrame b, out float part)
    {
        lock (gate)
        {
            a = b = null; part = 0;
            if (frames.Count == 0) return false;
            double show = now - offset - Behind;
            while (frames.Count > 2 && frames[1].time <= show) frames.RemoveAt(0);
            a = frames[0];
            b = frames.Count > 1 ? frames[1] : a;
            double wide = b.time - a.time;
            part = wide <= 0 ? 1 : (float)Math.Max(0, Math.Min(1, (show - a.time) / wide));
            return true;
        }
    }
}
