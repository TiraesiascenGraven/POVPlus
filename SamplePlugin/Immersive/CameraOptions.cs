using Dalamud.Bindings.ImGui;

namespace PovPlus.Immersive;

internal static class CameraOptions
{
    public static bool Draw(Configuration config)
    {
        var p = config.Immersive;
        if (ImGui.Checkbox("Immersive camera", ref p.Enabled)) config.Save();
        if (!p.Enabled) return false;

        if (ImGui.Checkbox("Enable POV+", ref config.Setting_ModEnabled)) config.Save();
        if (!config.Setting_ModEnabled) return true;
        ImGui.TextDisabled(ImmersiveCamera.Status);
        bool changed = false;
        if (ImGui.CollapsingHeader("View and controls", ImGuiTreeNodeFlags.DefaultOpen))
        {
            changed |= ImGui.Checkbox("Keep view independent of character turns", ref p.KeepHeading);
            changed |= ImGui.Checkbox("Enable in combat", ref p.CombatEnabled);
            changed |= ImGui.Checkbox("Follow manual target lock", ref p.FollowLockOn);
            changed |= ImGui.Checkbox("Turn head during free look", ref p.LeftLook);
            changed |= ImGui.Checkbox("Move relative to view", ref p.ViewRelativeMovement);
            if (p.ViewRelativeMovement)
            {
                if (ImmersiveCamera.MovementFailed) ImGui.TextWrapped("Movement hook unavailable. Using game input.");
                changed |= ImGui.Checkbox("Crosshair and mouse look", ref p.CrosshairMode);
                if (p.CrosshairMode)
                {
                    ImGui.TextWrapped("Close this window to aim. Hold Alt for the cursor. Left click selects, right click clears. Green indicates a direct hit and amber an assisted hit.");
                    changed |= ImGui.SliderInt("Aim radius", ref p.AimAssistPixels, 0, 96, "%d px");
                    if (ImmersiveCamera.CrosshairFailed) ImGui.TextWrapped("Crosshair unavailable. Using game input.");
                }
            }
            changed |= ImGui.SliderFloat("Sensitivity", ref p.MouseSensitivity, .01f, 1);
            changed |= ImGui.SliderFloat("Turn speed", ref p.TurnSpeed, 30, 720, "%.0f deg/s");
        }

        var mount = ImmersiveCamera.SelectMount(p);
        var eyes = p.MountEyes;
        p.MountFov.Select(mount, eyes.Flying);
        if (ImGui.CollapsingHeader("Body and eye position", ImGuiTreeNodeFlags.DefaultOpen))
        {
            changed |= ImGui.Checkbox("Show body", ref p.Body);
            if (p.Body)
            {
                changed |= ImGui.Checkbox("Hide head on foot", ref p.HideHeadOnFoot);
                changed |= ImGui.Checkbox("Hide head while riding", ref eyes.HideHead);
            }
            changed |= ImGui.Checkbox("Follow bone", ref p.Follow);
            if (p.Follow)
            {
                changed |= ImGui.InputText("Bone name", ref p.Bone, 64);
                changed |= ImGui.Checkbox("Show eye coordinates", ref p.ShowEye);
                if (ImGui.Button(ImmersiveCamera.Previewing ? "Stop preview" : "Preview from third person"))
                    ImmersiveCamera.TogglePreview();
                if (!ImmersiveCamera.Previewing && ImGui.Button("Preview head turn"))
                    ImmersiveCamera.TogglePreview(true);
                changed |= ImGui.Checkbox("Avoid head clipping", ref p.AvoidHead);
                if (p.AvoidHead)
                {
                    changed |= ImGui.SliderFloat("Head clearance", ref p.HeadClearance, .12f, .45f);
                    changed |= ImGui.SliderFloat("Stride clearance", ref p.MoveClearance, 0, .30f);
                }
            }
            ImGui.TextWrapped("Raise near clip slightly if hair clips into view. Large values can hide hands and vehicle interiors.");
            if (mount == 0)
            {
                ImGui.TextDisabled("On foot");
                changed |= EditEye(ref p.Right, ref p.Up, ref p.Forward, ref p.Near);
            }
            changed |= ImGui.Checkbox("Enable mounted camera", ref eyes.Enabled);
            if (eyes.Enabled)
            {
                changed |= ImGui.SliderFloat("Seat smoothing", ref eyes.SmoothingMs, 0, 250, "%.0f ms");
                changed |= DrawMount(eyes, mount);
            }
        }

        if (ImGui.CollapsingHeader("First-person field of view"))
        {
            changed |= ImGui.Checkbox("Override field of view", ref p.OverrideFov);
            if (p.OverrideFov)
            {
                changed |= ImGui.SliderFloat("Default FOV", ref p.FovDegrees, 20, 100, "%.1f deg");
                var f = p.MountFov;
                if (mount != 0 && eyes.Enabled)
                {
                    ImGui.TextUnformatted($"Mount {mount} ({(f.Flying ? "flight" : "ground")})");
                    var value = f.Resolve(p.FovDegrees);
                    if (ImGui.SliderFloat("Mount FOV", ref value, 20, 100, "%.1f deg")) f.Preview(value);
                    if (f.Dirty && ImGui.Button("Save FOV")) { f.Commit(p.FovDegrees); changed = true; }
                    if (f.Dirty && ImGui.Button("Cancel FOV")) f.Cancel();
                    if (f.HasOverride && ImGui.Button("Remove FOV override")) { f.RemoveOverride(); changed = true; }
                }
            }
        }

        if (ImGui.CollapsingHeader("Animation and other views"))
        {
            changed |= ImGui.Checkbox("Enable in third person", ref p.ThirdPerson);
            changed |= ImGui.Checkbox("Enable in group pose", ref p.GPose);
            ImGui.TextWrapped("Independent view takes priority over animated rotation in first person.");
            changed |= Axis("Yaw", ref p.Yaw, ref p.YawMs);
            changed |= Axis("Pitch", ref p.Pitch, ref p.PitchMs);
            changed |= Axis("Roll", ref p.Roll, ref p.RollMs);
            changed |= ImGui.SliderFloat("Tilt", ref p.Tilt, -45, 45, "%.1f deg");
            changed |= ImGui.SliderFloat("Transition", ref p.BlendMs, 0, 1000, "%.0f ms");
        }
        if (changed) config.Save();
        return true;
    }

