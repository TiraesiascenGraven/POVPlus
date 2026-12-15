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
            Hook_DrawGameObject = Service.GameInteropProvider.HookFromAddress<CameraBase.Delegates.ShouldDrawGameObject>(CameraBase.MemberFunctionPointers.ShouldDrawGameObject, ShouldDrawGameObjectDetour);
            Hook_DrawGameObject.Enable(); 

            // Initializes the Plugin
            Service.Framework.RunOnFrameworkThread(Initialize);



        }


        // While the plugin is active : we NEVER cull anytihng close to the camera 
        public unsafe bool ShouldDrawGameObjectDetour(CameraBase* thisPtr, GameObject* gameObject, Vector3* sceneCameraPos, Vector3* lookAtVector)
        {
            return true;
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


