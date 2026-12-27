using System;

namespace DesktopCat;

/// <summary>Skeleton parameters. The cat faces right, the origin is on the ground between
/// the paws, Y points down (so everything above the ground is negative).</summary>
public enum P
{
    HipX, HipY, HipR, ChestX, ChestY, ChestR, HeadX, HeadY, HeadTilt,
    FrontNearX, FrontNearY, FrontFarX, FrontFarY,
    BackNearX, BackNearY, BackFarX, BackFarY,
    TailAngle, TailCurl, TailSway,   // degrees: 180 = straight back, 90 = up
    Eye, Ear, Smile, Rot,            // Eye: 0 closed..1 open; Ear: 0 up..1 flattened
    Drop, Roll,                      // Drop: how far the tail may hang below the ground; Roll: 1 = on its back
    Count
}

public sealed class Pose
{
    public readonly double[] V = new double[(int)P.Count];

    public double this[P p]
    {
        get => V[(int)p];
        set => V[(int)p] = value;
    }

    public Pose Clone()
    {
        var c = new Pose();
        Array.Copy(V, c.V, V.Length);
        return c;
    }

    public void MoveTowards(Pose target, double k)
    {
        for (int i = 0; i < V.Length; i++) V[i] += (target.V[i] - V[i]) * k;
    }

    static Pose Make((double x, double y, double r) hip, (double x, double y, double r) chest,
        (double x, double y, double tilt) head,
        (double x, double y) fn, (double x, double y) ff, (double x, double y) bn, (double x, double y) bf,
        (double angle, double curl, double sway) tail,
        double eye = 1, double ear = 0, double smile = 0, double rot = 0,
        double drop = 0, double roll = 0)
    {
        var p = new Pose();
        double[] v =
        {
            hip.x, hip.y, hip.r, chest.x, chest.y, chest.r, head.x, head.y, head.tilt,
            fn.x, fn.y, ff.x, ff.y, bn.x, bn.y, bf.x, bf.y,
            tail.angle, tail.curl, tail.sway, eye, ear, smile, rot, drop, roll
        };
        Array.Copy(v, p.V, v.Length);
        return p;
    }

