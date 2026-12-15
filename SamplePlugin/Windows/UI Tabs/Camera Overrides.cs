using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows.UI_Tabs
{
    internal unsafe class Camera_Overrides
    {

        public static void Camera_Overrides_Main(Plugin plugin)
        {


            ImGui.Separator();
            ImGui.Text("Camera Overrides");
            ImGui.TextDisabled("Camera Location + Settings");
            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();

            //ImGui.EndChild();
            ImGui.Text("Field of View (FOV) ");
            ImGui.SameLine();
            ImGui.TextDisabled("");
            if (UI_Elements.UI_Elements.ResetSliderFloat("##FOV", ref Plugin.P.Configuration.Setting_FOV, 0, 5, 0.75f, "%.2f"))
                plugin.Configuration.Save();
            ImGui.Spacing();





            ImGui.Spacing();
            ImGui.Text("Additional Tilt Offset ");
            ImGui.SameLine();
            ImGui.TextDisabled("");
            if (UI_Elements.UI_Elements.ResetSliderFloat("##Tilt Offset", ref Plugin.P.Configuration.CameraTiltOffset, -3, 3, 0f, "%1f"))
                plugin.Configuration.Save();




            ImGui.Spacing();
            ImGui.Text("Near Plane");
            ImGui.SameLine();
            ImGui.TextDisabled("Distance objects are to the camera before being made invisible");
            if (UI_Elements.UI_Elements.ResetSliderFloat("##Near Plane",ref Plugin.P.Configuration.CameraNearPlane, 0.001f, 1, 0.1f, "%1f"))
                plugin.Configuration.Save();






        }



    }
}
