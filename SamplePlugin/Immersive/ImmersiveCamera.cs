using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using BattleNpcSubKind = Dalamud.Game.ClientState.Objects.Enums.BattleNpcSubKind;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using SceneCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera;

namespace PovPlus.Immersive;

internal static unsafe class ImmersiveCamera
{
    private static Hook<SceneCamera.Delegates.UpdateRender>? render;
    private static Hook<Camera.Delegates.Update>? update;
    private static readonly PovPose Pose = new();
    private static readonly PovFreeLook FreeLook = new();
    private static readonly PovHeading Heading = new();
    private static readonly PovMovement Movement = new();
    private static readonly PovCrosshair Crosshair = new();
    internal static bool CrosshairFailed => Crosshair.Failed;
    private static bool movementReady, movementHold, followingLock;
    internal static bool MovementFailed => Movement.Failed;
    private static bool independent, lookAround;
    private static float clearance;
    private static float motion, movingExtra;
    private static Vector3? lastPosition, marker;
    private static bool markerAtEye, showEye;
    private static int frameworkThread;
    private static PovSettings? lateSettings;
    private static Vector3 sampledPosition;
    private static nint camera, actor, riddenMount;
    private static bool body, first, failed, follow;
    private static long previewEnd;
    private static bool previewTurn;
    private static Quaternion previewRotation = Quaternion.Identity;
    private static float previewWeight;
    internal static bool Previewing => Environment.TickCount64 < previewEnd;
    internal static void TogglePreview(bool turn = false)
    {
        previewTurn = turn;
        previewEnd = Previewing ? 0 : Environment.TickCount64 + 8000;
    }
    private static Vector3 anchor;
    private static readonly MountEyeFilter MountFilter = new();
    private static float frameSeconds;
    private static bool mountFlying;
    private static PovEye mountEye;
    private static Quaternion rotation;
    private static float blend;
    private static nint clipOwner;
    private static float savedClip, appliedClip;
    internal static string Status { get; private set; } = "Waiting for camera";
    internal static uint CurrentMountId => Service.ClientState.IsLoggedIn && !Service.ClientState.IsGPosing
        ? Service.ObjectTable.LocalPlayer?.CurrentMount?.RowId ?? 0 : 0;

    internal static uint SelectMount(PovSettings settings)
    {
        var id = CurrentMountId;
        settings.MountEyes.Select(id, settings.WalkingEye, Service.Condition[ConditionFlag.InFlight]);
        return id;
    }
    private static uint lastMount;
    private static readonly PovRiderHead RiderHead = new();

    // World overlays read the scene camera after UpdateRender. Keep the same eye
    // and view through UI drawing, but don't feed our offsets back into game input.
    private readonly record struct View(Vector3 Eye, Vector3 Look, Vector3 Up, Matrix4x4 Matrix)
    {
        public static View Read(SceneCamera* scene) =>
            new(scene->Position, scene->LookAtVector, scene->Vector_1, scene->ViewMatrix);

        public void Write(SceneCamera* scene)
        {
            scene->Position = Eye;
            scene->LookAtVector = Look;
            scene->Vector_1 = Up;
            scene->ViewMatrix = Matrix;
        }
    }

    private static View nativeView, publishedView;
    private static bool published;

    private static void RestoreView(Camera* cam)
    {
        if (!published) return;
        published = false;
        if (cam == null || (nint)cam != camera) return;
        var scene = &cam->SceneCamera;
        // Leave a newer camera update (including another plugin's) intact.
        if (View.Read(scene) == publishedView) nativeView.Write(scene);
    }

    private static void Update(Camera* cam)
    {
        if ((nint)cam == camera)
        {
            if (published && first) Crosshair.Pick(cam, actor);
            RestoreView(cam);
        }
        update!.Original(cam);
    }

