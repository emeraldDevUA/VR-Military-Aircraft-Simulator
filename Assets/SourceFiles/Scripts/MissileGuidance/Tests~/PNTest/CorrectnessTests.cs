using System;
using UnityEngine;

static class CorrectnessTests
{
    const float N = 4f;
    const float MaxAcceleration = 40f;
    const float HitRadius = 0.2f;
    const float Tolerance = 1e-4f;
    const int RandomCases = 10000;

    static readonly ProportionalNavigation Pn = new ProportionalNavigation(N, MaxAcceleration, HitRadius);
    static readonly ProportionalNavigation PurePn = new ProportionalNavigation(N, MaxAcceleration, HitRadius, 180f);

    public static void Run()
    {
        Console.WriteLine("Proportional navigation: correctness");
        Constructor();
        Hit();
        NotClosing();
        ConstantBearing();
        MatchesFormulas();
        TowardsTargetDrift();
        Clamp();
        FrameInvariance();
        RandomInputs();
        SideTargetPursuit();
        SideTargetIsHit();
    }

    static void Constructor()
    {
        bool Throws(Action a)
        {
            try { a(); return false; }
            catch (ArgumentException) { return true; }
        }

        bool rejects = true;
        foreach (float bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            rejects &= Throws(() => new ProportionalNavigation(bad, MaxAcceleration, HitRadius));
            rejects &= Throws(() => new ProportionalNavigation(N, bad, HitRadius));
            rejects &= Throws(() => new ProportionalNavigation(N, MaxAcceleration, bad));
            rejects &= Throws(() => new ProportionalNavigation(N, MaxAcceleration, HitRadius, bad));
        }

        T.Check("bad parameters -> exception", rejects);
    }

    static void Hit()
    {
        Vector3 m = new Vector3(10, 5, -3);
        var inside = Pn.Compute(m, new Vector3(0, 0, 30), m + new Vector3(0.1f, 0.05f, 0f), new Vector3(5, 0, 0));
        T.Check("inside hit radius -> Hit, zero acceleration",
            inside.Status == PNStatus.Hit && inside.Acceleration.magnitude == 0f, $"range {inside.Range:F3}");

        var same = Pn.Compute(m, new Vector3(1, 2, 3), m, new Vector3(4, 5, 6));
        T.Check("same position -> Hit, no NaN", same.Status == PNStatus.Hit && Finite(same));

        var edge = Pn.Compute(Vector3.zero, new Vector3(0, 0, 10), new Vector3(0, 0, 0.25f), Vector3.zero);
        T.Check("outside hit radius -> not Hit", edge.Status != PNStatus.Hit, $"range {edge.Range:F3}, status {edge.Status}");
    }

    static void NotClosing()
    {
        var away = Pn.Compute(Vector3.zero, new Vector3(0, 0, -10), new Vector3(0, 0, 50), new Vector3(3, 0, 0));
        T.Check("moving apart -> NotClosing, zero acceleration",
            away.Status == PNStatus.NotClosing && away.Acceleration.magnitude == 0f && away.ClosingSpeed < 0f,
            $"Vc {away.ClosingSpeed:F2}");

        var sideways = Pn.Compute(Vector3.zero, Vector3.zero, new Vector3(0, 0, 50), new Vector3(10, 0, 0));
        T.Check("Vc = 0 -> NotClosing, zero acceleration",
            sideways.Status == PNStatus.NotClosing && sideways.Acceleration.magnitude == 0f && sideways.LosRate > 0f,
            $"Vc {sideways.ClosingSpeed:F2}, LOS rate {sideways.LosRate:F3}");
    }

    static void ConstantBearing()
    {
        Vector3 los = new Vector3(30, 10, 80);
        var c = Pn.Compute(Vector3.zero, los * 0.4f, los, los * 0.1f);
        T.Check("LOS not rotating -> zero acceleration",
            c.Status == PNStatus.Guiding && c.LosRate < 1e-6f && c.Acceleration.magnitude < 1e-4f,
            $"LOS rate {c.LosRate:E1}, |a| {c.Acceleration.magnitude:E1}");
    }

    static void MatchesFormulas()
    {
        var rng = new System.Random(1);
        double worst = 0;
        int count = 0;
        var pn = new ProportionalNavigation(N, 1e9f, HitRadius, 180f);
        for (int i = 0; i < RandomCases; i++)
        {
            var (mp, mv, tp, tv) = RandomInput(rng);
            var c = pn.Compute(mp, mv, tp, tv);
            if (c.Status == PNStatus.Hit) continue;

            Reference(mp, mv, tp, tv, out double range, out double vc, out double losRate, out double[] a);
            worst = Math.Max(worst, Rel(c.Range, range));
            worst = Math.Max(worst, Math.Abs(c.ClosingSpeed - vc) / Math.Max(1, Math.Abs(vc)));
            worst = Math.Max(worst, Math.Abs(c.LosRate - losRate) / Math.Max(1e-3, losRate));
            if (c.Status == PNStatus.Guiding)
                worst = Math.Max(worst, Diff(c.Acceleration, a) / Math.Max(1, Length(a)));
            count++;
        }
        T.Check("Range, Vc, LOS rate, acceleration match formulas", worst < Tolerance,
            $"{count} cases, max relative error {worst:E1}");
    }

