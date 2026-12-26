# VR Military Aircraft Simulator

**Mitsubishi F-2A · Unity 6 · In development**

We’re building a VR flight simulator around the Mitsubishi F-2A for the Virtual and Augmented Reality course at Universität Konstanz. We want players to sit in the cockpit, learn their way around the controls and instruments, and put that knowledge to use in short, repeatable missions.

The project is currently in development. On `main`, we have a desktop flight prototype, an interactive cockpit, and streamed terrain. We’re developing the headset experience and bringing the flight model, instruments, and missions together.

See how the modules connect and who works on each part in the [project map](PROJECT_MAP.md).

## Planned flight modes

- **Simulation mode** is for experienced pilots who already know how to fly. We want them to be able to fly with a realistic flight model, use the cockpit instruments and controls directly, and carry out flight procedures independently.
- **Guided mode** is for someone getting into a cockpit for the first time. We plan to simplify the controls and guide the player step by step, with prompts that show which button to press or which control to move, when to do it, and what to do next. For example, a guided takeoff could walk the player from preparing the aircraft to climbing away from the runway.

## Implementation scope

- **Aircraft and flight controls.** The flight model on `main` uses NACA airfoil data and an atmosphere model to simulate lift and drag alongside thrust and weight. It includes animated control surfaces, an angle-of-attack limiter, and keyboard and joystick input, including a Thrustmaster HOTAS X configuration. A separate prototype adds landing gear with wheel colliders and adjustable suspension.
- **Cockpit and avionics.** We modelled the buttons, knobs, and display surfaces in Blender. On `main`, the HUD, multifunction displays, radar screen, and central avionics panel use test data, and the cockpit controls respond to mouse input. The cockpit integration branch connects pilot inputs to the flight model and feeds aircraft data back to the instruments.
- **VR interaction.** The VR branches include OpenXR and XR Interaction Toolkit, a seated pilot rig, a Meta Quest build profile, and interactive controls for the stick, throttle, buttons, switches, and knobs. The buttons move when pressed and provide haptic feedback. The cockpit integration branch also adds a tracked pilot body and glove poses for pointing, pinching, and grabbing. These features are still outside `main`.
- **Terrain and visuals.** Cesium streams real-world terrain and imagery around Misawa Air Base in Japan, where we test flight and cockpit work. The skybox, HDRP lighting and post-processing, and cockpit materials are on `main`. Volumetric clouds are implemented on the environment branch. Weather and VR rendering performance are still areas of work.
- **Radar, tracking, and in-game systems.** The radar display on `main` shows simulated contacts. A separate branch contains a 3D Kalman filter prototype for target tracking, with standalone tests and scenario plots. The in-game missile prototype is present on `main`, with further prefab and collider updates on its feature branch.
- **Audio, collisions, and damage.** The cockpit warning module and its 15 clips are in `main`. We plan to connect them to flight and radar events. The destruction branch includes an OpenFracture prototype with airframe breakup, fire and explosion effects, crash audio, HUD cleanup, and a reset after ground impact.
- **Mission flow.** We plan to build a VR lobby where players can pick a scenario, read a briefing, and see how the flight went. The mission system will track objectives and handle completion, failure, and restart.

## Missions and world map

We want to set the missions on a fictional map inspired by George Orwell’s *Nineteen Eighty-Four* (*1984*). Players would use the map in the VR lobby to choose a mission and see where it takes place. For now, we’re using the real-world terrain around Misawa to develop and test the simulator.

The planned scenarios cover **takeoff and landing practice**, **air defense**, **maritime missions**, and **missions with ground objectives**. Alongside the map, we’re planning briefings and objectives such as following waypoints or finishing within a time limit.

## Technology

We use *Unity 6.3 (`6000.3.3f1`)* and *C#*, with *Unity physics*, *HDRP*, *Cinemachine*, and *Unity Input System*. *Cesium for Unity* handles terrain streaming, *Blender* is used for 3D modelling, and *TextMesh Pro* is used in the cockpit UI. *OpenXR* and *XR Interaction Toolkit* power the headset prototype, and *OpenFracture* powers the destruction prototype. The Unity package versions are listed in [the package manifest](Packages/manifest.json).

To explore the prototype, open the repository in Unity Hub with the Editor version above. Streamed terrain requires internet access and Cesium ion credentials for the configured assets.

## Team

- **Yurii Kokhanchuk** — flight physics, controls, and system integration
- **Dorota Siciak** — cockpit modelling, HUD, avionics, and environment visuals
- **Michael Adewole** — terrain streaming, VR interaction, and atmospheric effects
- **Ekaterina Badaeva** — radar, target tracking, and in-game simulation prototypes
- **Laman Isgandarova** — destruction, crash effects, cockpit alerts, and missions

## License

[BSD 3-Clause](LICENSE)
