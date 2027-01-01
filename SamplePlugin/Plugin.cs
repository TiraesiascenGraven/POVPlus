using Dalamud.Game.Command;
using Dalamud.Hooking;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Common.Math;
using PovPlus.Windows;

namespace PovPlus
{
    public class Plugin : IDalamudPlugin
    {
        // Core Parts
        public Configuration Configuration { get; init; }
        internal static Plugin P = null!;
        private TickManager tickManager = new TickManager();

        // UI
        public readonly WindowSystem WindowSystem = new("SamplePlugin");
        private ConfigWindow ConfigWindow { get; init; }
        private MainWindow MainWindow { get; init; }

        internal bool CameraMenuOpen => MainWindow.IsOpen || ConfigWindow.IsOpen;
        internal bool ImmersiveActive { get; private set; }

        // Hooks (Thingies the plugin intercepts I think?)
        public Hook<CameraBase.Delegates.ShouldDrawGameObject>? Hook_DrawGameObject { get; init; }

        // Text Command 
        private const string CommandName = "/pov";

        // -------------------------------------------------------------------------------------------------------------------------------------------
        // -------------------------------------------------------------------------------------------------------------------------------------------
        // -------------------------------------------------------------------------------------------------------------------------------------------

        // Initialization Stuff in here 
        public unsafe Plugin(IDalamudPluginInterface pluginInterface)
        {
            // Reference to the plugin root for larger calls - find better way of doing this, feels needless?
            P = this;

            // NOT Sure they were here when I got here, I assume one creates the Service.cs
            pluginInterface.Create<Service>();
            pluginInterface.Create<DalamudApi>();

            // Loads the Config Data 
            Configuration = Service.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

            // Initializes the Windows / UI
            ConfigWindow = new ConfigWindow(this);
            MainWindow = new MainWindow(this);
            WindowSystem.AddWindow(ConfigWindow);
            WindowSystem.AddWindow(MainWindow);

            // List of all Help Commands listed on the Plugin Installer
            Service.CommandManager.AddHandler("/pov", new CommandInfo(OnCommand)
            {
                HelpMessage = "Opens the Settings"
            });

            Service.CommandManager.AddHandler("/pov toggle", new CommandInfo(OnCommand)
            {
                HelpMessage = "Turns the mod Off / On"
            });

            // "Tell the UI system that we want our windows to be drawn throught he window system"
            Service.PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
            Service.PluginInterface.UiBuilder.Draw += DrawOverlay;

            // "This adds a button to the plugin installer entry of this plugin which allows"
            // "toggling the display status of the configuration ui"
            Service.PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;

            // "Adds another button doing the same but for the main ui of the plugin"
            Service.PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;

            // Hooks onto the Dissapearing Body when camera is too close
            Hook_DrawGameObject = Service.GameInteropProvider.HookFromAddress<CameraBase.Delegates.ShouldDrawGameObject>(CameraBase.MemberFunctionPointers.ShouldDrawGameObject, ShouldDrawGameObjectDetour);
            Hook_DrawGameObject.Enable(); 

            // Initializes the Plugin
            Service.Framework.RunOnFrameworkThread(Initialize);



        }


        // Keep the legacy visibility policy only while the legacy camera owns the hook.
        public unsafe bool ShouldDrawGameObjectDetour(CameraBase* thisPtr, GameObject* gameObject, Vector3* sceneCameraPos, Vector3* lookAtVector)
        {
            if (!ImmersiveActive) return true;
            return Immersive.ImmersiveCamera.ShouldDraw(thisPtr, gameObject)
                || Hook_DrawGameObject!.Original(thisPtr, gameObject, sceneCameraPos, lookAtVector);
        }

        // All logic handled in here every tick
        private void Tick(object framework)
        {
            var settings = Configuration.Immersive;
            var requested = settings.Enabled && Configuration.Setting_ModEnabled;
            if (requested != ImmersiveActive)
            {
                if (requested)
                {
                    POVCameraFunctionality.DisablePOVCamera();
                    tickManager.CameraState_BEFORE = 0;
                    ImmersiveActive = true;
                    if (!Hook_DrawGameObject!.IsEnabled) Hook_DrawGameObject.Enable();
                }
                else
                {
                    StopImmersive();
                }
            }
            if (!ImmersiveActive && Configuration.Setting_ModEnabled && !legacyReady && !legacyFailed)
            {
                // An outdated classic camera binding must not prevent immersive mode from starting.
                try
                {
                    POVCameraFunctionality.Initialize();
                    legacyReady = true;
                }
                catch (System.Exception ex)
                {
                    legacyFailed = true;
                    Service.Log.Error(ex, "Classic camera unavailable. Immersive mode is still available.");
                }
            }
            if (ImmersiveActive)
                Immersive.ImmersiveCamera.Tick(settings, Service.Framework.UpdateDelta.TotalSeconds);
            if (ImmersiveActive || legacyReady) tickManager.TickUpdate();
        }

        private void DrawOverlay()
        {
            if (ImmersiveActive) Immersive.ImmersiveCamera.DrawEye();
        }

        private void StopImmersive()
        {
            if (!ImmersiveActive) return;
            Hook_DrawGameObject!.Disable();
            Immersive.ImmersiveCamera.Stop();
            Configuration.Immersive.MountEyes.Cancel();
            Configuration.Immersive.MountFov.Cancel();
            tickManager.CameraState_BEFORE = 0;
            ImmersiveActive = false;
        }

        // Handles when the plugin is disabled / Turned off
        public void Dispose()
        {
            // Unregister all actions to not leak anythign during disposal of plugin
            disposed = true;
            Service.Framework.Update -= Tick;
            StopImmersive();
            Service.PluginInterface.UiBuilder.Draw -= DrawOverlay;
            Service.PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
            Service.PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;
            Service.PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;

            WindowSystem.RemoveAllWindows();

            ConfigWindow.Dispose();
            MainWindow.Dispose();

            Service.CommandManager.RemoveHandler(CommandName);
            Service.CommandManager.RemoveHandler("/pov toggle");


            // Do not forget to dispose the hook
            Hook_DrawGameObject?.Disable();
            Hook_DrawGameObject?.Dispose();

            if (legacyReady) POVCameraFunctionality.Dispose();

            Service.Log.Information($"POV+ : DISPOSING / TURNING PLUGIN OFF");        
        }

        // Handles Text Commands
        private void OnCommand(string command, string args)
        {
            //Switch on Arg
            switch (args.ToLowerInvariant())
            {
                case "": MainWindow.Toggle(); break;
                case "toggle":
                    Plugin.P.Configuration.Setting_ModEnabled = !Plugin.P.Configuration.Setting_ModEnabled;break;
            }
        }

        // Opens / Closes the windows
        public void ToggleConfigUi() => ConfigWindow.Toggle();
        public void ToggleMainUi() => MainWindow.Toggle();

        // Initializes Everything for my logic
        public bool Initiated = false;
        private bool disposed, legacyReady, legacyFailed;
        private unsafe void Initialize()
        {
            if (!disposed && !Initiated)
            {
                Hook_DrawGameObject!.Disable();
                Initiated = true;
                //HidePlayerBody.Initialize();
                Service.Framework.Update += Tick;
                Service.Log.Information($"INITIALIZED");
            }
        }
    }
}


