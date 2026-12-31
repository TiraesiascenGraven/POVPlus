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

        // Hooks (Thingies the plugin intercepts I think?)
        public Hook<CameraBase.Delegates.ShouldDrawGameObject>? Hook_DrawGameObject { get; private set; }
        public bool DrawHookMoved = false;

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

            //Initialize
            Service.Framework.RunOnFrameworkThread(Initialize);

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

            // "This adds a button to the plugin installer entry of this plugin which allows"
            // "toggling the display status of the configuration ui"
            Service.PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;

            // "Adds another button doing the same but for the main ui of the plugin"
            Service.PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;

            // Hooks onto the Dissapearing Body when camera is too close
            CreateDrawHook();

            // Initializes the Plugin
            Service.Framework.RunOnFrameworkThread(Initialize);



        }


        // While the plugin is active : we NEVER cull anytihng close to the camera 
        public unsafe bool ShouldDrawGameObjectDetour(CameraBase* thisPtr, GameObject* gameObject, Vector3* sceneCameraPos, Vector3* lookAtVector)
        {
            return true;
        }

        // Creates the hook, or creates it again. The newest hook on a function is the first one to be asked
        private unsafe void CreateDrawHook()
        {
            var newHook = Service.GameInteropProvider.HookFromAddress<CameraBase.Delegates.ShouldDrawGameObject>(CameraBase.MemberFunctionPointers.ShouldDrawGameObject, ShouldDrawGameObjectDetour);
            newHook.Enable();
            Hook_DrawGameObject?.Dispose();
            Hook_DrawGameObject = newHook;
        }

        // Cammy hooks the same function and hides the player in first person without asking the other hooks.
        // If it was loaded after POV+ our detour never runs and the body is invisible, so put our hook in front again.
        // Only once each time first person starts, so two plugins can never keep fighting over the first place.
        // Not with Dalamud's optional SafetyHook backend: removing our old hook there would switch off Cammy's hook too
        public unsafe void KeepBodyVisible(CameraBase* camera, GameObject* player)
        {
            if (DrawHookMoved || Hook_DrawGameObject == null || !Hook_DrawGameObject.IsEnabled || Hook_DrawGameObject.BackendName != "Reloaded")
                return;

            if (camera->ShouldDrawGameObject(player, &camera->SceneCamera.Position, &camera->SceneCamera.LookAtVector))
                return;

            DrawHookMoved = true;
            CreateDrawHook();
            Service.Log.Information($"Another plugin was hiding the body, moved the POV+ hook in front of it");
        }

        // All logic handled in here every tick
        private void Tick(object framework)
        {
            tickManager.TickUpdate();
        }

        // Handles when the plugin is disabled / Turned off
        public void Dispose()
        {
            // Unregister all actions to not leak anythign during disposal of plugin
            Service.PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
            Service.PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;
            Service.PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;

            WindowSystem.RemoveAllWindows();

            ConfigWindow.Dispose();
            MainWindow.Dispose();

            Service.CommandManager.RemoveHandler(CommandName);


            // Do not forget to dispose the hook
            Hook_DrawGameObject?.Disable();
            Hook_DrawGameObject?.Dispose();

            POVCameraFunctionality.Dispose();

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
        private unsafe void Initialize()
        {
            //Idk why this fires twice and I cba fighting it rn
            if (Initiated == false)
            {
                Initiated = true;
                POVCameraFunctionality.Initialize();
                //HidePlayerBody.Initialize();
                Service.Framework.Update += Tick;
                Service.Log.Information($"INITIALIZED");
            }
        }
    }
}