    static void TowardsTargetDrift()
    {
        var right = Pn.Compute(Vector3.zero, new Vector3(0, 0, 5), new Vector3(0, 0, 10), new Vector3(1, 0, 0));
        var up = Pn.Compute(Vector3.zero, new Vector3(0, 0, 5), new Vector3(0, 0, 10), new Vector3(0, 1, 0));
        T.Check("target drifts +X -> acceleration +X", right.Acceleration.x > 0f && Math.Abs(right.Acceleration.y) < 1e-6f,
            $"a {right.Acceleration}");
        T.Check("target drifts +Y -> acceleration +Y", up.Acceleration.y > 0f && Math.Abs(up.Acceleration.x) < 1e-6f,
            $"a {up.Acceleration}");
    }

    static void Clamp()
    {
        Vector3 mp = Vector3.zero, mv = new Vector3(0, 0, 100), tp = new Vector3(0, 0, 20), tv = new Vector3(40, 0, 0);
        var free = new ProportionalNavigation(N, 1e9f, HitRadius).Compute(mp, mv, tp, tv);
        var limited = Pn.Compute(mp, mv, tp, tv);
        float cos = Vector3.Dot(free.Acceleration.normalized, limited.Acceleration.normalized);
        T.Check("large command clamped to MaxAcceleration, direction kept",
            free.Acceleration.magnitude > MaxAcceleration
            && Math.Abs(limited.Acceleration.magnitude - MaxAcceleration) < 1e-3f && cos > 1f - 1e-6f,
            $"|a| {free.Acceleration.magnitude:F1} -> {limited.Acceleration.magnitude:F1}");

        var small = Pn.Compute(Vector3.zero, new Vector3(0, 0, 10), new Vector3(0, 0, 100), new Vector3(1, 0, 0));
        var smallFree = new ProportionalNavigation(N, 1e9f, HitRadius)
            .Compute(Vector3.zero, new Vector3(0, 0, 10), new Vector3(0, 0, 100), new Vector3(1, 0, 0));
        T.Check("small command not changed by clamp",
            small.Acceleration.magnitude < MaxAcceleration && (small.Acceleration - smallFree.Acceleration).magnitude == 0f,
            $"|a| {small.Acceleration.magnitude:F3}");
    }

    static void FrameInvariance()
    {
        var rng = new System.Random(3);
        double worst = 0;
        for (int i = 0; i < RandomCases; i++)
        {
            var (mp, mv, tp, tv) = RandomInput(rng);
            Vector3 shift = RandomVector(rng, 100f), drift = RandomVector(rng, 20f);
            var a = PurePn.Compute(mp, mv, tp, tv);
            var b = PurePn.Compute(mp + shift, mv + drift, tp + shift, tv + drift);
            if (a.Status != b.Status) { worst = double.PositiveInfinity; break; }
            worst = Math.Max(worst, (a.Acceleration - b.Acceleration).magnitude / Math.Max(1f, a.Acceleration.magnitude));
        }
        T.Check("same shift of both positions and velocities -> same result", worst < 1e-3,
            $"max relative difference {worst:E1}");
    }

    static void RandomInputs()
    {
        var rng = new System.Random(4);
        bool ok = true;
        int guiding = 0, notClosing = 0, hit = 0;
        for (int i = 0; i < RandomCases * 10; i++)
        {
            var (mp, mv, tp, tv) = RandomInput(rng);
            if (i % 50 == 0) tp = mp + RandomVector(rng, 0.3f);
            var c = Pn.Compute(mp, mv, tp, tv);
            ok &= Finite(c) && c.Acceleration.magnitude <= MaxAcceleration * (1f + 1e-6f) && c.Range >= 0f && c.LosRate >= 0f;
            if (c.Status == PNStatus.Guiding) guiding++;
            else if (c.Status == PNStatus.NotClosing) notClosing++;
            else hit++;
        }
        T.Check("random inputs: no NaN/Inf, |a| <= MaxAcceleration", ok,
            $"Guiding {guiding}, NotClosing {notClosing}, Hit {hit}");
    }

