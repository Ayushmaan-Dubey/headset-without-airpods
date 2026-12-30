using System;

// Mixes the two sensors into one smooth head position. No Unity code in here, so it can be tested anywhere.
// - Turning comes from the motion sensor, because it's the fastest.
// - Walking comes from the camera. The camera also corrects the motion sensor's slow left-right drift.
public class HeadPose
{
    public double Lead = 0.04;            // seconds between reading the sensors and seeing the picture
    public double[] Turn = { 0, 0, 0, 1 };  // in the room, Unity directions
    public double[] Place = { 0, 0, 0 };    // metres from where you started
    public bool HasTurn, HasPlace;

    double drift;                         // radians to add so the motion sensor agrees with the camera
    bool matched;
    double startFacing;
    double[] startPlace;
    bool restart = true;
    double lastArTime;
    double[] lastAr;
    double[] speed = new double[3];
    double[] smooth;                      // the place we show, before start-over is applied

    // Makes "where I am and where I'm facing now" the starting point.
    public void StartOver() { restart = true; }

    // o = the 32 numbers from PhoneSensors.mm. dt = seconds since the last picture.
    public void Update(double[] o, double dt)
    {
        HasTurn = o[0] > 0;
        if (!HasTurn) return;
        double[] gravity = { o[9], o[10], o[11] };
        double[] raw = { o[2], o[3], o[4], o[5] };
        double[] motion = HeadMath.MatchGravity(raw, gravity);
        bool flipped = !ReferenceEquals(motion, raw);
        double[] spin = { o[6], o[7], o[8] };
        double fast = Math.Sqrt(spin[0] * spin[0] + spin[1] * spin[1] + spin[2] * spin[2]);

        // Guess where the head will be when the picture shows. Hardly any guess while holding still, so it can't shake.
        double trust = Math.Max(0, Math.Min(1, (fast - 0.02) / 0.1));
        double[] turn = HeadMath.FromMotion(HeadMath.Ahead(motion, spin, Math.Min(0.08, Math.Max(0, o[1]) + Lead) * trust));

        bool good = o[12] >= 2;
        bool fresh = o[14] > lastArTime;
        if (good && fresh)
        {
            double[] place = { o[16], o[17], -o[18] };
            if (o[23] > 0)
            {
                double[] then = { o[25], o[26], o[27], o[28] };
                if (flipped) then = HeadMath.Inverse(then);
                double[] cam = HeadMath.FromARKit(new[] { o[19], o[20], o[21], o[22] });
                double off = HeadMath.YawOf(HeadMath.Multiply(cam, HeadMath.Inverse(HeadMath.FromMotion(then))));
                double wrong = HeadMath.Wrap(off - drift);
                // First time, or the camera found its place again somewhere else: jump. Otherwise drift over slowly.
                if (!matched || Math.Abs(wrong) > 0.5) { drift = off; if (!matched) restart = true; matched = true; }
                else if (fast < 1.0) drift += wrong * Math.Min(1, (o[14] - lastArTime) * 0.7);
            }
            double gap = o[14] - lastArTime;
            if (lastAr != null && gap < 0.1)
            {
                double jump = Distance(place, lastAr);
                for (int i = 0; i < 3; i++)
                    speed[i] = jump > 0.25 ? 0 : speed[i] + ((place[i] - lastAr[i]) / gap - speed[i]) * 0.3;
                if (jump > 0.25) smooth = null;   // the camera corrected itself, so go there at once
            }
            else speed = new double[3];
            lastAr = place;
            lastArTime = o[14];
        }

        // If the camera loses track, you stay where you are and can still look around.
        if (lastAr != null)
        {
            bool live = good && o[15] < 0.2;
            double pace = Math.Sqrt(speed[0] * speed[0] + speed[1] * speed[1] + speed[2] * speed[2]);
            double sure = live ? Math.Max(0, Math.Min(1, (pace - 0.06) / 0.14)) : 0;
            double ahead = Math.Min(0.1, Math.Max(0, o[15]) + Lead) * sure;
            var aim = new double[3];
            for (int i = 0; i < 3; i++) aim[i] = lastAr[i] + speed[i] * ahead;
            if (smooth == null) smooth = aim;
            double ease = 1 - Math.Exp(-(8 + 17 * sure) * dt);
            for (int i = 0; i < 3; i++)
            {
                smooth[i] += speed[i] * dt * sure;               // keep walking at your own speed
                smooth[i] += (aim[i] - smooth[i]) * ease;        // then ease out what's left, slowly if standing still
            }
            HasPlace = true;
        }

        double[] world = HeadMath.Multiply(HeadMath.Yaw(drift), turn);
        if (restart)
        {
            startFacing = HeadMath.Facing(world);
            startPlace = smooth == null ? null : (double[])smooth.Clone();
            restart = false;
        }
        if (startPlace == null && smooth != null) startPlace = (double[])smooth.Clone();

        double[] back = HeadMath.Yaw(-startFacing);
        Turn = HeadMath.Multiply(back, world);
        if (smooth != null)
            Place = HeadMath.Rotate(back, new[] { smooth[0] - startPlace[0], smooth[1] - startPlace[1], smooth[2] - startPlace[2] });
    }

    static double Distance(double[] a, double[] b)
    {
        double x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2];
        return Math.Sqrt(x * x + y * y + z * z);
    }
}
