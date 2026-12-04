using System;
using UnityEngine;

// Proportional Navigation:
//   r  = p_T − p_M            vRel = v_T − v_M
//   r̂  = r / |r|
//   Vc = −(r̂ · vRel)
//   ω  = (r × vRel) / |r|²
//   a  = N · Vc · (ω × r̂),    |a| ≤ aMax

public enum PNStatus
{
    Guiding,    // closing in, acceleration is commanded
    NotClosing, // Vc ≤ 0: flew past, moving away or not moving; a = 0
    Hit         // |r| < HitRadius; a = 0
}

public readonly struct PNCommand
{
    public Vector3 Acceleration { get; } // a, m/s²
    public float Range { get; }          // |r|, m
    public float ClosingSpeed { get; }   // Vc, m/s (> 0 = approaching)
    public float LosRate { get; }        // |ω|, rad/s (0 = collision course)
    public PNStatus Status { get; }

    public PNCommand(Vector3 acceleration, float range, float closingSpeed, float losRate, PNStatus status)
    {
        Acceleration = acceleration;
        Range = range;
        ClosingSpeed = closingSpeed;
        LosRate = losRate;
        Status = status;
    }
}

public class ProportionalNavigation
{
    public float N { get; }
    public float MaxAcceleration { get; }
    public float HitRadius { get; }

    // Pursuit angle: if the angle between the missile's velocity and the direction to the target
    // is larger than this (degrees), classic PN is replaced by turning straight at the target.
    // Reason: with the target far to the side Vc is small, PN commands too little and the missile
    // flies past. Pure PN starts missing at ~60° (speed 5 m/s, aMax 40 m/s²), so 45° is the default (margin).
    // The limit depends on speed and aMax, so tune it if those change. 180° disables pursuit.
    public float PursuitAngle { get; }

    readonly float cosPursuitAngle;

    public ProportionalNavigation(float n = 4f, float maxAcceleration = 40f, float hitRadius = 0.2f, float pursuitAngle = 45f)
    {
        N = RequirePositive(n, nameof(n));
        MaxAcceleration = RequirePositive(maxAcceleration, nameof(maxAcceleration));
        HitRadius = RequirePositive(hitRadius, nameof(hitRadius));
        PursuitAngle = RequirePositive(pursuitAngle, nameof(pursuitAngle));
        cosPursuitAngle = (float)Math.Cos(PursuitAngle * Math.PI / 180.0);
    }

    // M = missile, T = target
    public PNCommand Compute(Vector3 mPosition, Vector3 mVelocity, Vector3 targetPosition, Vector3 targetVelocity)
    {
        Vector3 r = targetPosition - mPosition;      // r = p_T − p_M
        Vector3 vRel = targetVelocity - mVelocity;   // vRel = v_T − v_M

        float rangeSquared = Vector3.Dot(r, r);
        float range = (float)Math.Sqrt(rangeSquared);

        // Checked first: also avoids division by |r| ≈ 0
        if (range < HitRadius)
            return new PNCommand(Vector3.zero, range, 0f, 0f, PNStatus.Hit);

        Vector3 rUnit = r / range;                                // r̂
        float closingSpeed = -Vector3.Dot(rUnit, vRel);           // Vc = −(r̂ · vRel)
        Vector3 omega = Vector3.Cross(r, vRel) / rangeSquared;    // ω = (r × vRel) / |r|²
        float losRate = omega.magnitude;

        if (closingSpeed <= 0f)
            return new PNCommand(Vector3.zero, range, closingSpeed, losRate, PNStatus.NotClosing);

        Vector3 acceleration;
        float speed = mVelocity.magnitude;
        Vector3 vUnit = speed > 1e-3f ? mVelocity / speed : Vector3.zero; // v̂_M

        // v̂_M · r̂ = cos(angle to target)
        if (speed > 1e-3f && Vector3.Dot(vUnit, rUnit) < cosPursuitAngle)
        {
            // Pursuit: a = aMax · normalize(r̂ − v̂ (r̂ · v̂))
            // part of r̂ perpendicular to velocity → turns the velocity without changing speed
            Vector3 turn = rUnit - vUnit * Vector3.Dot(rUnit, vUnit);
            acceleration = turn.normalized * MaxAcceleration;
        }
        else
        {
            // PN: a = N · Vc · (ω × r̂);  ω × r̂ = vRel⊥ / |r| points where the target drifts
            acceleration = N * closingSpeed * Vector3.Cross(omega, rUnit);
            acceleration = Vector3.ClampMagnitude(acceleration, MaxAcceleration);
        }

        return new PNCommand(acceleration, range, closingSpeed, losRate, PNStatus.Guiding);
    }

    static float RequirePositive(float value, string name)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            throw new ArgumentOutOfRangeException(name);
        return value;
    }
}
