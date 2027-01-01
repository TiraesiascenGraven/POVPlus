using System;
using System.Numerics;

namespace PovPlus.Immersive;

// Seed once from the visible view. Only user input changes the world angles afterwards.
internal sealed class PovHeading
{
    private Vector2 heading;
    public bool Active { get; private set; }
    public Quaternion Orientation { get; private set; } = Quaternion.Identity;
    public Vector3 Direction => Vector3.Transform(Vector3.UnitZ, Orientation);

    public void Reset() => Active = false;

    public static Vector2 InputRadians(Vector2 mouse, Vector2 rate, float dt, float sensitivity, float speed)
        => (mouse * Math.Clamp(sensitivity, 0.01f, 1f) +
            rate * (dt * Math.Clamp(speed, 30f, 720f))) * (MathF.PI / 180f);

    public void Seed(Vector3 forward)
    {
        if (Active) return;
        var flat = new Vector2(forward.X, forward.Z).Length();
        if (!(flat > 1e-6f) || !float.IsFinite(flat + forward.Y)) return;
        heading = new(MathF.Atan2(forward.X, forward.Z), MathF.Atan2(forward.Y, flat));
        Active = true;
        Turn(Vector2.Zero);
    }

    public void Turn(Vector2 radians)
    {
        if (!Active || !float.IsFinite(radians.X + radians.Y)) return;
        heading.X = MathF.IEEERemainder(heading.X + radians.X, MathF.Tau);
        heading.Y = Math.Clamp(heading.Y + radians.Y, -1.569f, 1.569f);
        Orientation = Quaternion.CreateFromYawPitchRoll(heading.X, -heading.Y, 0);
    }

    // A held left button can keep native DirH fixed while the actor turns.
    // Using DirH here would keep applying the same turn even after alignment.
    public static Vector2 RelativeInput(Vector2 axes, float viewYaw, float actorYaw)
    {
        if (axes.LengthSquared() > 1) axes = Vector2.Normalize(axes);
        var (sin, cos) = MathF.SinCos(viewYaw - actorYaw);
        return new(axes.X * cos + axes.Y * sin, axes.Y * cos - axes.X * sin);
    }
}
