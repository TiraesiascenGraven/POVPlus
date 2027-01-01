using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using HkQuaternion = FFXIVClientStructs.Havok.Common.Base.Math.Quaternion.hkQuaternionf;

namespace PovPlus.Immersive;

public sealed class PovSettings
{
    public bool Enabled, ThirdPerson, GPose;
    public bool OverrideFov;
    public float FovDegrees = 45;
    public PovMountFov MountFov = new();
    public bool Body = true, Follow = true;
    public bool HideHeadOnFoot = true;
    public bool CombatEnabled = true, FollowLockOn = true;
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public PovMountEyes MountEyes = new();
    internal PovEye WalkingEye => new(Right, Up, Forward, Near);
    internal PovEye ActiveEye => MountEyes.Resolve(WalkingEye);
    public bool LeftLook = true, AvoidHead = true;
    public bool KeepHeading = true;
    public float MouseSensitivity = 0.15f, TurnSpeed = 180f;
    public bool ViewRelativeMovement = true;
    public bool CrosshairMode;
    public int AimAssistPixels = 32;
    public float HeadClearance = 0.23f;
    public float MoveClearance = 0.09f;
    public bool ShowEye;
    public string Bone = "j_kao";
    public float Right, Up = 0.06f, Forward = 0.14f, Near = 0.08f;
    public bool Yaw, Pitch, Roll;
    public float YawMs = 100, PitchMs = 120, RollMs = 160, BlendMs = 180;
    public float Tilt;
}

// Only the index and rest orientation survive a frame. Never retain a pose pointer.
internal sealed unsafe class PovPose
{
    private nint skeleton;
    private string? name;
    private int index;
    private Quaternion inverseRest;
    private Vector3 angles;
    private bool initialized;
    public Vector3 Pivot { get; private set; }
    public Vector3 Face { get; private set; }
    public float Scale { get; private set; }
    public bool IsHead => string.Equals(name, "j_kao", StringComparison.OrdinalIgnoreCase);

    public void Clear()
    {
        skeleton = 0;
        initialized = false;
    }

    private static Quaternion Read(HkQuaternion q) => new(q.X, q.Y, q.Z, q.W);

    public bool Locate(GameObject* actor, PovSettings options, out Vector3 anchor, out Quaternion delta)
    {
        anchor = default;
        delta = Quaternion.Identity;
        var draw = actor->DrawObject;
        if (draw == null || draw->GetObjectType() != FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType.CharacterBase) return false;
        var rig = ((CharacterBase*)draw)->Skeleton;
        if (rig == null || rig->PartialSkeletonCount == 0 || rig->PartialSkeletons == null) return false;
        var pose = rig->PartialSkeletons->GetHavokPose(0);
        if (pose == null || pose->Skeleton == null || pose->ModelPose.Data == null || pose->ModelInSync == 0)
            return false;

        var def = pose->Skeleton;
        var count = def->Bones.Length;
        if (count is < 1 or > 2048 || def->Bones.Data == null || def->ReferencePose.Data == null ||
            def->ParentIndices.Data == null || def->ReferencePose.Length < count || def->ParentIndices.Length < count)
            return false;

        var requested = string.IsNullOrWhiteSpace(options.Bone) ? "j_kao" : options.Bone;
        if (skeleton != (nint)def || name != requested)
        {
            initialized = false;
            skeleton = (nint)def;
            name = requested;
            index = -1;
            for (var i = 0; i < count; ++i)
            {
                if (!string.Equals(def->Bones.Data[i].Name.String, name, StringComparison.OrdinalIgnoreCase)) continue;
                // Reference transforms are parent-relative, animated transforms are model-relative.
                var rest = Quaternion.Identity;
                var parent = i;
                for (var depth = 0; parent >= 0 && depth < 128; depth++)
                {
                    if (parent >= count) return false;
                    rest = Read(def->ReferencePose.Data[parent].Rotation) * rest;
                    parent = def->ParentIndices.Data[parent];
                }
                if (parent >= 0 || !(rest.LengthSquared() is > 0.5f and < 1.5f)) return false;
                inverseRest = Quaternion.Conjugate(Quaternion.Normalize(rest));
                index = i;
                break;
            }
        }
        if (index < 0 || index >= count || index >= pose->ModelPose.Length) return false;
        var bone = pose->ModelPose.Data[index];
        var root = rig->Transform;
        var local = new Vector3(bone.Translation.X, bone.Translation.Y, bone.Translation.Z);
        var scale = new Vector3(root.Scale.X, root.Scale.Y, root.Scale.Z);
        var facing = new Quaternion(root.Rotation.X, root.Rotation.Y, root.Rotation.Z, root.Rotation.W);
        delta = Quaternion.Normalize(Read(bone.Rotation) * inverseRest);
        var offset = options.ActiveEye.Offset;
        offset = Vector3.Clamp(offset, new(-1), new(1));
        var origin = new Vector3(root.Position.X, root.Position.Y, root.Position.Z);
        var pivot = origin + Vector3.Transform(local * scale, facing);
        var face = Vector3.Transform(Vector3.UnitZ, facing * delta);
        var size = MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Z));
        anchor = origin + Vector3.Transform((local + Vector3.Transform(offset, delta)) * scale, facing);
        if (!(Vector3.DistanceSquared(anchor, actor->Position) < 400) ||
            !float.IsFinite(pivot.LengthSquared() + face.LengthSquared() + size)) return false;
        Pivot = pivot;
        Face = face;
        Scale = size;
        return true;
    }

    public bool Sample(GameObject* actor, PovSettings options, float dt,
        out Vector3 anchor, out Quaternion rotation)
    {
        rotation = Quaternion.Identity;
        if (!Locate(actor, options, out anchor, out var delta)) return false;
        var front = Vector3.Transform(Vector3.UnitZ, delta);
        var side = Vector3.Transform(Vector3.UnitX, delta);
        var up = Vector3.Transform(Vector3.UnitY, delta);
        var target = new Vector3(MathF.Atan2(front.X, front.Z), -MathF.Asin(Math.Clamp(front.Y, -1, 1)),
            MathF.Atan2(side.Y, up.Y));
        if (!initialized) angles = target;
        initialized = true;
        angles.X = Ease(angles.X, target.X, dt, options.YawMs);
        angles.Y = Ease(angles.Y, target.Y, dt, options.PitchMs);
        angles.Z = Ease(angles.Z, target.Z, dt, options.RollMs);
        rotation = Quaternion.CreateFromYawPitchRoll(options.Yaw ? angles.X : 0,
            options.Pitch ? angles.Y : 0, options.Roll ? angles.Z : 0);
        return float.IsFinite(rotation.LengthSquared());
    }

    private static float Ease(float current, float target, float dt, float milliseconds)
    {
        var difference = MathF.IEEERemainder(target - current, MathF.Tau);
        var amount = milliseconds <= 0 ? 1 : 1 - MathF.Exp(-1000 * dt / milliseconds);
        return MathF.IEEERemainder(current + difference * amount, MathF.Tau);
    }
}
