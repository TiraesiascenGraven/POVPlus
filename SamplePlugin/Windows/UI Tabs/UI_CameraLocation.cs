using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace PovPlus.Windows.Main_Options
{

    internal class UI_CameraLocation
    {



        public static void CameraLocation(Plugin plugin)
        {

            ImGui.Separator();
            ImGui.Text("Camera Location");
            ImGui.TextDisabled("Camera Offset");
            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();
            if (ImGui.Checkbox("Display Camera/Head Location for Fine Tuning the Offset (Tick Enable in Third Person)", ref Plugin.P.Configuration.SETTINGS_ShowCameraLocation))
            {

                plugin.Configuration.Save();

            }

            ImGui.Spacing();
            //ImGui.Text("");


            // GROUP / BONE SELECTOR
            //UI_Elements.UI_Elements.ControlledSliderInt("##GroupVal", ref Plugin.P.Configuration.BoneBindingGroup, 0, GlobalVars.SelectedBone_GroupCount, 1);

            //UI_Elements.UI_Elements.ControlledSliderInt("##BoneVal", ref Plugin.P.Configuration.BoneBindingBone, 0, GlobalVars.SelectedBone_BoneCount, 1);















            ImGui.Text("X Camera Location Offset (Left Right)");



            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.UndoAlt.ToIconString()}##resetX"))
            {
                Plugin.P.Configuration.SETTINGS_CameraOffsetX = 0f;
            }
            ImGui.PopFont();

            ImGui.SameLine();
            if (ImGui.DragFloat("##X Offset (Left Right)", ref Plugin.P.Configuration.SETTINGS_CameraOffsetX, 0.001f, -1f, 1f, "%.3f"))
                plugin.Configuration.Save();
            ImGui.Spacing();



            ImGui.Text("Y Camera Location Offset (Up Down)");


            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.UndoAlt.ToIconString()}##resetY"))
            {
                Plugin.P.Configuration.SETTINGS_CameraOffsetY = 0f;
            }
            ImGui.PopFont();

            ImGui.SameLine();
            if (ImGui.DragFloat("##Y Offset (Up Down)", ref Plugin.P.Configuration.SETTINGS_CameraOffsetY, 0.001f, -1f, 1f, "%.3f"))
                plugin.Configuration.Save();
            ImGui.Spacing();






            ImGui.Text("Z Camera Location Offset (Forwards / Backwards)");

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.UndoAlt.ToIconString()}##resetZ"))
            {
                Plugin.P.Configuration.SETTINGS_CameraOffsetZ = 0f;
            }
            ImGui.PopFont();

            ImGui.SameLine();
            if (ImGui.DragFloat("##Z Offset (Forwards / Backwards)", ref Plugin.P.Configuration.SETTINGS_CameraOffsetZ, 0.001f, -1f, 1f, "%.3f"))
                plugin.Configuration.Save();
            ImGui.Spacing();

        }

    }
}
