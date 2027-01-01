using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using PovPlus.Windows.Main_Options;
using PovPlus.Windows.UI_Tabs;

namespace PovPlus.Windows
{
    public class MainWindow : Window, IDisposable
    {
        private readonly Plugin plugin;

        public MainWindow(Plugin plugin)
            : base("PovPlus", ImGuiWindowFlags.AlwaysVerticalScrollbar)
        {
            SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(375, 330),
                MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
            };

            this.plugin = plugin;
        }

        public void Dispose() { }

        public override void Draw()
        {

            if (Immersive.CameraOptions.Draw(plugin.Configuration)) return;

            // DEBUGGING STUFF
            Vector3 PlayerBoneLocation = new Vector3(POVCameraFunctionality.BoneLocation.X, POVCameraFunctionality.BoneLocation.Y, POVCameraFunctionality.BoneLocation.Z);
            Vector3 PlayerBoneEnding = new Vector3(POVCameraFunctionality.BoneLookingEnding.X, POVCameraFunctionality.BoneLookingEnding.Y, POVCameraFunctionality.BoneLookingEnding.Z);
            Vector3 CameraBoneEnding = new Vector3(POVCameraFunctionality.DEBUG_PitchCameraEnd.X, POVCameraFunctionality.DEBUG_PitchCameraEnd.Y, POVCameraFunctionality.DEBUG_PitchCameraEnd.Z);


            var bonescreenlocation = Service.GameGui.WorldToScreen(PlayerBoneLocation, out Vector2 screenPos);


            // The arrow

            if (Plugin.P.Configuration.SETTINGS_ShowCameraLocation && Plugin.P.Configuration.Setting_FirstPersonOnly)
            {
                ImGui.GetForegroundDrawList().AddCircleFilled(screenPos, 6f, ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, 1)), 0);

                if (Service.GameGui.WorldToScreen(PlayerBoneLocation, out var screenStart) &&
                Service.GameGui.WorldToScreen(PlayerBoneEnding, out var screenEnd))
                {
                    var drawList = ImGui.GetBackgroundDrawList();

                    // Main line
                    //drawList.AddLine(screenStart, screenEnd, 0xFF00FFFF, 3.0f);   // cyan, thickness 3

                    // Simple arrow head
                    Vector2 dir = Vector2.Normalize(screenEnd - screenStart);
                    Vector2 perp = new Vector2(-dir.Y, dir.X) * 8f;               // arrow wing size

                    Vector2 arrowLeft = screenEnd - dir * 12f + perp;
                    Vector2 arrowRight = screenEnd - dir * 12f - perp;

                    //drawList.AddTriangleFilled(screenEnd, arrowLeft, arrowRight, 0xFF00FFFF);
                }


                uint color = 0xFF0000FFu;

                if (Service.GameGui.WorldToScreen(PlayerBoneLocation, out var screenStart2) &&
                Service.GameGui.WorldToScreen(POVCameraFunctionality.DEBUG_PitchCameraEnd, out var screenEnd2))
                {
                    var drawList = ImGui.GetBackgroundDrawList();

                    // Main line
                    drawList.AddLine(screenStart, screenEnd2, color, 3.0f);

                    // Simple arrow head
                    Vector2 dir = Vector2.Normalize(screenEnd2 - screenStart);
                    Vector2 perp = new Vector2(-dir.Y, dir.X) * 8f;

                    Vector2 arrowLeft = screenEnd2 - dir * 12f + perp;
                    Vector2 arrowRight = screenEnd2 - dir * 12f - perp;

                    drawList.AddTriangleFilled(screenEnd2, arrowLeft, arrowRight, color);
                }





                color = 0xFF00FF00u;

                if (Service.GameGui.WorldToScreen(PlayerBoneLocation, out var screenStart3) &&
                Service.GameGui.WorldToScreen(POVCameraFunctionality.DEBUG_RollCameraEnd, out var screenEnd3))
                {
                    var drawList = ImGui.GetBackgroundDrawList();

                    // Main line
                    drawList.AddLine(screenStart, screenEnd3, color, 3.0f);

                    // Simple arrow head
                    Vector2 dir = Vector2.Normalize(screenEnd3 - screenStart);
                    Vector2 perp = new Vector2(-dir.Y, dir.X) * 8f;

                    Vector2 arrowLeft = screenEnd3 - dir * 12f + perp;
                    Vector2 arrowRight = screenEnd3 - dir * 12f - perp;

                    drawList.AddTriangleFilled(screenEnd3, arrowLeft, arrowRight, color);
                }




                color = 0xFFFF0000u;

                if (Service.GameGui.WorldToScreen(PlayerBoneLocation, out var screenStart4) &&
                Service.GameGui.WorldToScreen(POVCameraFunctionality.DEBUG_YawCameraEnd, out var screenEnd4))
                {
                    var drawList = ImGui.GetBackgroundDrawList();

                    // Main line
                    drawList.AddLine(screenStart, screenEnd4, color, 3.0f);

                    // Simple arrow head
                    Vector2 dir = Vector2.Normalize(screenEnd4 - screenStart);
                    Vector2 perp = new Vector2(-dir.Y, dir.X) * 8f;

                    Vector2 arrowLeft = screenEnd4 - dir * 12f + perp;
                    Vector2 arrowRight = screenEnd4 - dir * 12f - perp;

                    drawList.AddTriangleFilled(screenEnd4, arrowLeft, arrowRight, color);
                }

            }

            ImGui.Text("IMPORTANT : ");
            ImGui.Text("For the plugin to work as intended, do the following ");
            ImGui.Text("Character Configuration -> General ->");
            ImGui.Text("1st Person Camera Auto Adjustment -> Set to Never");


            /// ---------------------------------------- ++General_Settings_Main++ ---------------------------------------- ///
            General_Settings.General_Settings_Main(plugin);
            /// ---------------------------------------- //General_Settings_Main// ---------------------------------------- ///

            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();

            /// ---------------------------------------- ++Camera_Overrides_Main++ ---------------------------------------- ///
            Camera_Overrides.Camera_Overrides_Main(plugin);
            /// ---------------------------------------- //Camera_Overrides_Main// ---------------------------------------- ///

            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();

            /// ---------------------------------------- ++Camera Location++ ---------------------------------------- ///
            UI_CameraLocation.CameraLocation(plugin);
            /// ---------------------------------------- //Camera Location// ---------------------------------------- ///
            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();

            /// ---------------------------------------- ++Bone_Bindings_Main++ ---------------------------------------- ///
            Bone_Bindings.Bone_Bindings_Main(plugin);
            /// ---------------------------------------- //Bone_Bindings_Main// ---------------------------------------- ///

            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();


        }


    }
}
