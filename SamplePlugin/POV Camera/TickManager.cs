//This is the core of the mod - it decides which hooks are paused and which are active
//Need to get the Camera since all logic can just run off that?

namespace PovPlus
{
    internal class TickManager
    {

        //CAMERA STATES
        // 0 DISABLED POV LOGIC
        // 1 FIRST PERSON
        // 2 THIRD PERSON - ENABLED

        public int CameraState_CURRENT = 0;
        public int CameraState_BEFORE = 0;
        public unsafe void TickUpdate()
        {


            // -------------------------- DETECTS CAMERA STATE --------------------------
            if (Plugin.P.Configuration.Setting_ModEnabled == true)
            {

                
                //GPOSE - ENABLED
                if (Service.ClientState.IsGPosing == true && Plugin.P.Configuration.Setting_GposeEnabled == true)
                {
                    //Service.Log.Information($"=== {Common.CameraManager->worldCamera->mode} ===");


                    //In Third Person? (And in Gpose)
                    if (Common.CameraManager->worldCamera->mode == 1)
                    {
                        //Third Person - Disabled
                        if (!Plugin.P.Configuration.Setting_FirstPersonOnly)
                        {
                            CameraState_CURRENT = 0;
                        }
                        //Third Person - Enabled
                        else
                        {
                            CameraState_CURRENT = 2;
                        }
                    }
                    //In First Person 
                    else
                    {
                        CameraState_CURRENT = 1;
                    }


                }

                //GPOSE DISABLED
                else if (Service.ClientState.IsGPosing == true && Plugin.P.Configuration.Setting_GposeEnabled == false)
                {
                    CameraState_CURRENT = 0;
                }
                //First Person
                else if (Common.CameraManager->worldCamera->mode == 0)
                {
                    CameraState_CURRENT = 1;
                }
                //Third Person
                else if (Common.CameraManager->worldCamera->mode == 1)
                {
                    //Third Person - Disabled
                    if (!Plugin.P.Configuration.Setting_FirstPersonOnly)
                    {
                        CameraState_CURRENT = 0;
                    }
                    //Third Person - Enabled
                    else
                    {
                        CameraState_CURRENT = 2;
                    }
                }
                //Just in Case - Disable
                else
                {
                    CameraState_CURRENT = 0;
                }
            }
            else
            {
                CameraState_CURRENT = 0;
            }
                // -------------------------- HAS THE STATE CHANGED --------------------------
                if (CameraState_CURRENT != CameraState_BEFORE)
            {
                // 0 DISABLED POV LOGIC
                if (CameraState_CURRENT == 0)
                {
                    Service.Log.Information($"=== POV DISABLED ===");
                    POVCameraFunctionality.DisablePOVCamera();
                }
                // 1 FIRST PERSON 
                else if (CameraState_CURRENT == 1)
                {
                    Service.Log.Information($"=== POV ENABLED - First Person ===");
                    Plugin.P.DrawHookMoved = false;
                    POVCameraFunctionality.EnablePOVCamera();
                }
                // 2 THIRD PERSON - ENABLED
                else if (CameraState_CURRENT == 2)
                {
                    Service.Log.Information($"=== POV ENABLED - Third Person ===");
                    POVCameraFunctionality.EnablePOVCamera();
                }
            }

                // -------------------------- SETS CAMERA BEFORE TO CURRENT CAMERA FOR NEXT CYCLE --------------------------
                CameraState_BEFORE = CameraState_CURRENT;

                // -------------------------- KEEPS THE BODY VISIBLE --------------------------
                if (CameraState_CURRENT == 1)
                {
                    POVCameraFunctionality.KeepBodyVisible();
                }

            }

        
    }

}