    private static void Pause(string reason)
    {
        RiderHead.Clear();
        Crosshair.Release();
        Movement.Suspend();
        movementReady = false;
        ResetHeading();
        marker = lastPosition = null;
        lateSettings = null;
        motion = 0;
        MountFilter.Reset();
        FreeLook.Reset();
        clearance = 0;
        if (published)
        {
            var manager = CameraManager.Instance();
            RestoreView(manager == null ? null : manager->Camera);
        }
        RestoreFov();
        RestoreClip();
        camera = actor = riddenMount = 0;
        body = false;
        blend = 0;
        previewWeight = 0;
        previewEnd = 0;
        previewRotation = Quaternion.Identity;
        Pose.Clear();
        Status = reason;
    }

    // Projection is built separately from UpdateRender. Keep the clip distance through
    // that pass and restore only while the same camera still owns our last value.
    private static void RestoreClip()
    {
        if (clipOwner == 0) return;
        var manager = CameraManager.Instance();
        var cam = manager == null ? null : manager->Camera;
        if ((nint)cam == camera && cam != null && (nint)cam->SceneCamera.RenderCamera == clipOwner &&
            cam->SceneCamera.RenderCamera->NearPlane == appliedClip)
            cam->SceneCamera.RenderCamera->NearPlane = savedClip;
        clipOwner = 0;
    }

    private static nint fovOwner;
    private static float oldMin, oldMax, oldFov, appliedFov;

    private static void ApplyFov(Camera* cam, float degrees)
    {
        if (fovOwner != (nint)cam)
        {
            fovOwner = (nint)cam;
            oldMin = cam->MinFoV;
            oldMax = cam->MaxFoV;
            oldFov = cam->FoV;
        }
        appliedFov = Math.Clamp(float.IsFinite(degrees) ? degrees : 45f, 20f, 100f) * MathF.PI / 180;
        cam->MinFoV = cam->MaxFoV = cam->FoV = appliedFov;
    }

    private static void RestoreFov()
    {
        if (fovOwner == 0) return;
        var manager = CameraManager.Instance();
        var cam = manager == null ? null : manager->Camera;
        if ((nint)cam == fovOwner)
        {
            if (cam->MinFoV == appliedFov) cam->MinFoV = oldMin;
            if (cam->MaxFoV == appliedFov) cam->MaxFoV = oldMax;
            if (cam->FoV == appliedFov) cam->FoV = oldFov;
        }
        fovOwner = 0;
    }

    private static float Smooth(float t) => t * t * (3 - 2 * t);

    private static void ResetHeading()
    {
        movementHold = false;
        independent = lookAround = false;
        Heading.Reset();
    }

    internal static bool TryMovementYaw(out float yaw)
    {
        yaw = 0;
        if (!movementReady || !first) return false;
        var ray = Heading.Active ? Heading.Direction : publishedView.Look - publishedView.Eye;
        if (!(ray.X * ray.X + ray.Z * ray.Z > 1e-8f)) return false;
        yaw = MathF.Atan2(ray.X, ray.Z);
        if (!float.IsFinite(yaw)) return false;
        if (!Heading.Active && !followingLock)
        {
            Heading.Seed(nativeView.Look - nativeView.Eye);
            movementHold = true;
        }
        return true;
    }

    private static void UpdateClip(Camera* cam, float requested)
    {
        var weight = Smooth(first ? blend : previewWeight);
        if (!(weight > 0) || !float.IsFinite(requested))
        {
            RestoreClip();
            return;
        }
        var output = cam->SceneCamera.RenderCamera;
        if ((nint)output != clipOwner || output->NearPlane != appliedClip)
        {
            clipOwner = (nint)output;
            savedClip = output->NearPlane;
        }
        appliedClip = savedClip + (Math.Clamp(requested, 0.01f, 0.5f) - savedClip) * weight;
        output->NearPlane = appliedClip;
    }

    internal static void Stop()
    {
        lastMount = 0;
        Pause("Waiting for camera");
        Movement.Dispose();
        Crosshair.Dispose();
        RiderHead.Dispose();
        render?.Dispose();
        render = null;
        update?.Dispose();
        update = null;
        failed = false;
    }

    private static bool InCutscene() => Service.Condition.Any(ConditionFlag.OccupiedInCutSceneEvent,
        ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78);