    public static readonly Pose Stand = Make((-25, -36, 16), (20, -37, 15.5), (38, -61, 0),
        (20, 0), (28, 0), (-29, 0), (-20, 0), (150, -7, 9));
    public static readonly Pose Run = Make((-27, -35, 15.5), (23, -34, 15), (45, -52, 4),
        (22, 0), (28, 0), (-29, 0), (-22, 0), (165, 2, 8), ear: 0.35);
    public static readonly Pose Sit = Make((-13, -20, 19.5), (7, -40, 15.5), (13, -69, 0),
        (14, 0), (21, 0), (3, 0), (9, 0), (205, -8, 6));
    public static readonly Pose Groom = Make((-13, -20, 19.5), (8, -39, 15.5), (17, -62, 14),
        (28, -50), (20, 0), (3, 0), (9, 0), (205, -8, 6), eye: 0.15, smile: 1);
    public static readonly Pose Sleep = Make((-15, -17, 18), (12, -15, 15.5), (27, -15, 10),
        (33, -1), (26, -1), (-2, 0), (4, 0), (235, 22, 1), eye: 0, ear: 0.15);
    public static readonly Pose Stretch = Make((-25, -40, 16), (20, -17, 14.5), (38, -29, -14),
        (47, 0), (52, 0), (-29, 0), (-21, 0), (115, -6, 8), eye: 0, ear: 0.4, smile: 1);
    public static readonly Pose Stalk = Make((-27, -28, 16), (20, -21, 14.5), (42, -28, 0),
        (26, 0), (34, 0), (-26, 0), (-17, 0), (180, -2, 10), ear: 0.2);
    public static readonly Pose Crouch = Make((-23, -24, 17.5), (17, -28, 15), (32, -52, -10),
        (22, 0), (30, 0), (-25, 0), (-15, 0), (185, -4, 12), ear: 0.1);
    public static readonly Pose Eat = Make((-28, -35, 16), (14, -29, 15), (33, -31, 22),
        (12, 0), (20, 0), (-32, 0), (-23, 0), (175, -5, 6), eye: 0.1, ear: 0.15, smile: 1);
    public static readonly Pose Kick = Make((-24, -26, 17), (14, -31, 15), (27, -53, 6),
        (34, -14), (24, 0), (-28, 0), (-18, 0), (165, -6, 16), ear: 0.1);
    public static readonly Pose Scratch = Make((-25, -40, 16), (17, -21, 14.5), (32, -38, -8),
        (41, 0), (47, 0), (-29, 0), (-21, 0), (125, -7, 10), eye: 0.6, ear: 0.25);
    public static readonly Pose Lounge = Make((-15, -15, 17), (13, -14, 15), (31, -25, 5),
        (21, 15), (31, -1), (-4, 0), (2, 0), (212, 7, 7), eye: 0.55, ear: 0.05, drop: 45);
    public static readonly Pose Belly = Make((-17, -16, 17), (11, -15, 15), (34, -16, 100),
        (13, -39), (22, -36), (-21, -42), (-11, -40), (188, -2, 9), eye: 0.8, ear: 0.2, smile: 1, roll: 1);
    public static readonly Pose Spin = Make((-18, -33, 16), (15, -31, 15), (25, -45, 18),
        (15, 0), (22, 0), (-22, 0), (-15, 0), (125, -15, 14), ear: 0.35);
    public static readonly Pose BoxSit = Make((-11, -22, 16), (4, -34, 15), (8, -55, 0),
        (12, -4), (17, -4), (0, -4), (6, -4), (100, -9, 12));
    public static readonly Pose BoxNap = Make((-13, -22, 16), (6, -26, 15), (14, -36, 12),
        (12, -4), (17, -4), (0, -4), (6, -4), (200, 12, 1), eye: 0, ear: 0.15);
    public static readonly Pose Leap = Make((-26, -36, 15.5), (22, -42, 15), (43, -57, 0),
        (47, -38), (52, -46), (-52, -14), (-46, -8), (170, 4, 4), ear: 0.4);
    public static readonly Pose Swat = Make((-9, -26, 16), (3, -55, 14.5), (6, -79, -12),
        (30, -84), (20, -62), (-16, 0), (-5, -5), (215, 6, 12), ear: 0.25);
    public static readonly Pose Fall = Make((-25, -40, 15.5), (20, -36, 15), (37, -54, 0),
        (34, -4), (40, -10), (-36, -4), (-28, -8), (110, -5, 14), ear: 0.6);
    public static readonly Pose Land = Make((-25, -23, 17), (20, -20, 16), (38, -37, 0),
        (26, 0), (34, 0), (-32, 0), (-22, 0), (140, -6, 6), ear: 0.4);
    public static readonly Pose Bat = Make((-14, -20, 19.5), (7, -42, 15.5), (15, -70, 0),
        (32, -46), (21, 0), (3, 0), (9, 0), (190, -6, 18));
    public static readonly Pose Petted = Make((-13, -20, 19.5), (8, -42, 16), (16, -73, -6),
        (15, 0), (22, 0), (3, 0), (9, 0), (150, -9, 10), eye: 0, smile: 1);
    public static readonly Pose Rub = Make((-25, -36, 16), (20, -38, 15.5), (39, -60, 14),
        (20, 0), (28, 0), (-29, 0), (-20, 0), (100, -12, 10), eye: 0, ear: 0.2, smile: 1);
    public static readonly Pose Cuddle = Make((-13, -20, 19.5), (9, -40, 15.5), (21, -66, 8),
        (15, 0), (22, 0), (3, 0), (9, 0), (150, -9, 9), eye: 0, ear: 0.15, smile: 1);
    public static readonly Pose Lick = Make((-13, -21, 19.5), (10, -43, 15.5), (22, -76, 14),
        (16, 0), (23, 0), (3, 0), (9, 0), (195, -8, 7), eye: 0.15, smile: 1);
    public static readonly Pose Spar = Make((-14, -21, 19), (5, -45, 15), (12, -73, -4),
        (36, -52), (21, 0), (3, 0), (9, 0), (190, -6, 24), ear: 0.45);
    public static readonly Pose Dangle = Make((-3, -27, 17), (0, -57, 14.5), (8, -80, 0),
        (14, -38), (19, -42), (6, -5), (13, -8), (235, 9, 9), ear: 0.45);
}