    private static bool Axis(string name, ref bool enabled, ref float ms)
    {
        var changed = ImGui.Checkbox(name, ref enabled);
        if (enabled) changed |= ImGui.SliderFloat(name + " smoothing", ref ms, 0, 1000, "%.0f ms");
        return changed;
    }

    private static bool EditEye(ref float right, ref float up, ref float forward, ref float near)
    {
        var changed = ImGui.SliderFloat("Right", ref right, -1, 1);
        changed |= ImGui.SliderFloat("Up", ref up, -1, 1);
        changed |= ImGui.SliderFloat("Forward", ref forward, -1, 1);
        changed |= ImGui.SliderFloat("Near clip", ref near, .01f, .5f);
        return changed;
    }

    private static bool DrawMount(PovMountEyes eyes, uint mount)
    {
        ImGui.PushID("MountEye");
        if (mount != 0 && !eyes.Flying)
        {
            var common = eyes.EditingCommon;
            if (ImGui.Checkbox("Edit shared mount profile", ref common)) eyes.EditCommon(common);
        }
        ImGui.TextUnformatted(eyes.EditingCommon ? "Shared mount profile" :
            $"Mount {mount} ({(eyes.Flying ? "flight" : "ground")})");
        var (right, up, forward, near) = eyes.EditingValue;
        if (EditEye(ref right, ref up, ref forward, ref near)) eyes.Preview(new(right, up, forward, near));
        var changed = false;
        if (eyes.Dirty && ImGui.Button("Save eye position")) { eyes.Commit(); changed = true; }
        if (eyes.Dirty && ImGui.Button("Cancel preview")) eyes.Cancel();
        if (!eyes.EditingCommon && eyes.HasOverride && ImGui.Button("Remove eye override"))
        {
            eyes.RemoveOverride();
            changed = true;
        }
        ImGui.PopID();
        return changed;
    }
}
