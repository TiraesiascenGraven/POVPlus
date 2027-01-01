using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace PovPlus.Immersive;

internal sealed unsafe class PovCrosshair : IDisposable
{
    private const MouseButtonFlags Buttons = MouseButtonFlags.LBUTTON | MouseButtonFlags.RBUTTON;
    private Hook<MouseDevice.Delegates.Update>? update;
    private nint device;
    private long expires;
    private MouseButtonFlags pressed, down;
    private bool restoreCursor, typing;
    private Aim? aim;
    private long nextScan;
    private readonly record struct Aim(ulong Id, int X, int Y, bool Assisted);
    private Vector2 delta;
    public bool Active { get; private set; }
    public bool Failed { get; private set; }

    public void Release()
    {
        Active = false;
        pressed = down = MouseButtonFlags.None;
        aim = null;
        nextScan = 0;
        delta = default;
        if (!restoreCursor) return;
        restoreCursor = false;
        var stage = AtkStage.Instance();
        if (stage != null) stage->AtkCursor.SetVisible(true);
    }

    public void Dispose()
    {
        Release();
        update?.Dispose();
        update = null;
        Failed = false;
    }

    private static bool TextInputActive()
    {
        var module = FFXIVClientStructs.FFXIV.Client.UI.RaptureAtkModule.Instance();
        return module != null && module->AtkModule.IsTextInputActive();
    }

    public Vector2 Tick(bool enabled)
    {
        if (!enabled || Failed || Plugin.P.CameraMenuOpen || typing ||
            Service.KeyState[VirtualKey.MENU] || TextInputActive() ||
            Service.Condition.Any(ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent,
                ConditionFlag.OccupiedSummoningBell, ConditionFlag.Occupied33))
        {
            Release();
            return default;
        }
        try
        {
            var input = UIInputData.Instance();
            var manager = InputDeviceManager.Instance();
            var mouse = manager == null ? null : manager->MouseDevice;
            var stage = AtkStage.Instance();
            if (mouse == null || stage == null || input == null || !input->CursorInputs.IsGameWindowFocused ||
                (!Active && (input->CursorInputs.MouseButtonHeldFlags & Buttons) != 0))
            {
                Release();
                return default;
            }
            if (update == null)
            {
                if (MouseDevice.MemberFunctionPointers.ScheduleCursorMove == null ||
                    AtkCursor.MemberFunctionPointers.SetVisible == null ||
                    TargetSystem.MemberFunctionPointers.GetMouseOverObject == null)
                    throw new InvalidOperationException("Crosshair input unavailable");
                update = Service.GameInteropProvider.HookFromAddress<MouseDevice.Delegates.Update>(
                    (nint)mouse->VirtualTable->Update, UpdateMouse);
                update.Enable();
            }
            device = (nint)mouse;
            expires = Environment.TickCount64 + 200;
            Active = true;
            if (stage->AtkCursor.IsVisible)
            {
                restoreCursor = true;
                stage->AtkCursor.SetVisible(false);
            }
            var result = delta;
            delta = default;
            return result;
        }
        catch (Exception e)
        {
            Fail(e);
            return default;
        }
    }

    private void Fail(Exception e)
    {
        Failed = true;
        Release();
        Service.Log.Warning(e, "Crosshair suspended");
    }

    private void UpdateMouse(MouseDevice* mouse, float seconds)
    {
        update!.Original(mouse, seconds);
        if (!Active || device != (nint)mouse || Environment.TickCount64 > expires) return;
        try
        {
            var data = mouse->GetData();
            var screen = Device.Instance();
            if (data == null || !data->IsGameWindowFocused || screen == null || screen->Width == 0 || screen->Height == 0) return;
            // Consume the physical delta before the game routes buttons to UI,
            // nameplates or camera drag. Leave the wheel and extra buttons alone.
            delta += new Vector2(-data->DeltaX, -data->DeltaY);
            pressed |= data->MouseButtonPressedFlags & Buttons & ~down;
            down = data->MouseButtonHeldFlags & Buttons;
            data->MouseButtonHeldFlags &= ~Buttons;
            data->MouseButtonPressedFlags &= ~Buttons;
            data->MouseButtonReleasedFlags &= ~Buttons;
            data->MouseButtonHeldThrottledFlags &= ~Buttons;
            MouseDevice.ScheduleCursorMove((int)screen->Width / 2, (int)screen->Height / 2);
        }
        catch (Exception e) { Fail(e); }
    }

    private static readonly Vector2[] Probes = BuildProbes();

