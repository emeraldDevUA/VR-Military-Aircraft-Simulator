# VR Military Aircraft Simulator · Project map

Follow a pilot’s input through the flight model and back to the instruments to see what happens when someone moves a control in the cockpit. The map also shows where terrain, warnings, and missions fit into that experience, and who worked on each part.

- **Main** means the module is present on `main`.
- **Branch** means the module or connection is available in a feature-branch prototype.
- **Planned** means the module or connection is part of the project scope.
- **Solid arrows** show prototype connections. **Dotted arrows** show planned connections.
- Names show the team’s areas of responsibility. Planned features are grouped under the relevant areas.

Project in development.

```mermaid
flowchart LR
    subgraph flight["Flight and cockpit"]
        desktop["Main · Keyboard and HOTAS<br/>Yurii"]
        flightModel["Main · Flight model<br/>Yurii"]
        aircraftState["Main · Aircraft state<br/>Yurii"]
        mock["Main · Test flight data and radar contacts<br/>Dorota"]
        cockpit["Main · HUD and cockpit displays<br/>Dorota"]
        vr["Branch · OpenXR cockpit controls<br/>Michael"]
        adapter["Branch · Cockpit and flight input adapter<br/>Michael and Yurii"]

        desktop -->|Control inputs| flightModel
        flightModel -->|Updates| aircraftState
        mock -->|Demo data| cockpit
        vr -->|Pilot inputs| adapter
        adapter -->|Flight commands| flightModel
        aircraftState -->|Live data on integration branch| cockpit
    end

    subgraph world["Terrain and events"]
        terrain["Main · Cesium terrain around Misawa<br/>Michael"]
        visuals["Main · HDRP environment<br/>Dorota"]
        clouds["Branch · Volumetric clouds<br/>Dorota and Michael"]
        gear["Branch · Landing gear and suspension<br/>Yurii"]
        crash["Branch · Crash effects and reset<br/>Laman"]
        tracking["Branch · Target tracking prototype<br/>Ekaterina"]
        audio["Main · Cockpit audio alerts<br/>Laman"]

        clouds -->|Cloud layer| visuals
        gear -->|Ground contact prototype| flightModel
        terrain -.->|Terrain impact integration| crash
        tracking -.->|Track data| cockpit
        tracking -.->|Radar alerts| audio
        aircraftState -.->|Flight alerts| audio
    end

    subgraph gameplay["Flight modes and mission flow"]
        lobby["Planned · VR lobby and Orwell-inspired map<br/>Ekaterina and Laman"]
        mission["Planned · Briefing, objectives and outcome<br/>Laman"]
        simulation["Planned · Simulation mode<br/>Yurii"]
        guided["Planned · Guided mode<br/>Yurii and Laman"]
        prompts["Planned · Control and procedure prompts<br/>Dorota and Michael"]

        lobby -.->|Scenario selection| mission
        simulation -.->|Direct cockpit controls| vr
        guided -.->|Simplified controls| vr
        guided -.->|Step-by-step guidance| prompts
        prompts -.->|Next action| cockpit
        aircraftState -.->|Flight progress| mission
        crash -.->|Failure and restart| mission
    end

    classDef onMain fill:#dbeafe,stroke:#2563eb,color:#172554
    classDef onBranch fill:#fef3c7,stroke:#b45309,color:#451a03
    classDef planned fill:#f3e8ff,stroke:#7e22ce,color:#3b0764
    class desktop,flightModel,aircraftState,mock,cockpit,terrain,visuals,audio onMain
    class vr,adapter,clouds,gear,crash,tracking onBranch
    class lobby,mission,simulation,guided,prompts planned
```
