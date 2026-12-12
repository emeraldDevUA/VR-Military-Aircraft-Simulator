using System;
using UnityEngine;

static class CorrectnessTests
{
    const float Inertia = 0.2f;
    const float EMax = 0.2f;
    const float WMax = 5f;
    const float UMax = 3f;
    const float Dt = 0.02f;
    const float N = 4f;
    const float MaxAcceleration = 40f;
    const float HitRadius = 0.2f;
    const float Tau = 0.2f;
    const float AlignRate = 4f;
    const float Tolerance = 1e-4f;
    const int RandomCases = 10000;

    static readonly LQRAttitude Lqr = new LQRAttitude(Inertia, EMax, WMax, UMax);

    public static void Run()
    {
        Console.WriteLine("LQR attitude controller: correctness");
        Constructor();
        GainsSolveRiccati();
        GainsAreOptimal();
        DesiredDirection();
        ErrorAligned();
        ErrorMatchesRotation();
        ErrorAntiparallel();
        TorqueFormula();
        Clamp();
        SmallTurnSettles();
        FullTurnSettles();
        RandomInputs();
        CascadeWithPN();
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
            rejects &= Throws(() => new LQRAttitude(bad, EMax, WMax, UMax));
            rejects &= Throws(() => new LQRAttitude(Inertia, bad, WMax, UMax));
            rejects &= Throws(() => new LQRAttitude(Inertia, EMax, bad, UMax));
            rejects &= Throws(() => new LQRAttitude(Inertia, EMax, WMax, bad));
        }

        var d = new LQRAttitude();
        T.Check("bad parameters -> exception", rejects);
        T.Check("valid parameters are stored",
            d.Inertia == Inertia && d.EMax == EMax && d.WMax == WMax && d.UMax == UMax,
            $"defaults I={d.Inertia}, eMax={d.EMax}, wMax={d.WMax}, uMax={d.UMax}");

