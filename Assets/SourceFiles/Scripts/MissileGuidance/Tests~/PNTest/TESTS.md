# PN tests

Top view, z is up.

![legend](img/legend.svg)

## Hit

![inside hit radius](img/hit_inside.svg) ![just outside](img/hit_outside.svg)

- `inside hit radius -> Hit, zero acceleration`: missile is closer than 0.2 m to the target.
- `outside hit radius -> not Hit`: at 0.25 m guidance continues.

## NotClosing

![moving apart](img/moving_apart.svg) ![Vc = 0](img/vc_zero.svg)

- `moving apart -> NotClosing, zero acceleration`: missile flies away from the target, Vc = −10 m/s.
- `Vc = 0 -> NotClosing, zero acceleration`: missile at rest, target crosses sideways; the line of sight turns, but the range does not shrink.

## Constant bearing

![LOS not rotating](img/constant_bearing.svg)

`LOS not rotating -> zero acceleration`: both move along the line of sight, collision course, |ω| = 0, so a = 0.

## Target drift

![target drifts +X](img/drift_x.svg)

`target drifts +X -> acceleration +X`, `target drifts +Y -> acceleration +Y`: the missile is pushed towards where the target is going.

## Clamp

![clamp](img/clamp.svg)

- `large command clamped to MaxAcceleration, direction kept`: free PN asks 800 m/s², the command is cut to 40 m/s² in the same direction.
- `small command not changed by clamp`: a 0.4 m/s² command stays exactly the same.

## Pursuit

![target at 80°](img/pursuit_80.svg) ![target at 27°](img/pn_27.svg) ![missile at rest](img/missile_at_rest.svg)

- `side target (80°) -> Guiding, |a| = MaxAcceleration towards target, a ⟂ v`: angle above 45°, the missile turns straight at the target as hard as it can.
- `small angle (27°) -> pure PN law unchanged`: angle below 45°, the result is identical to PN without pursuit.
- `missile at rest -> no pursuit, pure PN law`: no velocity means no heading, so pursuit is skipped.

## Side targets are hit

![plain PN](img/side_pure_pn.svg) ![PN + pursuit](img/side_pursuit.svg)

`target at 0..85° from course is hit`: target at rest 6 m away, every 5° from 0° to 85°, missile at 5 m/s, aMax = 40 m/s², step 0.02 s.

| | hits |
|---|---|
| plain PN | 12 / 18 (from 60° the missile passes by, then NotClosing) |
| PN + pursuit above 45° | 18 / 18 |
