# F-2 cockpit button reference mapping

The [F-2 cockpit photograph](https://commons.wikimedia.org/wiki/File:F-2_Cockpit.jpg) is the visual reference. The [Japanese aerospace journal article](https://www.jstage.jst.go.jp/article/kjsass/48/555/48_252/_pdf/-char/ja#page=3) confirms an integrated UFC display and keypad distinct from the F-16. Neither source verifies a one-to-one match between the physical legends and the custom Unity model.

The central panel's on-screen KeyLegend and the actions in CockpitMfdButtonAction.cs support these simulation-specific proposals. The rows follow the KeyLegend and still need to be cross-checked against the serialized action on each key before any labels are assigned.

| Unity object | Function indicated by simulator legend | Proposed fixed legend | Source and confidence |
|---|---|---|---|
| VR_Central_Key_R1_C1.001 | Enter 1 | 1 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R1_C2.001 | Enter 2 | 2 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R1_C3.001 | Enter 3 | 3 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R1_C4.001 | Confirm input | ENT | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R2_C1.001 | Enter 4 | 4 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R2_C2.001 | Enter 5 | 5 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R2_C3.001 | Enter 6 | 6 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R2_C4.001 | Enter 0 | 0 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R3_C1.001 | Enter 7 | 7 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R3_C2.001 | Enter 8 | 8 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R3_C3.001 | Enter 9 | 9 | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |
| VR_Central_Key_R3_C4.001 | Clear input | CLR | Simulator KeyLegend. High for intended legend, unverified for physical F-2 and per-key scene binding. |

The Environment Improvements scene contains all twelve serialized keypad actions. The appearance component reads each key's actual action to select its atlas tile, so placement does not depend on the row/column proposals above.

MFD perimeter keys retain unmarked physical faces and support contextual on-screen legends. Existing gauge faces retain their marking meshes and imported face masks. The FBX contains UV layers, but per-key face islands and orientation could not be verified in Unity. The shared atlas uses separate, collider-free overlay quads with their own UVs.

## Additional cockpit references and simulator controls

- [F-2 instrument panel close-up GAB001](https://commons.wikimedia.org/wiki/File:F2Cockpit_instrument_GAB001.JPG) and [instrument panel close-up GAB002](https://commons.wikimedia.org/wiki/File:F2Cockpit_instrument_GAB002.jpg) supplement the wide cockpit view. The finish treatment uses dark bezels, differentiated dark controls, and restrained light legends as visual cues. Material values and the exact positions of the simulator's legends are design choices.
- The right HSD shows waypoint and range hints on its page. The central page lists waypoint selection and brightness for its two mapped rotaries. The displayed values provide feedback while rotating. Perimeter keycaps stay blank.
- For unbound perimeter keys, proposed uses are next/previous information page and return to the main page. For an unbound rotary, a local display contrast adjustment is suitable. These are optional simulator behaviors and are not assigned to a physical control until its role is agreed.