    internal static void Tick(PovSettings settings, double seconds)
    {
        if (failed) return;
        lateSettings = null;
        showEye = false;
        marker = null;
        try
        {
            var conditions = Service.Condition;
            var gp = Service.ClientState.IsGPosing;
            var mount = SelectMount(settings);
            if (mount != lastMount)
            {
                Pause("Waiting for camera");
                lastMount = mount;
            }
            if (!Service.ClientState.IsLoggedIn || InCutscene() ||
                conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51] ||
                (gp && !settings.GPose) || (mount != 0 && !settings.MountEyes.Enabled) ||
                (!gp && mount == 0 && conditions[ConditionFlag.Mounted]) ||
                (!settings.CombatEnabled && conditions[ConditionFlag.InCombat]))
            {
                Pause("Paused in this scene");
                return;
            }
            var manager = CameraManager.Instance();
            var cam = manager == null ? null : manager->Camera;
            var subject = gp ? Service.TargetManager.GPoseTarget : Service.ObjectTable.LocalPlayer;
            if (cam == null || manager->GetActiveCamera() != cam || subject == null ||
                subject is not Dalamud.Game.ClientState.Objects.Types.ICharacter || subject.Address == 0 ||
                cam->SceneCamera.RenderCamera == null || cam->IsEventCameraAutoControl)
            {
                Pause("Waiting for camera");
                return;
            }

            if (render == null)
            {
                update = Service.GameInteropProvider.HookFromAddress<Camera.Delegates.Update>(
                    (nint)cam->VirtualTable->Update, Update);
                render = Service.GameInteropProvider.HookFromAddress<SceneCamera.Delegates.UpdateRender>(
                    (nint)cam->SceneCamera.VirtualTable->UpdateRender, Render);
                update.Enable();
                render.Enable();
            }

            if (camera != (nint)cam || actor != subject.Address) Pause("Waiting for camera");
            camera = (nint)cam;
            actor = subject.Address;
            first = cam->ZoomMode == CameraZoomMode.FirstPerson;
            settings.MountFov.Select(mount, conditions[ConditionFlag.InFlight]);
            if (first && settings.OverrideFov) ApplyFov(cam, settings.MountFov.Resolve(settings.FovDegrees));
            else RestoreFov();
            if (!first)
            {
                Crosshair.Release();
                Movement.Suspend();
                movementReady = false;
                ResetHeading();
            }
            follow = settings.Follow;
            if (!follow || first || gp || conditions[ConditionFlag.InCombat]) previewEnd = 0;
            body = settings.Body && first && !gp;
            var hideHead = mount == 0 ? settings.HideHeadOnFoot : settings.MountEyes.HideHead;
            RiderHead.Select((GameObject*)actor, body && hideHead);
            // The mount has its own GameObject. Refresh its identity each frame
            // even when the mount row stays the same across a model change.
            riddenMount = first && !gp && mount != 0
                ? (nint)((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)actor)->Mount.MountObject
                : 0;
            var active = first || Previewing || (gp ? settings.GPose : settings.ThirdPerson);
            showEye = settings.ShowEye && follow;
            var dt = Math.Clamp((float)seconds, 0.001f, 0.1f);
            frameSeconds = dt;
            MountFilter.BeginFrame();
            if (riddenMount == 0 || !follow || !(settings.MountEyes.SmoothingMs > 0) ||
                mountFlying != settings.MountEyes.Flying || mountEye != settings.ActiveEye)
                MountFilter.Reset();
            mountFlying = settings.MountEyes.Flying;
            mountEye = settings.ActiveEye;
            sampledPosition = subject.Position;
            motion = PovGeometry.Motion(motion, sampledPosition - (lastPosition ?? sampledPosition), dt);
            lastPosition = sampledPosition;
            if (!active && blend <= 0 && !showEye)
            {
                FreeLook.Reset();
                RestoreClip();
                Status = "Waiting for first person";
                Pose.Clear();
                return;
            }
            var previousAnchor = anchor;
            var poseMissing = follow && !Pose.Sample((GameObject*)actor, settings, dt, out anchor, out rotation);
            if (poseMissing && MountFilter.CanReuse(riddenMount, Environment.TickCount64))
            {
                // Retry after animation sampling rather than switching to the native camera for one frame.
                anchor = previousAnchor;
                poseMissing = false;
            }
            // Animation changes can briefly invalidate the skeleton. Keep the world
            // heading and use the native eye until the local pose is available again.
            if (poseMissing && first && !gp)
            {
                follow = body = showEye = false;
            }
            else if (poseMissing)
            {
                Movement.Suspend();
                movementReady = false;
                ResetHeading();
                showEye = false;
                FreeLook.Reset();
                RestoreClip();
                blend = 0;
                previewWeight = 0;
                body = false;
                Status = "Bone unavailable. Native camera restored.";
                return;
            }
            if (!follow) rotation = Quaternion.Identity;
            if (follow && !gp)
            {
                frameworkThread = Environment.CurrentManagedThreadId;
                lateSettings = settings;
            }
            var headView = follow && Pose.IsHead && !gp;
            var turning = headView && Previewing && previewTurn;
            previewRotation = Quaternion.Identity;
            if (turning)
            {
                var time = 8 - (previewEnd - Environment.TickCount64) / 1000f;
                var progress = Math.Clamp((MathF.Min(time, 8 - time) - 0.7f) / 2.6f, 0, 1);
                previewRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * Smooth(progress));
            }
            clearance = headView && settings.AvoidHead && float.IsFinite(settings.HeadClearance)
                ? Pose.Scale * Math.Clamp(settings.HeadClearance, 0.12f, 0.45f) : 0;
            // Walking clearance compensates for a running stride, not vehicle speed.
            movingExtra = mount == 0 && clearance > 0 && float.IsFinite(settings.MoveClearance)
                ? Pose.Scale * motion * Math.Clamp(settings.MoveClearance, 0, 0.30f) : 0;
            if (showEye) SetMarker(anchor, Pose.Pivot);
            var mouse = first || Previewing ? PovFreeLook.ReadMouse() : default;
            var playable = first && !gp && !conditions[ConditionFlag.Unconscious] && PovMovement.Supports(cam->ControlMode);
            var locked = playable && PovMovement.Locked(cam->ControlMode);
            // An opening action can face its target before the combat flag is set.
            var combat = playable && settings.CombatEnabled && (conditions[ConditionFlag.InCombat] ||
                subject is IBattleChara { IsCasting: true } ||
                Service.TargetManager.Target is IBattleNpc { BattleNpcKind: BattleNpcSubKind.Combatant, IsDead: false });
            followingLock = locked && settings.FollowLockOn;
            var fps = playable && settings.ViewRelativeMovement && settings.CrosshairMode;
            var mouseDelta = Crosshair.Tick(fps);
            independent = playable && !followingLock && (settings.KeepHeading || combat || locked || fps);
            var move = playable && (independent || followingLock || !mouse.RightDown) &&
                settings.ViewRelativeMovement && !conditions[ConditionFlag.InFlight] &&
                !conditions[ConditionFlag.Diving];
            var reset = false;
            var delta = playable && !followingLock
                ? PovMovement.CameraInput(fps ? mouseDelta : mouse.Delta, dt, settings, out reset) : Vector2.Zero;
            if (independent)
            {
                // Consume input once per framework tick, even with multiple render passes.
                if (reset)
                {
                    Heading.Reset();
                    Heading.Seed(new Vector3(MathF.Sin(subject.Rotation), 0, MathF.Cos(subject.Rotation)));
                    lookAround = false;
                }
                else if (!Heading.Active && movementReady)
                    Heading.Seed(publishedView.Look - publishedView.Eye);
                Heading.Turn(delta);
                movementHold = false;
                if (delta != Vector2.Zero) lookAround = true;
            }
            else if (!movementHold || !move || followingLock || reset || delta != Vector2.Zero)
                ResetHeading();
            if (move && (independent || followingLock || delta == Vector2.Zero)) Movement.Enable(cam, actor);
            else Movement.Suspend();
            if (combat || locked)
            {
                FreeLook.Reset();
                rotation = Quaternion.Identity;
            }
            else if (headView && settings.LeftLook && (first || Previewing))
            {
                // Read the unmodified view to avoid feeding gaze rotation back into itself.
                var view = published ? nativeView : View.Read(&cam->SceneCamera);
                var ray = Heading.Active ? Heading.Direction : Vector3.Transform(view.Look - view.Eye, previewRotation);
                var amount = FreeLook.Update(actor, Pose.Pivot, ray, dt, turning || mouse.LeftDrag || (independent && lookAround));
                rotation = Quaternion.Slerp(rotation, Quaternion.Identity, amount);
            }
            else FreeLook.Reset();
            if (independent) rotation = Quaternion.Identity;
            rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Math.Clamp(settings.Tilt, -45, 45) * MathF.PI / 180);
            var step = settings.BlendMs <= 0 ? 1 : dt * 1000 / settings.BlendMs;
            blend = Math.Clamp(blend + (active ? step : -step), 0, 1);
            previewWeight = Math.Clamp(previewWeight + (Previewing ? step : -step), 0, 1);
            UpdateClip(cam, settings.ActiveEye.Near);
            Status = poseMissing ? "Bone unavailable. Using native eye position." :
                independent ? "Independent view" : locked ? "Following locked target" :
                first ? "First person" : Previewing ? "Previewing eye position" :
                active ? "Third person" : "Waiting for first person";
        }
        catch (Exception e)
        {
            Stop();
            failed = true;
            Status = "Camera failed. Toggle to retry.";
            Service.Log.Error(e, "Immersive camera suspended");
        }
    }

    internal static bool WantsBody => first && body && actor != 0 && camera != 0;

    internal static bool ShouldDraw(CameraBase* cam, GameObject* obj)
        => (obj != null && (nint)cam == camera &&
            ((WantsBody && (nint)obj == actor) || (nint)obj == riddenMount));

    private static void SetMarker(Vector3 eye, Vector3 pivot)
    {
        // Orbiting the third-person camera must not move the point being calibrated.
        markerAtEye = false;
        marker = PovGeometry.ClearHead(eye, pivot, Pose.Face, Pose.Face, clearance, movingExtra);
    }

    internal static void DrawEye()
    {
        Crosshair.Draw(published && first ? (Camera*)camera : null, actor);
        if (marker is not { } point || !Plugin.P.Configuration.Immersive.ShowEye) return;
        var viewport = ImGui.GetMainViewport();
        var center = viewport.Pos + viewport.Size / 2;
        if (!markerAtEye && !Service.GameGui.WorldToScreen(point, out center)) return;
        if (!float.IsFinite(center.X + center.Y)) return;
        var dl = ImGui.GetForegroundDrawList();
        var unit = ImGui.GetFontSize();
        var text = $"X {point.X:F3}   Y {point.Y:F3}   Z {point.Z:F3}";
        var size = ImGui.CalcTextSize(text);
        var pad = new Vector2(unit * 0.38f, unit * 0.2f);
        var label = center + new Vector2(unit * 1.6f, -unit * 2.2f);
        label = Vector2.Clamp(label, viewport.Pos + pad, viewport.Pos + viewport.Size - size - pad);
        dl.AddLine(center, label - pad + new Vector2(0, size.Y), 0xDF5BEAFF, 1.5f);
        dl.AddCircleFilled(center, unit * 0.34f, 0xFA151020);
        dl.AddCircleFilled(center, unit * 0.24f, 0xFF5BEAFF);
        dl.AddRectFilled(label - pad, label + size + pad, 0xE8191420, 5);
        dl.AddText(label, 0xFFFFFFFF, text);
    }

    // Apply in camera space so that manual mouse motion stays entirely game-controlled.
    private static void Render(SceneCamera* scene)
    {
        var original = render!.Original;
        if (camera == 0 || scene != &((Camera*)camera)->SceneCamera)
        {
            original(scene);
            return;
        }

        // A second render pass can occur without another game camera update.
        RestoreView((Camera*)camera);
        var eye = anchor;
        var pivot = Pose.Pivot;
        // Movement and animation can advance after Framework.Update. Re-resolve only
        // the current local character and never run the angle filter twice per frame.
        if (lateSettings != null && Environment.CurrentManagedThreadId == frameworkThread)
        {
            var control = Control.Instance();
            var local = control == null ? null : (GameObject*)control->LocalPlayer;
            if (local == null || (nint)local != actor)
            {
                marker = null;
                original(scene);
                return;
            }
            var located = Pose.Locate(local, lateSettings, out var latest, out _);
            if (located)
            {
                eye = latest;
                pivot = Pose.Pivot;
            }
            var stabilized = false;
            if (riddenMount != 0 && lateSettings.MountEyes.SmoothingMs > 0)
            {
                var mount = ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)local)->Mount.MountObject;
                if ((nint)mount == riddenMount && mount->GameObject.DrawObject != null)
                {
                    var model = mount->GameObject.DrawObject;
                    var q = model->Rotation;
                    var facing = new Quaternion(q.X, q.Y, q.Z, q.W);
                    stabilized = MountFilter.Apply(riddenMount, Environment.TickCount64, model->Position, facing,
                        frameSeconds, Math.Clamp(lateSettings.MountEyes.SmoothingMs, 0, 250), located, ref eye, ref pivot);
                }
            }
            if (!located && !stabilized)
            {
                // During skeleton sync keep the sampled pose relative to the moving actor.
                var shift = (Vector3)local->Position - sampledPosition;
                if (shift.LengthSquared() < 4)
                {
                    eye += shift;
                    pivot += shift;
                }
            }
        }
        if (showEye) SetMarker(eye, pivot);
        if (blend > 0 && scene->RenderCamera != null)
        {
            nativeView = View.Read(scene);
            publishedView = Transform(nativeView, eye, pivot);
            movementReady = first;
            if (showEye && (first || previewWeight >= 0.999f))
            {
                markerAtEye = true;
                marker = publishedView.Eye;
            }
            publishedView.Write(scene);
            published = true;
        }
        original(scene);
    }

    private static View Transform(View source, Vector3 eye, Vector3 pivot)
    {
        var forward = source.Look - source.Eye;
        var length = forward.Length();
        var right = Vector3.Cross(source.Up, forward);
        if (!(length > 0.0001f && right.LengthSquared() > 1e-10f)) return source;
        forward /= length;
        right = Vector3.Normalize(right);
        var vertical = Vector3.Cross(forward, right);
        if (independent && !Heading.Active) Heading.Seed(forward);
        var weight = Smooth(blend);
        var turn = Quaternion.Slerp(Quaternion.Identity, rotation, weight);
        var direction = ToWorld(Vector3.Transform(Vector3.UnitZ, turn));
        var normal = ToWorld(Vector3.Transform(Vector3.UnitY, turn));
        Vector3 ToWorld(Vector3 v) => Heading.Active
            ? Vector3.Transform(v, Heading.Orientation)
            : Vector3.Transform(right * v.X + vertical * v.Y + forward * v.Z, previewRotation);
        var position = source.Eye;
        var eyeWeight = first ? weight : Smooth(previewWeight);
        if (follow)
        {
            position += (eye - source.Look) * weight + forward * (length * eyeWeight);
            if (eyeWeight > 0 && clearance > 0)
                position += (PovGeometry.ClearHead(eye, pivot, Pose.Face, direction, clearance, movingExtra) - eye) * eyeWeight;
        }
        var focus = position + direction * length;
        if (!float.IsFinite(position.LengthSquared() + focus.LengthSquared() + normal.LengthSquared()))
            return source;
        var matrix = Matrix4x4.CreateLookAt(position, focus, normal);
        matrix.M44 = source.Matrix.M44;
        return new(position, focus, normal, matrix);
    }
}
