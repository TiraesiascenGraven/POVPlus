using Dalamud.Configuration;
using System;

namespace PovPlus
{
    [Serializable]
    public class Configuration : IPluginConfiguration
    {
        // Seems to be required. IDK Why
        public int Version { get; set; } = 0;

        // Came with the Template. might be important
        public bool IsConfigWindowMovable { get; set; } = true;

        // -------------------------------------------------------------------------------------------------------------------------------------------
        // -------------------------------------------------------------------------------------------------------------------------------------------
        // -------------------------------------------------------------------------------------------------------------------------------------------

        public Immersive.PovSettings Immersive = new();

        // Camera Offset
        public bool SETTINGS_ShowCameraLocation;

        public float SETTINGS_CameraOffsetX = 0;
        public float SETTINGS_CameraOffsetY = 0;
        public float SETTINGS_CameraOffsetZ = 0;

        // FOV
        public float Setting_FOV = 0.75f;

        // Control Params
        public bool Setting_ModEnabled = true;
        public bool Setting_FirstPersonOnly = false;
        public bool Setting_GposeEnabled = false;
        public bool Settings_PlayerRotationYawEnabled = false;

        // Camera Params
        public float Settings_YawSmoothing = 60;
        public float Settings_PitchSmoothing = 60;
        public float Settings_RollSmoothing = 60;

        // Camera Rotation Options
        public bool PitchEnabled;
        public bool YawEnabled;
        public bool RollEnabled;

        public float CameraTiltOffset;
        public float CameraNearPlane = 0.1f;

        // Camera Bone Values (Make public eventually? fancy ui selector maybe :D)
        public int BoneBindingGroup = 0;
        public int BoneBindingBone = 46;

        public void Save()
        {
            Service.PluginInterface.SavePluginConfig(this);
        }
    }
}