    static void SideTargetPursuit()
    {
        Vector3 v = new Vector3(0, 0, 5);
        var side = Pn.Compute(Vector3.zero, v, new Vector3(6, 0, 1), Vector3.zero);
        T.Check("side target (80°) -> Guiding, |a| = MaxAcceleration towards target, a ⟂ v",
            side.Status == PNStatus.Guiding && Math.Abs(side.Acceleration.magnitude - MaxAcceleration) < 1e-3f
            && side.Acceleration.x > 0f && Math.Abs(Vector3.Dot(side.Acceleration.normalized, v.normalized)) < 1e-5f,
            $"a {side.Acceleration}");

        Vector3 tp = new Vector3(5, 0, 10);
        var small = Pn.Compute(Vector3.zero, v, tp, Vector3.zero);
        var pure = PurePn.Compute(Vector3.zero, v, tp, Vector3.zero);
        T.Check("small angle (27°) -> pure PN law unchanged", (small.Acceleration - pure.Acceleration).magnitude == 0f,
            $"a {small.Acceleration}");

        Vector3 rest = Vector3.zero, tp2 = new Vector3(0, 0, 10), tv2 = new Vector3(2, 0, -5);
        var still = Pn.Compute(Vector3.zero, rest, tp2, tv2);
        var stillPure = PurePn.Compute(Vector3.zero, rest, tp2, tv2);
        T.Check("missile at rest -> no pursuit, pure PN law", still.Status == PNStatus.Guiding
            && (still.Acceleration - stillPure.Acceleration).magnitude == 0f, $"a {still.Acceleration}");
    }

    static void SideTargetIsHit()
    {
        var pn = new ProportionalNavigation(N, MaxAcceleration, HitRadius);
        var pure = new ProportionalNavigation(N, MaxAcceleration, HitRadius, 180f);
        int hits = 0, pureHits = 0, total = 0;
        string missed = "";
        for (int deg = 0; deg <= 85; deg += 5)
        {
            double rad = deg * Math.PI / 180;
            Vector3 tp = new Vector3((float)(6 * Math.Sin(rad)), 0, (float)(6 * Math.Cos(rad)));
            total++;
            if (Flies(pn, tp)) hits++; else missed += $" {deg}°";
            if (Flies(pure, tp)) pureHits++;
        }
        T.Check("target at 0..85° from course is hit", hits == total,
            $"hit {hits}/{total} (pure PN {pureHits}/{total}){(missed == "" ? "" : ", missed:" + missed)}");
    }

    static bool Flies(ProportionalNavigation pn, Vector3 tp)
    {
        Vector3 p = Vector3.zero, v = new Vector3(0, 0, 5);
        const float dt = 0.02f;
        for (int i = 0; i < 300; i++)
        {
            var c = pn.Compute(p, v, tp, Vector3.zero);
            if (c.Status == PNStatus.Hit) return true;
            if (c.Status == PNStatus.NotClosing) return false;
            v = v + c.Acceleration * dt;
            Vector3 r = tp - p;
            float t = Math.Clamp(Vector3.Dot(r, v) / v.sqrMagnitude, 0f, dt);
            if ((r - v * t).magnitude < pn.HitRadius) return true;
            p = p + v * dt;
        }
        return false;
    }

    static void Reference(Vector3 mp, Vector3 mv, Vector3 tp, Vector3 tv,
        out double range, out double vc, out double losRate, out double[] a)
    {
        double[] r = { tp.x - mp.x, tp.y - mp.y, tp.z - mp.z };
        double[] v = { tv.x - mv.x, tv.y - mv.y, tv.z - mv.z };
        range = Math.Sqrt(r[0] * r[0] + r[1] * r[1] + r[2] * r[2]);
        double along = (r[0] * v[0] + r[1] * v[1] + r[2] * v[2]) / range;
        vc = -along;
        double[] vPerp = new double[3];
        for (int k = 0; k < 3; k++) vPerp[k] = v[k] - along * r[k] / range;
        losRate = Math.Sqrt(vPerp[0] * vPerp[0] + vPerp[1] * vPerp[1] + vPerp[2] * vPerp[2]) / range;
        a = new double[3];
        for (int k = 0; k < 3; k++) a[k] = N * vc * vPerp[k] / range;
    }

    static (Vector3, Vector3, Vector3, Vector3) RandomInput(System.Random rng) =>
        (RandomVector(rng, 100f), RandomVector(rng, 50f), RandomVector(rng, 100f), RandomVector(rng, 50f));

    static Vector3 RandomVector(System.Random rng, float scale) => new Vector3(
        (float)(rng.NextDouble() * 2 - 1) * scale,
        (float)(rng.NextDouble() * 2 - 1) * scale,
        (float)(rng.NextDouble() * 2 - 1) * scale);

    static double Rel(double actual, double expected) => Math.Abs(actual - expected) / Math.Max(1, Math.Abs(expected));

    static double Diff(Vector3 a, double[] b) =>
        Math.Sqrt((a.x - b[0]) * (a.x - b[0]) + (a.y - b[1]) * (a.y - b[1]) + (a.z - b[2]) * (a.z - b[2]));

    static double Length(double[] a) => Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);

    static bool Finite(PNCommand c) =>
        float.IsFinite(c.Acceleration.x) && float.IsFinite(c.Acceleration.y) && float.IsFinite(c.Acceleration.z)
        && float.IsFinite(c.Range) && float.IsFinite(c.ClosingSpeed) && float.IsFinite(c.LosRate);
}
