using System;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace PovPlus.Immersive;

internal static class PovGeometry
{
    public static float Motion(float previous, Vector3 change, float dt)
    {
        var travel = new Vector2(change.X, change.Z).Length();
        if (!float.IsFinite(travel) || travel > 2) return 0;
        // Fast attack at the start of a stride, slow release between animation steps.
        var target = Math.Clamp((travel / dt - 0.2f) / 4f, 0, 1);
        var rate = target > previous ? 60 : 9;
        return target + (previous - target) * MathF.Exp(-rate * dt);
    }

    public static Vector2 NeckAngles(Vector3 direction, float facing, Vector2 previous, float dt)
    {
        var yaw = MathF.IEEERemainder(MathF.Atan2(direction.X, direction.Z) - facing, MathF.Tau);
        // Keep looking over the same shoulder while crossing straight behind.
        if (MathF.Abs(yaw) > 2.65f && MathF.Abs(previous.X) > 0.025f)
            yaw = MathF.CopySign(yaw, previous.X);
        var pitch = MathF.Atan2(direction.Y, new Vector2(direction.X, direction.Z).Length());
        var target = new Vector2(Math.Clamp(yaw, -1.13f, 1.13f), Math.Clamp(pitch, -0.68f, 0.5f));
        return Vector2.Lerp(previous, target, 1 - MathF.Exp(-13 * dt));
    }

    public static Vector3 ClearHead(Vector3 eye, Vector3 pivot, Vector3 face, Vector3 ray, float radius,
        float moving = 0)
    {
        // Keep height independent of pitch. Looking down must not pull the eye into the chest.
        var flat = new Vector3(ray.X, 0, ray.Z);
        if (!(flat.LengthSquared() > 1e-6f) || !(radius > 0)) return eye;
        flat = Vector3.Normalize(flat);
        face.Y = 0;
        var alignment = face.LengthSquared() > 1e-6f ? Vector3.Dot(Vector3.Normalize(face), flat) : 0;
        // Preserve the configured eye position near straight ahead, then move around
        // the skull as the camera turns past the limits of the character's neck.
        var t = Math.Clamp((0.97f - alignment) / 0.92f, 0, 1);
        var offset = eye - pivot;
        var depth = Vector3.Dot(offset, flat);
        if (t == 0 && moving <= 0) return eye;
        var distance = MathF.Max(depth + moving, radius * t * t * (3 - 2 * t));
        return eye + flat * (distance - depth);
    }
}

internal sealed unsafe class PovFreeLook
{
    private nint owner;
    private uint entity;
    private Vector3 saved, focus;
    private Vector2 angles;
    private bool yielded;
    private float influence;

    public void Reset()
    {
        Release();
        yielded = false;
        influence = 0;
    }

    private void Release()
    {
        if (owner == 0) return;
        var local = Service.ObjectTable.LocalPlayer;
        if (local != null && local.Address == owner && local.EntityId == entity)
        {
            ref var look = ref ((Character*)owner)->LookAt;
            if (look.IsFacingCamera && (Vector3)look.CameraVector == focus)
            {
                look.IsFacingCamera = false;
                look.CameraVector = saved;
            }
        }
        owner = 0;
        angles = default;
    }

    public static (bool LeftDrag, bool RightDown, Vector2 Delta) ReadMouse()
    {
        var input = UIInputData.Instance();
        if (input == null || !input->CursorInputs.IsGameWindowFocused) return default;
        var drag = (MouseButtonFlags)input->CurrentMouseDragButtons;
        var held = input->CursorInputs.MouseButtonHeldFlags;
        var right = ((drag | held) & MouseButtonFlags.RBUTTON) != 0;
        var dragging = (drag & (MouseButtonFlags.LBUTTON | MouseButtonFlags.RBUTTON)) != 0;
        var delta = dragging ? new Vector2(-input->CursorInputs.DeltaX, -input->CursorInputs.DeltaY) : Vector2.Zero;
        return ((drag & MouseButtonFlags.LBUTTON) != 0 && !right, right, delta);
    }

    public float Update(nint actor, Vector3 head, Vector3 direction, float dt, bool trackView)
    {
        var conditions = Service.Condition;
        if (!trackView || conditions[ConditionFlag.Unconscious] ||
            conditions[ConditionFlag.Mounted] || conditions[ConditionFlag.InCombat])
        {
            Release();
            yielded = false;
        }
        else if (!yielded)
        {
            var local = Service.ObjectTable.LocalPlayer;
            if (local == null || local.Address != actor || !float.IsFinite(local.Rotation) ||
                !(direction.LengthSquared() > 1e-8f) || !float.IsFinite(direction.LengthSquared()))
            {
                Reset();
                return 0;
            }
            ref var look = ref ((Character*)actor)->LookAt;
            // TagAlong and the game can already own this gaze. Never overwrite their target.
            if (owner == 0 ? look.IsFacingCamera : owner != actor || entity != local.EntityId ||
                !look.IsFacingCamera || (Vector3)look.CameraVector != focus)
            {
                Release();
                yielded = true;
            }
            else
            {
                if (owner == 0)
                {
                    saved = look.CameraVector;
                    owner = actor;
                    entity = local.EntityId;
                }
                angles = PovGeometry.NeckAngles(direction, local.Rotation, angles, dt);
                var turn = Quaternion.CreateFromYawPitchRoll(local.Rotation + angles.X, -angles.Y, 0);
                focus = head + Vector3.Transform(Vector3.UnitZ * 4, turn);
                look.CameraVector = focus;
                look.IsFacingCamera = true;
            }
        }
        // Do not apply the same turn twice through the optional animated camera axes.
        influence = owner != 0 ? 1 : MathF.Max(0, influence - dt * 3);
        return influence;
    }
}
