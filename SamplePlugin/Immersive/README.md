# Immersive camera

Open `/pov` and check **Immersive camera** to try the alternate camera. The setting is off by default. Uncheck it to return to the classic controls and their saved values. **Enable POV+** and `/pov toggle` control both modes.

## First person

- Drag to look, then release to keep the new heading. A skill can turn the character independently. **Follow manual target lock** lets the game control the camera during an explicit lock.
- **Move relative to view** maps movement to the current view, including analog directions. Flight and diving keep native movement.
- Optional **Crosshair and mouse look** captures the mouse after closing the settings window. Hold Alt to release it. Left click selects and right click clears. Green means a direct hit. Amber marks an assisted hit with a dot at the sampled point. Set the radius to zero for exact targeting.
- To follow animated bone rotation, disable independent view and crosshair mode. Combat and manual lock can still take priority. Head turning yields when the game or another plugin owns the gaze.

## Fit the camera

Use **Body and eye position** to show the world coordinates, adjust offsets and preview from third person. The default head joint is `j_kao`. Head hiding can be set independently on foot and while mounted. If hair or skin appears during movement, increase near clip a little at a time. Check that your hands and the cockpit stay visible.

Edit the shared mount profile on foot or on a grounded mount. To calibrate a specific mount, ride it, leave shared editing off, adjust the sliders, then save. Repeat while flying to save an airborne override. FOV has its own save and remove buttons. Changing mount or flight state cancels uncommitted edits.

| Setting | Ground fallback | Flight fallback |
| --- | --- | --- |
| Eye position and near clip | Shared mount profile | Resolved ground profile |
| First-person FOV | Default first-person FOV | Resolved ground FOV |

Seat smoothing filters the eye relative to the mount. Set it to zero to disable filtering.

## Verification

Build with `dotnet build SamplePlugin/PovPlus.csproj -c Release` in a Dalamud development environment. Run `dotnet run --project CameraChecks -c Release` with .NET 10 for the standalone checks.

In game, test both mode transitions, first-person exit, manual lock, an auto-facing action while dragging, mount changes, takeoff and landing, cursor release for chat and Alt, and plugin unload. Check camera restoration, body visibility and normal input after each transition. The standalone checks cannot exercise native hooks or plugin load order.
