# Anti-air missile guidance

`AntiAirMissile` uses the project's `ProportionalNavigation` class to produce
the steering command. The homing system still owns target lock and IR validity;
PN uses the locked target's rigidbody position and velocity to work out how to
intercept it.

## Guidance flow

1. `GetDesiredDirection()` validates the lock and reads the missile and target
   positions and velocities.
2. `ProportionalNavigation.Compute()` calculates relative position, closing
   speed, and line-of-sight rotation rate. While closing, it returns a lateral
   acceleration command using
   `a = N * closingSpeed * (lineOfSightRate × lineOfSightDirection)`.
   Acceleration is limited by `MaxAcceleration`. At large target angles the PN
   module switches to pursuit steering.
3. The missile converts that acceleration into a direction for the existing
   attitude controller: `normalize(velocity + acceleration * 0.5 seconds)`. The
   half-second look-ahead lets the body start turning toward the PN command.
4. If PN reports `NotClosing`, the missile points at the target until it
   establishes a closing course. The latest PN state is exposed as
   `LastPNStatus`.
5. The attitude controller compares current velocity direction with the desired
   direction and makes a local rotation-error vector. It corrects one axis at a
   time: roll first when bank error exceeds 5 degrees, then whichever of pitch
   or yaw has the larger error. A 1-degree deadband and 2-degree switch margin
   reduce axis chatter.
6. The selected axis drives its fin command. Roll uses a bounded angle/rate
   controller capped at 0.45, with a slew limit to avoid abrupt reversals.

The PN constructor uses its defaults: navigation constant `N = 4`, maximum
acceleration `40 m/s²`, hit radius `0.2 m`, and pursuit threshold `45°`. These
values are in `ProportionalNavigation`; the look-ahead time is in
`AntiAirMissile`.

## Launch frame

Missile forces and fins use local `+X` as forward. The AA launch path now aligns
the actual controlled rigidbody's local `+X` axis with its initial launch
direction before giving it launch velocity. This keeps the initial velocity,
thrust, and fin coordinate frames consistent.

## Limits

PN's pursuit fallback is still line-of-sight guidance, and the attitude
controller applies one axis at a time. The resulting trajectory depends on
missile speed, control authority, target motion, and the tuning values above;
PN does not guarantee a hit. Test and tune in the Unity scene.