        T.Check("default gains: k1 = 15, k2 = sqrt(6.36)",
            Near(d.K1, 15f) && Near(d.K2, (float)Math.Sqrt(6.36)),
            $"k1={d.K1:F4}, k2={d.K2:F4}");
    }

    static void GainsSolveRiccati()
    {
        var rng = new System.Random(1);
        double maxResidual = 0;
        bool positiveDefinite = true;

        for (int i = 0; i < 1000; i++)
        {
            float inertia = Rand(rng, 1e-3f, 1f), eMax = Rand(rng, 0.05f, 1f),
                  wMax = Rand(rng, 0.5f, 20f), uMax = Rand(rng, 0.05f, 5f);
            var lqr = new LQRAttitude(inertia, eMax, wMax, uMax);

            double qE = 1.0 / (eMax * eMax), qW = 1.0 / (wMax * wMax), r = 1.0 / (uMax * uMax);
            double b = 1.0 / inertia;
            double p12 = r * lqr.K1 / b;
            double p22 = r * lqr.K2 / b;
            double p11 = (b * b / r) * p12 * p22;

            double res11 = qE - (b * b / r) * p12 * p12;
            double res22 = 2 * p12 + qW - (b * b / r) * p22 * p22;
            maxResidual = Math.Max(maxResidual, Math.Abs(res11) / qE);
            maxResidual = Math.Max(maxResidual, Math.Abs(res22) / (2 * p12 + qW));

            positiveDefinite &= p11 > 0 && p11 * p22 - p12 * p12 > 0;
        }

        T.Check("k1, k2 solve the Riccati equation", maxResidual < 1e-5, $"1000 cases, max relative residual {maxResidual:E1}");
        T.Check("Riccati solution P is positive definite", positiveDefinite);
    }

    static void GainsAreOptimal()
    {
        double qE = 1.0 / (EMax * EMax), qW = 1.0 / (WMax * WMax), qU = 1.0 / (UMax * UMax);
        double Cost(double k1, double k2)
        {
            double e = 0.1, w = 0, j = 0, dt = 1e-5;
            for (int i = 0; i < 300000; i++)
            {
                double u = k1 * e - k2 * w;
                j += (qE * e * e + qW * w * w + qU * u * u) * dt;
                w += u / Inertia * dt;
                e -= w * dt;
            }
            return j;
        }

        double best = Cost(Lqr.K1, Lqr.K2);
        bool optimal = true;
        string worst = "";
        foreach (var (s1, s2) in new[] { (0.9, 1.0), (1.1, 1.0), (1.0, 0.9), (1.0, 1.1), (0.9, 0.9), (1.1, 1.1), (0.9, 1.1), (1.1, 0.9) })
        {
            double c = Cost(Lqr.K1 * s1, Lqr.K2 * s2);
            if (c <= best) { optimal = false; worst += $" k×({s1},{s2})={c:F5}"; }
        }
        T.Check("LQR gains give minimal cost (vs ±10% gains)", optimal, $"J = {best:F5}{worst}");
    }

    static void DesiredDirection()
    {
        Vector3 d = LQRAttitude.DesiredDirection(new Vector3(0, 0, 10), new Vector3(10, 0, 0), 0.5f, new Vector3(0, 1, 0));
        T.Check("d = normalize(v + a·tau)", NearV(d, new Vector3(5, 0, 10).normalized), $"d {d}");

        Vector3 fallback = LQRAttitude.DesiredDirection(Vector3.zero, Vector3.zero, 0.2f, new Vector3(0, 3, 4));
        T.Check("v + a·tau = 0 -> direction to target", NearV(fallback, new Vector3(0, 0.6f, 0.8f)), $"d {fallback}");

        Vector3 none = LQRAttitude.DesiredDirection(Vector3.zero, Vector3.zero, 0.2f, Vector3.zero);
        T.Check("no velocity and no target -> zero", none.sqrMagnitude == 0f);
    }

    static void ErrorAligned()
    {
        Vector3 f = new Vector3(1, 2, 3).normalized;
        T.Check("forward = desired -> zero error", LQRAttitude.AttitudeError(f, f).sqrMagnitude == 0f);
        T.Check("zero desired direction -> zero error, no NaN",
            LQRAttitude.AttitudeError(f, Vector3.zero).sqrMagnitude == 0f);

        float tiny = 1e-4f;
        Vector3 d = new Vector3((float)Math.Sin(tiny), 0, (float)Math.Cos(tiny));
        Vector3 e = LQRAttitude.AttitudeError(new Vector3(0, 0, 1), d);
        T.Check("tiny angle -> finite, |e| ≈ angle", Finite(e) && Math.Abs(e.magnitude - tiny) < 1e-5f, $"|e| {e.magnitude:E2}");
    }

    static void ErrorMatchesRotation()
    {
        var rng = new System.Random(2);
        float maxDiff = 0f, maxAngleErr = 0f, maxCos = 0f;

        for (int i = 0; i < RandomCases; i++)
        {
            Vector3 f = RandUnit(rng), d = RandUnit(rng);
            Vector3 e = LQRAttitude.AttitudeError(f, d);

            maxDiff = Math.Max(maxDiff, (Rotate(f, e) - d).magnitude);

            double angle = Math.Acos(Math.Max(-1.0, Math.Min(1.0, (double)Vector3.Dot(f, d))));
            maxAngleErr = Math.Max(maxAngleErr, (float)Math.Abs(e.magnitude - angle));

            if (e.magnitude > 1e-3f)
                maxCos = Math.Max(maxCos, Math.Max(Math.Abs(Vector3.Dot(e.normalized, f)), Math.Abs(Vector3.Dot(e.normalized, d))));
        }

        T.Check("rotating forward by error gives desired", maxDiff < 1e-3f, $"{RandomCases} cases, max |R·f − d| {maxDiff:E1}");
        T.Check("|error| = angle between forward and desired", maxAngleErr < 1e-3f, $"max error {maxAngleErr:E1} rad");
        T.Check("error axis is perpendicular to forward and desired", maxCos < 1e-3f, $"max |cos| {maxCos:E1}");
    }

    static void ErrorAntiparallel()
    {
        bool ok = true;
        string info = "";
        foreach (Vector3 f in new[] { new Vector3(0, 0, 1), new Vector3(0, 1, 0), new Vector3(0, -1, 0), new Vector3(1, 1, 1).normalized })
        {
            Vector3 e = LQRAttitude.AttitudeError(f, -f);
            bool caseOk = Finite(e) && Math.Abs(e.magnitude - (float)Math.PI) < 1e-4f
                          && Math.Abs(Vector3.Dot(e.normalized, f)) < 1e-4f
                          && (Rotate(f, e) + f).magnitude < 1e-3f;
            ok &= caseOk;
            if (!caseOk) info += $" f={f} e={e}";

            ok &= Lqr.ComputeTorque(f, -f, Vector3.zero).magnitude > 0.9f * UMax;
        }
        T.Check("desired = −forward -> |e| = π, axis ⟂ forward, torque ≠ 0", ok, info);
    }

    static void TorqueFormula()
    {
        Vector3 f = new Vector3(0, 0, 1);
        Vector3 w = new Vector3(0, 1, 0);
        Vector3 damping = Lqr.ComputeTorque(f, f, w);
        T.Check("no error -> u = −k2·ω (damping)", NearV(damping, -Lqr.K2 * w), $"u {damping}");

        var rng = new System.Random(3);
        float maxDiff = 0f;
        for (int i = 0; i < RandomCases; i++)
        {
            Vector3 fr = RandUnit(rng);
            Vector3 d = (fr + RandUnit(rng) * 0.05f).normalized;
            Vector3 wr = RandUnit(rng) * Rand(rng, 0f, 0.5f);
            Vector3 expected = Lqr.K1 * LQRAttitude.AttitudeError(fr, d) - Lqr.K2 * wr;
            if (expected.magnitude >= UMax) continue;
            maxDiff = Math.Max(maxDiff, (Lqr.ComputeTorque(fr, d, wr) - expected).magnitude);
        }
        T.Check("unsaturated torque = k1·e − k2·ω", maxDiff < Tolerance, $"max difference {maxDiff:E1}");

        Vector3 right = Lqr.ComputeTorque(f, new Vector3(0.1f, 0, 1).normalized, Vector3.zero);
        T.Check("desired to the right -> torque about +Y", right.y > 0 && Math.Abs(right.x) < 1e-6f && Math.Abs(right.z) < 1e-6f, $"u {right}");
    }

    static void Clamp()
    {
        Vector3 f = new Vector3(0, 0, 1);
        Vector3 d = new Vector3(1, 0, 1).normalized;
        Vector3 w = new Vector3(3, 0, 0);
        Vector3 raw = Lqr.K1 * LQRAttitude.AttitudeError(f, d) - Lqr.K2 * w;
        Vector3 u = Lqr.ComputeTorque(f, d, w);
        T.Check("large torque clamped to uMax, direction kept",
            Math.Abs(u.magnitude - UMax) < Tolerance && Vector3.Dot(u.normalized, raw.normalized) > 1 - 1e-5f,
            $"|u| {raw.magnitude:F3} -> {u.magnitude:F3}");
    }

    static (float finalAngle, float settleTime, float overshoot, float maxTorque, bool saturated, bool finite)
        Simulate(Vector3 forward, Vector3 desired, Vector3 omega, float seconds)
    {
        float initialAngle = LQRAttitude.AttitudeError(forward, desired).magnitude;
        float settle = -1f, overshoot = 0f, maxTorque = 0f;
        bool saturated = false, finite = true, crossed = false;
        int steps = (int)(seconds / Dt);

        for (int i = 0; i < steps; i++)
        {
            Vector3 e = LQRAttitude.AttitudeError(forward, desired);
            Vector3 raw = Lqr.K1 * e - Lqr.K2 * omega;
            Vector3 u = Lqr.ComputeTorque(forward, desired, omega);
            saturated |= raw.magnitude > UMax + 1e-6f;
            maxTorque = Math.Max(maxTorque, u.magnitude);

            omega = omega + u / Inertia * Dt;
            forward = Rotate(forward, omega * Dt).normalized;
            finite &= Finite(forward) && Finite(omega);

            float angle = LQRAttitude.AttitudeError(forward, desired).magnitude;
            Vector3 eNew = LQRAttitude.AttitudeError(forward, desired);
            if (Vector3.Dot(eNew, e) < 0f) crossed = true;
            if (crossed) overshoot = Math.Max(overshoot, angle);

            if (angle > 1f * (float)Math.PI / 180f) settle = -1f;
            else if (settle < 0f) settle = (i + 1) * Dt;
        }

        float final = LQRAttitude.AttitudeError(forward, desired).magnitude;
        return (final, settle, initialAngle > 0 ? overshoot / initialAngle : 0f, maxTorque, saturated, finite);
    }

    static void SmallTurnSettles()
    {
        float a = 0.15f;
        var r = Simulate(new Vector3((float)Math.Sin(a), 0, (float)Math.Cos(a)), new Vector3(0, 0, 1), Vector3.zero, 3f);
        T.Check("small turn: no saturation", !r.saturated, $"max |u| {r.maxTorque:F3}");
        T.Check("small turn: within 1° in < 0.5 s and stays there",
            r.settleTime > 0 && r.settleTime < 0.5f && r.finalAngle < 1e-3f,
            $"settle {r.settleTime:F2} s, final {r.finalAngle:E1} rad");
        T.Check("small turn: overshoot < 10%", r.overshoot < 0.1f, $"overshoot {r.overshoot * 100:F1}%");
    }

    static void FullTurnSettles()
    {
        var still = Simulate(new Vector3(0, 0, 1), new Vector3(0, 0, -1), Vector3.zero, 5f);
        T.Check("180° turn from rest converges, |u| ≤ uMax",
            still.finite && still.settleTime > 0 && still.settleTime < 3f && still.maxTorque <= UMax + 1e-5f,
            $"settle {still.settleTime:F2} s, max |u| {still.maxTorque:F3}");

        var spinning = Simulate(new Vector3(1, 0, 0), new Vector3(0, 0.6f, -0.8f), new Vector3(2, -4, 1), 5f);
        T.Check("large turn with initial spin converges",
            spinning.finite && spinning.settleTime > 0 && spinning.settleTime < 3f && spinning.maxTorque <= UMax + 1e-5f,
            $"settle {spinning.settleTime:F2} s");
    }

    static void RandomInputs()
    {
        var rng = new System.Random(4);
        bool ok = true;
        for (int i = 0; i < RandomCases; i++)
        {
            Vector3 f = RandUnit(rng) * Rand(rng, 0.5f, 2f);
            Vector3 d = RandUnit(rng) * Rand(rng, 0.5f, 2f);
            Vector3 w = RandUnit(rng) * Rand(rng, 0f, 100f);
            Vector3 u = Lqr.ComputeTorque(f, d, w);
            ok &= Finite(u) && u.magnitude <= UMax * (1 + 1e-5f);
        }
        T.Check("random inputs: no NaN/Inf, |u| <= uMax", ok, $"{RandomCases} cases");
    }

    static void CascadeWithPN()
    {
        var pn = new ProportionalNavigation(N, MaxAcceleration, HitRadius);
        int hits = 0;
        string info = "";

        foreach (float deg in new[] { 0f, 60f, 80f })
        {
            double rad = deg * Math.PI / 180;
            Vector3 tp = new Vector3((float)(100 * Math.Sin(rad)), 0, (float)(100 * Math.Cos(rad)));
            Vector3 p = Vector3.zero, v = new Vector3(0, 0, 20), omega = Vector3.zero;
            Vector3 forward = v.normalized;
            float minRange = float.MaxValue, time = 0f;

            for (int i = 0; i < 500 && minRange >= HitRadius; i++)
            {
                PNCommand cmd = pn.Compute(p, v, tp, Vector3.zero);
                if (cmd.Status != PNStatus.Guiding) break;

                Vector3 d = LQRAttitude.DesiredDirection(v, cmd.Acceleration, Tau, tp - p);
                Vector3 u = Lqr.ComputeTorque(forward, d, omega);

                v = Slerp(v, forward * v.magnitude, AlignRate * Dt);
                omega = omega + u / Inertia * Dt;
                forward = Rotate(forward, omega * Dt).normalized;

                Vector3 r = tp - p;
                float tc = Math.Clamp(Vector3.Dot(r, v) / v.sqrMagnitude, 0f, Dt);
                minRange = Math.Min(minRange, (r - v * tc).magnitude);
                p = p + v * Dt;
                time = (i + 1) * Dt;
            }

            bool hit = minRange < HitRadius;
            if (hit) hits++;
            info += $" {deg}°: {(hit ? $"{time:F2} s" : $"miss {minRange:F2} m")};";
        }

        T.Check("PN + LQR cascade hits targets at 0°, 60°, 80°", hits == 3, $"hit {hits}/3,{info.TrimEnd(';')}");
    }

    static Vector3 Rotate(Vector3 v, Vector3 rotation)
    {
        float angle = rotation.magnitude;
        if (angle < 1e-9f) return v;
        Vector3 k = rotation / angle;
        float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
        return v * c + Vector3.Cross(k, v) * s + k * (Vector3.Dot(k, v) * (1 - c));
    }

    static Vector3 Slerp(Vector3 a, Vector3 b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float ma = a.magnitude, mb = b.magnitude;
        if (ma < 1e-6f || mb < 1e-6f) return a + (b - a) * t;
        Vector3 da = a / ma, db = b / mb;
        float theta = (float)Math.Acos(Math.Clamp(Vector3.Dot(da, db), -1f, 1f));
        float mag = ma + (mb - ma) * t;
        if (theta < 1e-5f) return da * mag;
        Vector3 axis = Vector3.Cross(da, db);
        if (axis.sqrMagnitude < 1e-12f)
            axis = Vector3.Cross(da, Math.Abs(da.y) < 0.9f ? new Vector3(0, 1, 0) : new Vector3(1, 0, 0));
        return Rotate(da, axis.normalized * (theta * t)) * mag;
    }

    static Vector3 RandUnit(System.Random rng)
    {
        while (true)
        {
            var v = new Vector3(Rand(rng, -1, 1), Rand(rng, -1, 1), Rand(rng, -1, 1));
            float m = v.magnitude;
            if (m > 0.1f && m <= 1f) return v / m;
        }
    }

    static float Rand(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);
    static bool Near(float a, float b) => Math.Abs(a - b) <= Tolerance * Math.Max(1f, Math.Abs(b));
    static bool NearV(Vector3 a, Vector3 b) => (a - b).magnitude <= Tolerance;
    static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
}
