using System;

// Turns the iPhone's own sensor numbers into Unity's directions. No Unity code in here, so it can be tested anywhere.
// Rotations are x, y, z, w.
public static class HeadMath
{
    static readonly double H = Math.Sqrt(0.5);

    // The motion sensor's frame has z pointing up. The camera frame has x along the long side of the phone,
    // from the front camera to the bottom. The app is held sideways that way, so that's "right" on the screen.
    public static double[] FromMotion(double[] q)
    {
        double[] right = Multiply(Multiply(new[] { -H, 0, 0, H }, q), new[] { 0, 0, -H, H });
        return FromARKit(right);
    }

    // ARKit is right-handed and Unity is left-handed, so front and back swap.
    public static double[] FromARKit(double[] q) { return new[] { -q[0], -q[1], q[2], q[3] }; }

    // Checks the sensor's rotation against gravity, in case it's the other way round from what I expect.
    public static double[] MatchGravity(double[] q, double[] gravity)
    {
        double[] back = Inverse(q);
        return Down(q, gravity) >= Down(back, gravity) ? q : back;
    }

    // 1 = this rotation puts gravity straight down.
    static double Down(double[] q, double[] gravity) { return -Rotate(q, gravity)[2]; }

    // Carries a rotation forward in time. spin is around the phone's own axes, in radians per second.
    public static double[] Ahead(double[] q, double[] spin, double seconds)
    {
        double x = spin[0] * seconds, y = spin[1] * seconds, z = spin[2] * seconds;
        double angle = Math.Sqrt(x * x + y * y + z * z);
        if (angle < 1e-9) return q;
        double s = Math.Sin(angle / 2) / angle;
        return Multiply(q, new[] { x * s, y * s, z * s, Math.Cos(angle / 2) });
    }

    // How far this Unity rotation turns around straight up, in radians, ignoring any tilt.
    public static double YawOf(double[] q) { return 2 * Math.Atan2(q[1], q[3]); }

    public static double[] Yaw(double a) { return new[] { 0, Math.Sin(a / 2), 0, Math.Cos(a / 2) }; }

    // Which way a rotation is facing on a compass, in radians.
    public static double Facing(double[] q)
    {
        double[] f = Rotate(q, new double[] { 0, 0, 1 });
        if (f[0] * f[0] + f[2] * f[2] < 0.03) // looking nearly straight up or down, so use the top of the head
        {
            double[] up = Rotate(q, new double[] { 0, 1, 0 });
            double way = f[1] > 0 ? -1 : 1;
            return Math.Atan2(up[0] * way, up[2] * way);
        }
        return Math.Atan2(f[0], f[2]);
    }

    public static double Wrap(double a)
    {
        while (a > Math.PI) a -= 2 * Math.PI;
        while (a < -Math.PI) a += 2 * Math.PI;
        return a;
    }

    public static double[] Multiply(double[] a, double[] b)
    {
        return new[]
        {
            a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
            a[3] * b[1] + a[1] * b[3] + a[2] * b[0] - a[0] * b[2],
            a[3] * b[2] + a[2] * b[3] + a[0] * b[1] - a[1] * b[0],
            a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]
        };
    }

    public static double[] Inverse(double[] q) { return new[] { -q[0], -q[1], -q[2], q[3] }; }

    public static double[] Rotate(double[] q, double[] v)
    {
        double[] r = Multiply(Multiply(q, new[] { v[0], v[1], v[2], 0 }), Inverse(q));
        return new[] { r[0], r[1], r[2] };
    }
}
