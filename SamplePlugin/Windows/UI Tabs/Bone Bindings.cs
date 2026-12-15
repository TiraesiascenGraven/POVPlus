using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows.UI_Tabs
{
    internal class Bone_Bindings
    {

        public static string[] options =
        {
            "Yaw",
            "Pitch",
            "Roll"
        };
        public static int selected = 0;


        public bool CameraYawInvert = false;
        public bool CameraPitchInvert = false;
        public bool CameraRollInvert = false;


        public static void Bone_Bindings_Main(Plugin plugin)
        {

            ImGui.Separator();
            ImGui.Text("Camera Bindings");
            ImGui.TextDisabled("Rotation Bindings");
            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();
            //var XBoneName = GlobalVars.RotationBoneValueXName;
            //if (1 == 2){

                // FOCUSED BONE
            //    ImGui.TextUnformatted($"Bone: {GlobalVars.BoundBone_BoneName}");
            //    ImGui.Spacing();

                // HAVOK ROTATION BONE
            //    UI_Elements.UI_Elements.ControlledSliderInt("Rotation : Havok Bone", ref Plugin.P.Configuration.BindBone_Rotation, 0, GlobalVars.PlayerBoneCount, 1);
            //    ImGui.Spacing();

                // HYPOSTASIS ROTATION BONE
            //    UI_Elements.UI_Elements.ControlledSliderInt("Location : Hypostasis Bone", ref Plugin.P.Configuration.BindBone_Location, 0, GlobalVars.PlayerBoneCount, 1);
            //    ImGui.Spacing();

                // FOCUSED BONE
            //    ImGui.SetNextItemWidth(200f);
            //    if (ImGui.Combo("Yaw Override", ref Plugin.P.Configuration.CameraRotationYawBind, options, options.Length))
            //    {
            //        plugin.Configuration.Save();
            //    }

            //    if (ImGui.Combo("Pitch Override", ref Plugin.P.Configuration.CameraRotationPitchBind, options, options.Length))
            //    {
            //        plugin.Configuration.Save();
            //    }

            //    if (ImGui.Combo("Roll Override", ref Plugin.P.Configuration.CameraRotationRollBind, options, options.Length))
            //    {
            //        plugin.Configuration.Save();
            //    }

            //    if (ImGui.Checkbox("Invert Yaw ", ref Plugin.P.Configuration.CameraRotationYawInvert))
            //        plugin.Configuration.Save();
            //    if (ImGui.Checkbox("Invert Pitch ", ref Plugin.P.Configuration.CameraRotationPitchInvert))
            //        plugin.Configuration.Save();
            //    if (ImGui.Checkbox("Invert Roll ", ref Plugin.P.Configuration.CameraRotationRollInvert))
            //        plugin.Configuration.Save();

            //    ImGui.Text($"Yaw_X {GlobalVars.BoneYaw_X:F3} Roll_Y {GlobalVars.BoneRoll_Y:F3} Pitch_Z {GlobalVars.BonePitch_Z:F3} Camera Flipped {GlobalVars.CameraFlipped}");
            //}

            /// Yaw

            ImGui.Text("Yaw (Left Right)");

            if (ImGui.Checkbox("Bone Rotation Yaw Enabled", ref Plugin.P.Configuration.YawEnabled))
                plugin.Configuration.Save();


            if (ImGui.Checkbox("Player Rotation Yaw Enabled (Rotates Camera when character turns)", ref Plugin.P.Configuration.Settings_PlayerRotationYawEnabled))
                plugin.Configuration.Save();


            if (UI_Elements.UI_Elements.ResetSliderFloat("Camera Yaw Smoothing", ref Plugin.P.Configuration.Settings_YawSmoothing, 0, 100, 60, "%.0f%%"))
                plugin.Configuration.Save();
            ImGui.Spacing();

            /// Pitch
            ImGui.Text("Pitch (Up/Down)");

            if (ImGui.Checkbox("Pitch Enabled", ref Plugin.P.Configuration.PitchEnabled))
                plugin.Configuration.Save();
            if (UI_Elements.UI_Elements.ResetSliderFloat("Camera Pitch Smoothing", ref Plugin.P.Configuration.Settings_PitchSmoothing, 0, 100, 60, "%.0f%%"))
                plugin.Configuration.Save();
            ImGui.Spacing();

            /// ROLL

            ImGui.Text("Roll (Camera Tilt) - Bit glichy, if you find animations that MASSIVELY glitch out let me know");



            if (ImGui.Checkbox("Roll Enabled", ref Plugin.P.Configuration.RollEnabled))
                plugin.Configuration.Save();
            if (UI_Elements.UI_Elements.ResetSliderFloat("Camera Roll Smoothing ", ref Plugin.P.Configuration.Settings_RollSmoothing, 0, 100, 60, "%.0f%%"))
                plugin.Configuration.Save();
            ImGui.Spacing();

        }



    }
}
