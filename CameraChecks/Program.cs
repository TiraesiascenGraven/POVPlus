using System;
using System.Numerics;
using Newtonsoft.Json;
using PovPlus.Immersive;

static void Check(bool passed, string scenario)
{
    if (!passed) throw new InvalidOperationException(scenario);
}

var walking = new PovEye(0, 0, .1f, .08f);
var common = walking with { Forward = .2f };
var ground = common with { Near = .17f };
var flight = ground with { Up = .3f };
var eyes = new PovMountEyes { Common = common };
eyes.Select(1, walking);
Check(eyes.Resolve(walking) == common, "shared mount profile");
eyes.Preview(ground);
var reloaded = JsonConvert.DeserializeObject<PovMountEyes>(JsonConvert.SerializeObject(eyes))!;
reloaded.Select(1, walking);
Check(reloaded.Resolve(walking) == common, "preview never persisted");
eyes.Commit();
eyes.Select(1, walking, true);
Check(eyes.Resolve(walking) == ground, "flight inherits ground");
eyes.Preview(flight);
eyes.Commit();
eyes = JsonConvert.DeserializeObject<PovMountEyes>(JsonConvert.SerializeObject(eyes))!;
eyes.Select(1, walking, true);
Check(eyes.Resolve(walking) == flight, "saved flight profile");
eyes.RemoveOverride();
Check(eyes.Resolve(walking) == ground, "remove flight override");
eyes.Preview(flight);
eyes.Select(2, walking);
Check(!eyes.Dirty && eyes.Resolve(walking) == common, "mount change cancels preview");
eyes.Select(0, walking);
Check(eyes.Resolve(walking) == walking, "on foot");

var fov = new PovMountFov();
fov.Select(1, false);
fov.Preview(65);
fov.Commit(45);
fov.Select(1, true);
Check(fov.Resolve(45) == 65, "flight FOV inheritance");
fov.Preview(75);
fov.Commit(45);
Check(fov.Resolve(45) == 75, "flight FOV");
fov.RemoveOverride();
Check(fov.Resolve(45) == 65, "restore ground FOV");
fov.Select(2, false);
Check(fov.Resolve(45) == 45, "default FOV");

var heading = new PovHeading();
heading.Seed(Vector3.UnitZ);
heading.Turn(new(MathF.PI / 2, 0));
heading.Seed(-Vector3.UnitZ);
Check(Vector3.Distance(heading.Direction, Vector3.UnitX) < .0001f, "ignore actor turn");
for (int i = 0; i < 8; i++)
{
    float yaw = i * MathF.PI / 4;
    var axes = new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)) * .7f;
    var relative = PovHeading.RelativeInput(axes, MathF.PI / 2, 0);
    Check(Vector2.Distance(relative, new(axes.Y, -axes.X)) < .0001f, "quarter turn");
    Check(Vector2.Distance(PovHeading.RelativeInput(axes, yaw, yaw), axes) < .0001f, "aligned");
}

var filter = new MountEyeFilter();
var eye = Vector3.UnitY;
var pivot = Vector3.Zero;
Check(filter.Apply(1, 0, pivot, Quaternion.Identity, .016f, 80, true, ref eye, ref pivot), "seat sample");
filter.BeginFrame();
Check(filter.Apply(1, 16, Vector3.UnitZ, Quaternion.Identity, .016f, 80, false, ref eye, ref pivot)
    && eye == Vector3.UnitY + Vector3.UnitZ, "no world-space lag during a missing pose");
Check(!filter.CanReuse(2, 16) && !filter.CanReuse(1, 200), "stale sample rejected");
Console.WriteLine("Camera checks passed.");
