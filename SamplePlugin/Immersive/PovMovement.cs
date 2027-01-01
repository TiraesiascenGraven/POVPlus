using System;
using System.Numerics;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using System.Runtime.InteropServices;

namespace PovPlus.Immersive;

// Reuse the game's walking input after key bindings, stick calibration and dead zones.
// Do not generate movement from raw keys or touch character coordinates.
internal sealed unsafe class PovMovement : IDisposable
{
    private const string WalkSignature = "E8 ?? ?? ?? ?? 80 7B 3E 00 48 8D 3D";
    private const string InputEnabledSignature1 = "E8 ?? ?? ?? ?? 84 C0 75 10 38 43 3C";
    private const string InputEnabledSignature2 = "E8 ?? ?? ?? ?? 84 C0 75 03 88 47 3F";
    private delegate void WalkDelegate(void* self, float* left, float* forward, float* turn,
        byte* strafe, byte* unknown, byte additive);
    private delegate byte InputEnabledDelegate(void* self);

    private static InputEnabledDelegate? TryGetDelegate(string signature) =>
        Service.SigScanner.TryScanText(signature, out var address) && address != 0
            ? Marshal.GetDelegateForFunctionPointer<InputEnabledDelegate>(address) : null;

    private Hook<WalkDelegate>? hook;
    private InputEnabledDelegate? enabled1, enabled2;
    private nint camera, actor;
    private long expires;
    public bool Failed { get; private set; }

    public void Suspend() => camera = 0;

    internal static bool Locked(CameraControlMode mode) =>
        mode is CameraControlMode.LockonFirstPerson or CameraControlMode.LockonUnk6;

    internal static bool Supports(CameraControlMode mode) =>
        mode is CameraControlMode.FirstPerson or CameraControlMode.FirstPersonUnk || Locked(mode);

    // Mouse delta is already a displacement. Only stick and keyboard are rates.
    public static Vector2 CameraInput(Vector2 mouse, float dt, PovSettings settings, out bool reset)
    {
        reset = false;
        var input = UIInputData.Instance();
        if (input == null || !input->CursorInputs.IsGameWindowFocused) return default;
        static float Sign(string key) =>
            Service.GameConfig.UiControl.TryGetUInt(key, out var reverse) && reverse != 0 ? -1 : 1;
        if (mouse != Vector2.Zero)
            mouse *= new Vector2(Sign("MouseFpsXReverse"), Sign("MouseFpsYReverse"));
        var rate = Vector2.Zero;
        if (InputData.MemberFunctionPointers.IsInputIdDown != null)
        {
            reset = InputData.MemberFunctionPointers.IsInputIdPressed != null && input->IsInputIdPressed(InputId.CAMERA_RESET);
            if (input->IsInputIdDown(InputId.CAMERA_LEFT)) rate.X++;
            if (input->IsInputIdDown(InputId.CAMERA_RIGHT)) rate.X--;
            if (input->IsInputIdDown(InputId.CAMERA_UP)) rate.Y++;
            if (input->IsInputIdDown(InputId.CAMERA_DOWN)) rate.Y--;
        }
        ref var pad = ref input->GamepadInputs;
        if ((pad.RightStickX != 0 || pad.RightStickY != 0) &&
            Camera.MemberFunctionPointers.GetCameraInputSource != null &&
            Camera.GetCameraInputSource() == CameraInputSource.Analog)
        {
            var stick = new Vector2(pad.RightStickLeft - pad.RightStickRight, pad.RightStickUp - pad.RightStickDown);
            if (stick.LengthSquared() > 1) stick = Vector2.Normalize(stick);
            rate += stick * new Vector2(Sign("PadFpsXReverse"), Sign("PadFpsYReverse"));
        }
        return PovHeading.InputRadians(mouse, rate, dt, settings.MouseSensitivity, settings.TurnSpeed);
    }

    public void Enable(Camera* cam, nint player)
    {
        if (Failed) return;
        if (hook == null)
        {
            try
            {
                enabled1 = TryGetDelegate(InputEnabledSignature1);
                enabled2 = TryGetDelegate(InputEnabledSignature2);
                if (enabled1 == null || enabled2 == null || InputData.MemberFunctionPointers.IsInputIdDown == null)
                    throw new InvalidOperationException("Movement state unavailable");
                hook = Service.GameInteropProvider.HookFromSignature<WalkDelegate>(
                    WalkSignature, Walk);
                hook.Enable();
            }
            catch (Exception e)
            {
                Failed = true;
                Service.Log.Warning(e, "View-relative movement unavailable. Keeping native input.");
                return;
            }
        }
        actor = player;
        camera = (nint)cam;
        expires = Environment.TickCount64 + 200;
    }

    private void Walk(void* self, float* left, float* forward, float* turn, byte* strafe, byte* other, byte additive)
    {
        hook!.Original(self, left, forward, turn, strafe, other, additive);
        if (camera == 0 || additive != 0 || self == null || left == null || forward == null ||
            turn == null || Environment.TickCount64 > expires || (*left == 0 && *forward == 0 && *turn == 0)) return;
        try
        {
            var manager = CameraManager.Instance();
            var cam = manager == null ? null : manager->Camera;
            var control = Control.Instance();
            if (cam == null || (nint)cam != camera || control == null || (nint)control->LocalPlayer != actor ||
                cam->ZoomMode != CameraZoomMode.FirstPerson || cam->IsEventCameraAutoControl ||
                !Supports(cam->ControlMode) ||
                enabled1!(self) == 0 || enabled2!(self) == 0) return;

            var input = UIInputData.Instance();
            if (input == null) return;
            var side = (input->IsInputIdDown(InputId.MOVE_LEFT) ? 1 : 0) -
                       (input->IsInputIdDown(InputId.MOVE_RIGHT) ? 1 : 0);
            ref var pad = ref input->GamepadInputs;
            if (side == 0 && !input->IsInputIdDown(InputId.MOVE_FORE) && !input->IsInputIdDown(InputId.MOVE_BACK)
                && !input->IsInputIdDown(InputId.MOVE_STRIFE_L) && !input->IsInputIdDown(InputId.MOVE_STRIFE_R)
                && pad.LeftStickX == 0 && pad.LeftStickY == 0) return;

            // A/D may be bound to turn rather than strafe in standard controls.
            var convertTurn = side != 0 && *turn != 0;
            var axes = new Vector2(convertTurn ? side : *left, *forward);
            if (!(axes.LengthSquared() > 1e-8f) || !float.IsFinite(axes.LengthSquared())) return;
            if (!ImmersiveCamera.TryMovementYaw(out var yaw)) return;
            // The first-person walk handler applies the input angle to the actor.
            // Read it here, after any previous step or skill changed the facing.
            var facing = control->LocalPlayer->Rotation;
            if (!float.IsFinite(facing)) return;
            var mapped = PovHeading.RelativeInput(axes, yaw, facing);
            *left = mapped.X;
            *forward = mapped.Y;
            if (convertTurn) *turn = 0;
        }
        catch (Exception e)
        {
            Suspend();
            Failed = true;
            Service.Log.Warning(e, "View-relative movement suspended");
        }
    }

    public void Dispose()
    {
        Suspend();
        hook?.Dispose();
        hook = null;
        Failed = false;
    }
}