    private static Vector2[] BuildProbes()
    {
        // Probe from the center out. Stagger the rings to cover narrow targets.
        var points = new Vector2[24];
        int index = 0;
        for (int ring = 1; ring <= 2; ring++)
        {
            int count = ring * 8;
            for (int i = 0; i < count; i++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * (i + (ring == 1 ? .25f : 0)) / count);
                points[index++] = new Vector2(cos, sin) * (ring * .5f);
            }
        }
        return points;
    }

    private static GameObject* Hit(TargetSystem* targets, Camera* camera, nint player, int x, int y)
    {
        var hit = targets->GetMouseOverObject(x, y, &targets->TargetableObjectsOnScreen, camera);
        return hit != null && (nint)hit != player && hit->GetIsTargetable() ? hit : null;
    }

    private Aim? Scan(Camera* camera, nint player, Device* screen)
    {
        var targets = TargetSystem.Instance();
        if (targets == null) return null;
        int x = (int)screen->Width / 2, y = (int)screen->Height / 2;
        var direct = Hit(targets, camera, player, x, y);
        if (direct != null) return new Aim(direct->GetGameObjectId().Id, x, y, false);
        var radius = Math.Clamp(Plugin.P.Configuration.Immersive.AimAssistPixels, 0, 96);
        if (radius == 0) return null;
        // Keep the central test frame-accurate. Limit the cost of empty-space scans.
        var now = Environment.TickCount64;
        if (now < nextScan)
        {
            if (aim is not { Assisted: true } last) return null;
            var previous = Hit(targets, camera, player, last.X, last.Y);
            return previous != null && previous->GetGameObjectId().Id == last.Id ? last : null;
        }
        nextScan = now + 33;
        foreach (var point in Probes)
        {
            int dx = (int)MathF.Round(point.X * radius), dy = (int)MathF.Round(point.Y * radius);
            if (dx * dx + dy * dy > radius * radius)
            {
                if (Math.Abs(dx) > Math.Abs(dy)) dx -= Math.Sign(dx);
                else dy -= Math.Sign(dy);
            }
            var hit = Hit(targets, camera, player, x + dx, y + dy);
            if (hit != null) return new Aim(hit->GetGameObjectId().Id, x + dx, y + dy, true);
        }
        return null;
    }

    // Revalidate the displayed candidate before acting. Do not retain a native
    // object pointer or substitute a different nearby object on click.
    public void Pick(Camera* camera, nint player)
    {
        var click = pressed;
        pressed = MouseButtonFlags.None;
        if (!Active || click == MouseButtonFlags.None) return;
        try
        {
            if (camera->ZoomMode != CameraZoomMode.FirstPerson ||
                Service.KeyState[VirtualKey.MENU] || Plugin.P.CameraMenuOpen) return;
            if ((click & MouseButtonFlags.RBUTTON) != 0)
            {
                Service.TargetManager.SoftTarget = null;
                Service.TargetManager.Target = null;
                return;
            }
            if (aim is not { } shown) return;
            var targets = TargetSystem.Instance();
            if (targets == null) return;
            var hit = Hit(targets, camera, player, shown.X, shown.Y);
            if (hit == null || hit->GetGameObjectId().Id != shown.Id) return;
            var obj = Service.ObjectTable.CreateObjectReference((nint)hit);
            if (obj is { IsTargetable: true }) Service.TargetManager.Target = obj;
        }
        catch (Exception e) { Fail(e); }
    }

    public void Draw(Camera* camera, nint player)
    {
        typing = ImGui.GetIO().WantTextInput;
        if (!Active) return;
        var screen = Device.Instance();
        try
        {
            aim = camera != null && screen != null && screen->Width > 0 && screen->Height > 0
                ? Scan(camera, player, screen) : null;
        }
        catch (Exception e) { Fail(e); return; }
        var viewport = ImGui.GetMainViewport();
        var center = viewport.Pos + viewport.Size * .5f;
        var size = MathF.Max(8, ImGui.GetFontSize() * .48f);
        var draw = ImGui.GetForegroundDrawList();
        uint color = aim == null ? 0xFFFFFFFFu : aim.Value.Assisted ? 0xFF49CAFFu : 0xFF80FF57u;
        if (aim is { Assisted: true } target)
        {
            var dot = viewport.Pos + viewport.Size * new Vector2(target.X / (float)screen->Width, target.Y / (float)screen->Height);
            draw.AddCircleFilled(dot, 4, 0xDF000000);
            draw.AddCircleFilled(dot, 2.5f, color);
        }
        void Arm(Vector2 axis)
        {
            var start = center + axis * (size * .24f);
            var end = center + axis * size;
            draw.AddLine(start, end, 0xDF000000, 4);
            draw.AddLine(start, end, color, 2);
        }
        Arm(Vector2.UnitX);
        Arm(-Vector2.UnitX);
        Arm(Vector2.UnitY);
        Arm(-Vector2.UnitY);
    }
}
