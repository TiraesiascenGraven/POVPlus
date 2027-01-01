using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json;

namespace PovPlus.Immersive;

public readonly record struct PovEye(float Right, float Up, float Forward, float Near)
{
    internal Vector3 Offset => new(Right, Up, Forward);
}

// FOV profiles work even when skeleton tracking and immersive mode are off.
public sealed class PovMountFov
{
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<uint, float> Ground = new();
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<uint, float> Flight = new();

    internal uint Mount { get; private set; }
    internal bool Flying { get; private set; }
    private float? draft;
    private Dictionary<uint, float> Profiles => Flying ? Flight : Ground;
    internal bool Dirty => draft.HasValue;
    internal bool HasOverride => Mount != 0 && Profiles.ContainsKey(Mount);

    internal void Select(uint mount, bool flying)
    {
        flying &= mount != 0;
        if (Mount == mount && Flying == flying) return;
        Mount = mount;
        Flying = flying;
        Cancel();
    }

    internal float Resolve(float fallback)
    {
        if (Mount == 0) return fallback;
        if (draft.HasValue) return draft.Value;
        if (Flying && Flight.TryGetValue(Mount, out var air)) return air;
        return Ground.TryGetValue(Mount, out var ground) ? ground : fallback;
    }

    internal void Preview(float degrees) => draft = degrees;
    internal void Cancel() => draft = null;
    internal void Commit(float fallback)
    {
        if (Mount != 0) Profiles[Mount] = Resolve(fallback);
        Cancel();
    }

    internal void RemoveOverride()
    {
        if (Mount != 0) Profiles.Remove(Mount);
        Cancel();
    }
}

// Smooth seat animation in the mount's frame. World translation and rotation
// always come from the current draw transform, even on repeated render passes.
internal sealed class MountEyeFilter
{
    private nint owner;
    private Vector3 localEye, localPivot;
    private long lastValid;
    private bool sampled;

    public void Reset() => owner = 0;
    public bool CanReuse(nint mount, long now) => owner != 0 && owner == mount && now - lastValid <= 150;

    public void BeginFrame() => sampled = false;

    public bool Apply(nint mount, long now, Vector3 origin, Quaternion facing, float dt, float ms,
        bool valid, ref Vector3 eye, ref Vector3 pivot)
    {
        if (mount == 0 || !(facing.LengthSquared() is > .5f and < 1.5f) ||
            !float.IsFinite(origin.LengthSquared())) return false;
        facing = Quaternion.Normalize(facing);
        bool reuse = CanReuse(mount, now);
        if (!valid && !reuse) return false;
        if (valid && (!sampled || !reuse))
        {
            var inverse = Quaternion.Conjugate(facing);
            var target = Vector3.Transform(eye - origin, inverse);
            var center = Vector3.Transform(pivot - origin, inverse);
            if (!float.IsFinite(target.LengthSquared() + center.LengthSquared())) return false;
            var alpha = reuse && ms > 0 && Vector3.DistanceSquared(target, localEye) < 1f
                ? 1f - System.MathF.Exp(-1000f * dt / ms) : 1f;
            localEye = Vector3.Lerp(localEye, target, alpha);
            localPivot = Vector3.Lerp(localPivot, center, alpha);
            owner = mount;
            lastValid = now;
        }
        // A reused pose also counts as this frame's sample. A second render
        // pass must not advance the filter midway through the same frame.
        sampled = true;
        eye = origin + Vector3.Transform(localEye, facing);
        pivot = origin + Vector3.Transform(localPivot, facing);
        return true;
    }
}

// Only committed profiles are serialized. Camera settings elsewhere save automatically,
// so an in-progress edit must never share an object with the saved profiles.
public sealed class PovMountEyes
{
    public bool Enabled = true;
    public bool HideHead = true;
    public float SmoothingMs = 80f;
    public PovEye? Common;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<uint, PovEye> Overrides = new();
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<uint, PovEye> FlightOverrides = new();

    private uint mount;
    private bool editCommon;
    private PovEye? draft;

    internal bool Flying { get; private set; }
    private Dictionary<uint, PovEye> CurrentProfiles => Flying ? FlightOverrides : Overrides;
    internal bool EditingCommon => mount == 0 || editCommon;
    internal bool Dirty => draft.HasValue;
    internal bool HasOverride => mount != 0 && CurrentProfiles.ContainsKey(mount);

    internal void Select(uint id, PovEye walking, bool inFlight = false)
    {
        Common ??= walking;
        var flying = id != 0 && inFlight;
        if (mount == id && Flying == flying) return;
        mount = id;
        Flying = flying;
        Cancel();
    }

    internal void Cancel()
    {
        draft = null;
        editCommon = false;
    }

    internal void EditCommon(bool common)
    {
        draft = null;
        editCommon = common && !Flying;
    }

    // Keep the original ground keys. An absent flight entry follows subsequent
    // ground edits, including removal of the mount's individual ground profile.
    internal PovEye EditingValue
    {
        get
        {
            if (draft is { } preview) return preview;
            if (Flying && FlightOverrides.TryGetValue(mount, out var air)) return air;
            if (!EditingCommon && Overrides.TryGetValue(mount, out var ground)) return ground;
            return Common.GetValueOrDefault();
        }
    }

    internal PovEye Resolve(PovEye walking) => mount == 0 || !Enabled ? walking : EditingValue;

    internal void Preview(PovEye value) => draft = value;

    internal void Commit()
    {
        var value = EditingValue;
        if (EditingCommon) Common = value;
        else CurrentProfiles[mount] = value;
        Cancel();
    }

    internal void RemoveOverride()
    {
        if (mount != 0) CurrentProfiles.Remove(mount);
        Cancel();
    }
}
