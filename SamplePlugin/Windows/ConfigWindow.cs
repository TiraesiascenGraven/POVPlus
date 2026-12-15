using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace PovPlus.Windows
{
    // ALL THIS STUFF WAS A PART OF THE TEMPLATE - I DONT USE IT, I DONT WANT IT, BUT IF REMOVED IT CRASHES, SO IT LIVES.

    public class ConfigWindow : Window, IDisposable
    {
        private readonly Configuration configuration;

        // We give this window a constant ID using ###.
        // This allows for labels to be dynamic, like "{FPS Counter}fps###XYZ counter window",
        // and the window ID will always be "###XYZ counter window" for ImGui
        public ConfigWindow(Plugin plugin) : base("Settings Window")
        {
            //Flags = ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar |
            //        ImGuiWindowFlags.NoScrollWithMouse;

            Size = new Vector2(232, 90);
            SizeCondition = ImGuiCond.Always;

            configuration = plugin.Configuration;
        }

        public void Dispose() { }

        public override void PreDraw()
        {
            // Flags must be added or removed before Draw() is being called, or they won't apply
            if (configuration.IsConfigWindowMovable)
            {
                Flags &= ~ImGuiWindowFlags.NoMove;
            }
            else
            {
                Flags |= ImGuiWindowFlags.NoMove;
            }
        }

        public override void Draw()
        {
            ImGui.TextUnformatted($"All settings are in Open");
        }
    }
}
