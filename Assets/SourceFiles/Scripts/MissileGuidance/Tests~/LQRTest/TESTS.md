# LQR tests

I = 0.2 kg·m², eMax = 0.2 rad, wMax = 5 rad/s, uMax = 3 N·m, step 0.02 s.

## 1. Step response

![small turn](img/turn_small.svg) ![180° turn](img/turn_180.svg) ![turn with spin](img/turn_spin.svg)

Settled = within 1° and stays there.

| test | saturation | max \|u\|, N·m | settle, s | overshoot |
|---|---|---|---|---|
| `small turn` (0.15 rad) | no | 2.25 | 0.30 | 2.0 % |
| `180° turn from rest converges` | yes | 3.00 | 1.46 | |
| `large turn with initial spin converges` | yes | 3.00 | 1.28 | |

Small turn is pure LQR: no saturation, overshoot < 10 %. Large turns hit uMax but still converge in < 3 s.

## 2. Torque limit

![clamp](img/clamp.svg)

`large torque clamped to uMax, direction kept`

## 3. PN + LQR cascade

![cascade](img/cascade.svg)

`PN + LQR cascade hits targets at 0°, 60°, 80°`: full loop as in `LQRController`. Missile at 20 m/s, target at rest 100 m away, N = 4, aMax = 40 m/s², τ = 0.2 s, alignRate = 4.
