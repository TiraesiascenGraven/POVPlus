using System;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.UI;
using Hypostasis.Game.Structures;
using static FFXIVClientStructs.Havok.Animation.Rig.hkaPose;
using StructsObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace PovPlus
{
    public static unsafe class POVCameraFunctionality
    {

        private static Vector3 PrevCameraTargetPosition;

        //Idk if we keep this
        private static bool POVEnabled = false;

        private static float PreviousBoneYaw;
        private static float PreviousRotationYaw;

        // 2.0 - Yaw
        private static float PreviousHeadRotationRoll;

        private static float AccumulatedYaw;
        private static float AccumulatedCharacterYaw;

        private static float YawChaser = 0;
        private static float YawCharacterChaser = 0;

        // 2.0 - Roll
        private static float AccumulatedRoll;
        private static float RollChaser = 0;

        // 2.0 Camera Location
        private static Vector3 CurrentCameraLocation;

        // 3.0
        public static Quaternion PreviousQuarternion;
        public static bool HasPreviousQuarternion = false;
        public static Vector3 relForward;

        public static bool PreviousHemisphere = false;
        private static bool HasPreviousHemisphere = false;

        // 6.0

        //Pitch
        private static float AccumulatedPitch;
        private static float PitchChaser = 0;
        private static float PreviousPitch = 0f;
        private static bool HasPreviousPitch = false;

        private static bool HasPreviousHeadRoll = false;

        //These WERE global Vals
        public static float PreviousMaxVRotation;
        public static float PreviousMinVRotation;
        public static float PreviousCurrentFoV;
        public static float PreviousTilt;
        public static float PreviousMinFOV;

        public static Vector3 BoneLocation = new Vector3();
        public static Vector3 BoneLookingEnding = new Vector3();

        public static Vector3 DEBUG_PitchCameraEnd = new Vector3();
        public static Vector3 DEBUG_YawCameraEnd = new Vector3();
        public static Vector3 DEBUG_RollCameraEnd = new Vector3();

        public static bool FirstFrameOfZoom = true;


        //Delete these after testng - Hemisphere bs logic
        public static float Forcecamera = 0f;
        public static bool ForceCameraActive = false;
        public static float PreviousPitch2 = 0f;
        public static float LastSafeCameraV = 0f;

        private static void GetCameraPositionDetour(GameCamera* HypostasisCamera, GameObject* target, Vector3* position, Bool swapPerson)
        {
            // Everything that needs to be innitialised
            if (FirstFrameOfZoom)
            {
                FirstFrameOfZoom = false;

                //Prevents the camera zoom from 0,0,0 on First Init + it having to chase where you last went pov
                CurrentCameraLocation = (Vector3)target->Position;
                PrevCameraTargetPosition = (Vector3)target->Position;

                //FIGURE OUT WHATS CAUSING ROTATION TO BE WEIRD AND PUIT FIX HERE
                // oh my god this fixes so much, MAKES SURE THE PLAYER IS ALWAYS LOOKING FORWARD WHEN ZOOMING IN (Default Logic that the plugin fucks up slightly)
                PreviousRotationYaw = target->Rotation;
            }





            /// --------------------------------------------------------- 1.1 : Important Checks

            #region Important Checks


            // Gets the Player
            var LocalPlayer = Service.ObjectTable.LocalPlayer;
            if (LocalPlayer == null) return;


            // GETS OTHER CHARACTERS BASED ON CONDITIONAL STUFF --------------------------

            // Possess whoever you click - probs best not to publish with this as an option...
            // ICharacter? Tfplayer = LocalPlayer.TargetObject as ICharacter
            //    ?? Service.ObjectTable.LocalPlayer as ICharacter;

            //Find Player Character
            ICharacter? Tfplayer = Service.ObjectTable.LocalPlayer as ICharacter;

            if (Tfplayer is null) return;

            // This section needs to be for targeting players? If in GPOSE or not etc. 
            if (Service.ClientState.IsGPosing)
            {
                var targetSystem = TargetSystem.Instance();
                if (targetSystem == null) return;

                GameObject* gposeTarget = targetSystem->GPoseTarget;
                if (gposeTarget == null) return;

                var gposer = targetSystem->GetTargetObject;
                if (gposer == null) return;

                Tfplayer = Service.ObjectTable.FirstOrDefault(obj => obj.Address == (nint)gposeTarget) as ICharacter;
                if (Tfplayer == null) return;

                //Service.Log.Information($"==={Tfplayer.Name}===");
            }

            //Gets Character Base (Skeleton in here)
            CharacterBase* PlayerBase = Tfplayer.GetCharacterBase();
            if (PlayerBase == null) return;

            // Gets the Skeleton
            if (PlayerBase->Skeleton == null) return;
            var Skeleton = PlayerBase->Skeleton;

            #endregion










            // -----------------------------------------------------------------------------------------------------------------------------------------
            // -------------------------------------------------  Reading Bone Data  ---------------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------
            // This Section needs to be for getting the bone itself + Bone counts?

            // Havok Poses (Bone Groupings)
            // Gets the Partial Skeleton (Contains Bone Details)
            var PartialSkeleton = Skeleton->PartialSkeletons;
            if (PartialSkeleton == null) return;

            // Gets Havok Pose
            if (PartialSkeleton->GetHavokPose(Plugin.P.Configuration.BoneBindingGroup) == null) return;
            var HavokPose = PartialSkeleton->GetHavokPose(Plugin.P.Configuration.BoneBindingGroup);


            // Gets the Bone
            if (HavokPose->AccessBoneModelSpace(Plugin.P.Configuration.BoneBindingBone, PropagateOrNot.Propagate) == null) return;

            var RotationBone_Source = HavokPose->AccessBoneModelSpace(Plugin.P.Configuration.BoneBindingBone, PropagateOrNot.Propagate);

            float deltaTime;
            float smoothSpeed = 0.1f;

            /// --------------------------------------------------------- 1.2 : BONE ROTATION
            // V3 - We need to get the CURRENT bone quarternion 

            float FrameDeltaYaw = 0f;
            float FrameDeltaPitch = 0f;
            float FrameDeltaRoll = 0f;


            // The Head Bone (0 / 46) - MAYBE check for the updated Dawntrail head Bone?
            // THIS DOESNT WORK FOR OLDER MODELS I THINK!? maybe getting the head route would be better, 1/0 i think?
            var rootRot = Skeleton->Transform.Rotation;

            //Make a Quarternion (Turn-y thing that doesnt cause issues with yaw locking)
            Quaternion RotationBone_Quaternion = Quaternion.Normalize
                (new Quaternion
                    (
                        RotationBone_Source->Rotation.X,
                        RotationBone_Source->Rotation.Y,
                        RotationBone_Source->Rotation.Z,
                        RotationBone_Source->Rotation.W
                    )
                );



            PreviousQuarternion = RotationBone_Quaternion;
            HasPreviousQuarternion = true;





            FrameDeltaYaw = MathF.Atan2(relForward.Z, relForward.X);   // ← changed




























            // -----------------------------------------------------------------------------------------------------------------------------------------
            // -------------------------------------------------  Funky Camera stuff  ---------------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------
            #region CameraStuff

            //Near Plane
            var cameraManager = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CameraManager.Instance();

            // WHY SCALE?
            //cameraManager->CurrentCamera->Scale = new Vector3(0, 0, 0);

            var sceneCamera = cameraManager->CurrentCamera;
            if (sceneCamera != null && sceneCamera->RenderCamera != null)
            {
                var renderCam = sceneCamera->RenderCamera;
                renderCam->NearPlane = Plugin.P.Configuration.CameraNearPlane;
            }

            //FOV
            HypostasisCamera->minFoV = Plugin.P.Configuration.Setting_FOV;


            #endregion



            // -----------------------------------------------------------------------------------------------------------------------------------------
            // -------------------------------------------------  Camera Location  ---------------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------
            #region DebugLines

            //Convert to World Space
            Quaternion RotationBone_QuaternionWorld = Quaternion.Normalize(
                Quaternion.Normalize(rootRot) * RotationBone_Quaternion
                );

            var RotationBone_Location = new Vector3
                (RotationBone_Source->Translation.X,
                RotationBone_Source->Translation.Y,
                RotationBone_Source->Translation.Z);


            // -------------------------------------- Bone Global Location
            //Gets the player details as a Matrix
            var rootPos = Skeleton->Transform.Position;

            float PlayerHeight = *(float*)((byte*)PlayerBase + 0x2A4);
            Vector3 modelScale = new Vector3(PlayerBase->Scale.X * PlayerHeight, PlayerBase->Scale.Y * PlayerHeight, PlayerBase->Scale.Z * PlayerHeight);
            Matrix4x4 modelMatrix =
            Matrix4x4.CreateScale(modelScale) *
            Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(rootRot)) *
            Matrix4x4.CreateTranslation(rootPos);

            // Sets Bone Location (Head Location)


            // -------------------------------------- Bone Direction Location

            //Model Space Forwards
            Vector3 RotationBone_ForwardVector = Vector3.Transform(Vector3.UnitX, RotationBone_Quaternion);




            var LineLength = 0.5f;
            //Vector3 end = GlobalVars.BoneLocation + RotationBone_ForwardVector * LineLength;
            //GlobalVars.BoneLookingEnding = end;
            // Absolute local axes (these are the ones you want to see)
            Vector3 absForward = Vector3.Transform(Vector3.UnitX, RotationBone_Quaternion);
            Vector3 absUp = Vector3.Transform(Vector3.UnitY, RotationBone_Quaternion);
            Vector3 absRight = Vector3.Transform(Vector3.UnitZ, RotationBone_Quaternion);

            // Turn them into world space
            Vector3 worldForward = Vector3.TransformNormal(absForward, modelMatrix);
            Vector3 worldUp = Vector3.TransformNormal(absUp, modelMatrix);
            Vector3 worldRight = Vector3.TransformNormal(absRight, modelMatrix);
            // -------------------------------------- Camera Direction Location


            Vector3 OffsetLocation = new Vector3
                (
                OffsetLocation.X = Plugin.P.Configuration.SETTINGS_CameraOffsetX,
                OffsetLocation.Y = Plugin.P.Configuration.SETTINGS_CameraOffsetY,
                OffsetLocation.Z = Plugin.P.Configuration.SETTINGS_CameraOffsetZ
                );


            Vector3 worldOffset =
                worldRight * OffsetLocation.X +
                worldUp * OffsetLocation.Y +
                worldForward * OffsetLocation.Z;


            BoneLocation = Vector3.Transform(RotationBone_Location, modelMatrix) + worldOffset;

            // DEBUG YAW - BLUE
            Vector3 DebugYaw = BoneLocation + worldForward * LineLength;
            DEBUG_YawCameraEnd = DebugYaw;

            // DEBUG PITCH - RED
            Vector3 DebugPitch = BoneLocation + worldRight * LineLength;
            DEBUG_PitchCameraEnd = DebugPitch;

            // DEBUG ROLL - GREEN
            Vector3 DebugRoll = BoneLocation + worldUp * LineLength;
            DEBUG_RollCameraEnd = DebugRoll;

            #endregion

            // -----------------------------------------------------------------------------------------------------------------------------------------
            // -------------------------------------------------  Smoothing Pre Calculation stuff  ---------------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------
            #region SmoothingCalculation


            var CameraPitchSmoothing = MathF.Max(MathF.Pow(1f - (Plugin.P.Configuration.Settings_PitchSmoothing / 100), 3.0f), 0.01f);
            var CameraYawSmoothing = MathF.Max(MathF.Pow(1f - (Plugin.P.Configuration.Settings_YawSmoothing / 100), 3.0f), 0.01f);
            var CameraRollSmoothing = MathF.Max(MathF.Pow(1f - (Plugin.P.Configuration.Settings_RollSmoothing / 100), 3.0f), 0.01f);

            //Service.Log.Information($"ROLL X {CameraRollSmoothing:0.00000f}");

            #endregion

            // -----------------------------------------------------------------------------------------------------------------------------------------
            // -------------------------------------------------  Yaw  ---------------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------
            #region Yaw

            Vector3 forward = Vector3.Transform(Vector3.UnitZ, RotationBone_Quaternion);
            float currentYaw = MathF.Atan2(forward.X, forward.Z);

            float currentPlayerYaw = LocalPlayer.Rotation;


            if (Plugin.P.Configuration.YawEnabled || Plugin.P.Configuration.Settings_PlayerRotationYawEnabled)
            {

                // ------------------- PLAYER YAW

                var heldbuttons = UIInputData.Instance()->CursorInputs.MouseButtonHeldFlags;
                var heldbuttonsString = heldbuttons.ToString();
                float diffChar = 0;
                if (Plugin.P.Configuration.Settings_PlayerRotationYawEnabled && heldbuttonsString.Contains("RBUTTON"))
                {
                    PreviousRotationYaw = currentPlayerYaw;
                    AccumulatedCharacterYaw = YawCharacterChaser;
                    diffChar = 0f;

                }
                else
                {
                    float deltaRotationYaw = currentPlayerYaw - PreviousRotationYaw;


                    if (deltaRotationYaw > MathF.PI) deltaRotationYaw -= MathF.Tau;
                    if (deltaRotationYaw < -MathF.PI) deltaRotationYaw += MathF.Tau;

                    PreviousRotationYaw = currentPlayerYaw;

                    AccumulatedCharacterYaw -= deltaRotationYaw;

                    diffChar = AccumulatedCharacterYaw - YawCharacterChaser;

                    YawCharacterChaser += diffChar * CameraYawSmoothing;
                }


                //YawCharacterChaser
                //AccumulatedCharacterYaw

                // Need a check here that stops player yaw adding when rmb is held


                // ------------------- BONE YAW
                // A lot of these need to be nullified? this data is saving across zooming in and out etc.
                float deltaYaw = currentYaw - PreviousBoneYaw;


                if (deltaYaw > MathF.PI) deltaYaw -= MathF.Tau;
                if (deltaYaw < -MathF.PI) deltaYaw += MathF.Tau;

                PreviousBoneYaw = currentYaw;


                AccumulatedYaw -= deltaYaw;
                float diff = AccumulatedYaw - YawChaser;



                YawChaser += diff * CameraYawSmoothing;


                float CharDifEnabled = 0f;
                if (Plugin.P.Configuration.Settings_PlayerRotationYawEnabled)
                {

                    heldbuttons = UIInputData.Instance()->CursorInputs.MouseButtonHeldFlags;
                    heldbuttonsString = heldbuttons.ToString();

                    if (!heldbuttonsString.Contains("RBUTTON"))
                    {
                        CharDifEnabled = diffChar;
                    }


                }
                float BoneDifEnabled = 0f;
                if (Plugin.P.Configuration.YawEnabled)
                {
                    BoneDifEnabled = diff;
                }

                HypostasisCamera->currentHRotation -= (CharDifEnabled + BoneDifEnabled) * CameraYawSmoothing;
            }

            #endregion

            // -----------------------------------------------------------------------------------------------------------------------------------------
            // -------------------------------------------------  Pitch  ---------------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------
            #region Pitch

            Quaternion q = RotationBone_Quaternion;   // or NormalisedQuart

            // The extraction that previously matched LivePose
            float V2Roll = MathF.Atan2(
                2.0f * (q.X * q.Y + q.Z * q.W),
                1.0f - 2.0f * (q.X * q.X + q.Z * q.Z)
            );

            // Convert to degrees in the range -180 to +180
            float pitchDegrees = (-V2Roll + MathF.PI) * (180f / MathF.PI);

            // Force into -180 .. +180 (in case of any edge float noise)
            if (pitchDegrees > 180f) pitchDegrees -= 360f;
            if (pitchDegrees < -180f) pitchDegrees += 360f;


            if (HasPreviousPitch)
            {
                var deltaoffset = V2Roll - PreviousPitch;

                if (deltaoffset > MathF.PI) deltaoffset -= MathF.Tau;
                if (deltaoffset < -MathF.PI) deltaoffset += MathF.Tau;

                AccumulatedPitch -= deltaoffset;
                float diff = AccumulatedPitch - PitchChaser;
                PitchChaser += diff * CameraPitchSmoothing;


                if (Plugin.P.Configuration.PitchEnabled)
                {
                    HypostasisCamera->currentVRotation += (diff * CameraPitchSmoothing);

                }

            }
            PreviousPitch = V2Roll;
            HasPreviousPitch = true;
            if (ForceCameraActive && 1 == 2)
            {
                HypostasisCamera->currentVRotation = Forcecamera;

            }



            #endregion

            // -----------------------------------------------------------------------------------------------------------------------------------------
            // -------------------------------------------------  Roll / Tilt   ---------------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------
            // There is still a issue wtih the tilt not working when approaching a 180 degree limit, rn we just work around it but its not too happy idfk XD
            // This doesnt reset when turned off
            #region Roll / Tilt

            //Allows the camera to freely spin
            HypostasisCamera->minVRotation = -90;
            HypostasisCamera->maxVRotation = 90;

            // Bone vector for Spinning (I think its XY maybe XZ?)
            Vector3 RotationBone_RollVector = Vector3.Transform(Vector3.UnitZ, RotationBone_Quaternion);
            float CurrentHeadRotation_Roll = MathF.Atan2(
            RotationBone_RollVector.X,
            RotationBone_RollVector.Y
            );


            // It goes fucking insane if this ever goes negetive, probs something that should be worked around but idfk i just want this to be overrrr
            CurrentHeadRotation_Roll = MathF.Abs(CurrentHeadRotation_Roll);

            var YawTempoffsetMakeBetterNameWhenNotDrunk = 0f;

            // Gets the Bones roll value (This needs to be a add on instead of a constant delta increase?)
            if (Plugin.P.Configuration.RollEnabled)
            {
                if (!HasPreviousHeadRoll)
                {
                    //Makes sure that the rotation is set correctly on first launch, Pi/2 is...forwards on a rotation thingy I think?
                    PreviousHeadRotationRoll = MathF.PI / 2;
                    HasPreviousHeadRoll = true;
                }

                float HeadDelta_Roll = CurrentHeadRotation_Roll - PreviousHeadRotationRoll;

                while (HeadDelta_Roll > MathF.PI) HeadDelta_Roll -= MathF.Tau;
                while (HeadDelta_Roll < -MathF.PI) HeadDelta_Roll += MathF.Tau;

                //if (MathF.Abs(HeadDelta_Roll) > 1.5f)   // or 2.0f / 2.5f — tune it
                //    HeadDelta_Roll = 0f;

                PreviousHeadRotationRoll = CurrentHeadRotation_Roll;
                AccumulatedRoll += HeadDelta_Roll;

                var RollChaserDifference = (AccumulatedRoll - RollChaser);

                RollChaser += RollChaserDifference * CameraRollSmoothing;
                //HypostasisCamera->tilt -= (RollChaserDifference * Plugin.P.Configuration.Settings_Smoothing);//+ GlobalVars.CameraTiltOffset;
                YawTempoffsetMakeBetterNameWhenNotDrunk = RollChaser;

            }
            else
            {
                YawTempoffsetMakeBetterNameWhenNotDrunk = 0;
            }





            // -----------------------------------------------------------------------------------------------------------------------------------------
            // ----------------------------------------------------------- Hemisphere Logic ------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------

            //Checks which hemisphere the camera is in and flips accordingly.
            //float FlipThreshold = 1.5707963f; // 90 degrees allegedly? Brio has exactly 1.570 - Roughly Pi/2f
            //float FlipThreshold = MathF.PI / 2f;
            //LOOKING DIRECTLY UP OR DOWN BREAKS IT, MORE LOGIC/CHECKS REQUIRED? logic seems to fall apart at that point...
            // We cant even add a limiter since the issue happens reguardless!? the same result gives 2 different outcomes!? LITERALY HOW
            // MATHS ISNT MATHSing, look into the camera and see if there is something - ANYTHING we can use for like..look at direction?

            float pitch = HypostasisCamera->currentVRotation;
            bool hemisphere =
                ((int)MathF.Floor((pitch + MathF.PI / 2f) / MathF.PI) % 2) == 0;

            float FlipThreshold = 1.570797f;
            int hemisphereIndex = (int)MathF.Floor(
                (HypostasisCamera->currentVRotation + FlipThreshold) / MathF.PI
            );

            //Constant normalised? value for turning the camera
            float DangerZoneDetection = ((HypostasisCamera->currentVRotation % float.Tau) + MathF.Tau) % MathF.Tau;


            // Bypass the camera pointing directly up issue / Danger zone Degrees
            // Directly up = 1.5707963f (pi/2)
            if (DangerZoneDetection > 1.569 && DangerZoneDetection < 1.572)
            {
                //Service.Log.Information($"DANGER DETECTED {HypostasisCamera->currentVRotation}");

                //Use Hemisphere to determine approach
                if (hemisphere)
                {
                    HypostasisCamera->currentVRotation -= 0.003f; //LastSafeCameraV;

                }
                else
                {
                    HypostasisCamera->currentVRotation += 0.003f; //LastSafeCameraV;

                }

            }

            // Bypass the camera pointing directly down issue / Danger zone Degrees
            // Directly down 4.7123890f (tau-(pi*2))
            if (DangerZoneDetection > 4.711 && DangerZoneDetection < 4.714f)
            {
                Service.Log.Information($"DANGER DETECTED {HypostasisCamera->currentVRotation}");

                if (hemisphere)
                {
                    HypostasisCamera->currentVRotation += 0.003f; //LastSafeCameraV;

                }
                else
                {
                    HypostasisCamera->currentVRotation -= 0.003f; //LastSafeCameraV;

                }
            }


            //Flips camera when camera is behind (gives illusion of 360 degree rotation)
            float baseTilt = (hemisphere) ? 0f : MathF.PI;
            if (1 == 1)
            {
                if (hemisphere)
                {
                    HypostasisCamera->tilt = (baseTilt + Plugin.P.Configuration.CameraTiltOffset) - YawTempoffsetMakeBetterNameWhenNotDrunk;
                    //HypostasisCamera->tilt = baseTilt  - RollChaser;


                }
                else
                {
                    HypostasisCamera->tilt = (baseTilt + Plugin.P.Configuration.CameraTiltOffset) - YawTempoffsetMakeBetterNameWhenNotDrunk;

                }


            }



            #endregion



            // -----------------------------------------------------------------------------------------------------------------------------------------
            // -------------------------------------------------  Camera Location  ---------------------------------------------------------------------
            // -----------------------------------------------------------------------------------------------------------------------------------------
            #region CameraLocations




            // Stabilization - not sure why but it makes it run better
            //var TargetPosition = Common.GetBoneWorldPosition(target, (uint)Plugin.P.Configuration.BindBone_Location) + ((Vector3)target->Position - PrevCameraTargetPosition); ///26 Head 
            var TargetPosition = BoneLocation + ((Vector3)target->Position - PrevCameraTargetPosition); ///26 Head 

            //Smoothly move the camera
            Vector3 currentPosition = *position;

            Vector3 positionDifference = TargetPosition - CurrentCameraLocation;

            *position = TargetPosition;
            PrevCameraTargetPosition = target->Position;

            CurrentCameraLocation = CurrentCameraLocation + positionDifference * 0.5f;//Plugin.P.Configuration.Settings_Smoothing; ;
                                                                                      //positionDifference * Plugin.P.Configuration.Settings_Smoothing;

            #endregion
        }















        public static void Initialize()
        {
            //Initialize / Create the hook (Then immidiately disable it to prevent it being weird when first loading)
            if (Common.CameraManager == null || !Common.IsValid(Common.CameraManager->worldCamera) || !Common.IsValid(Common.InputData))
                throw new ApplicationException("Failed to validate core structures!");

            var vtbl = Common.CameraManager->worldCamera->VTable;
            vtbl.getCameraPosition.CreateHook(GetCameraPositionDetour);
            Common.CameraManager->worldCamera->VTable.getCameraPosition.Hook.Disable();

            PreviousMaxVRotation = Common.CameraManager->worldCamera->maxVRotation;
            PreviousMinVRotation = Common.CameraManager->worldCamera->minVRotation;
            PreviousCurrentFoV = Common.CameraManager->worldCamera->currentFoV;
            PreviousTilt = Common.CameraManager->worldCamera->tilt;
            PreviousMinFOV = Common.CameraManager->worldCamera->minFoV;


        }
        public static void Dispose()
        {
            //Cammy DOESNT do this but it stops the errors appearing? 
            Common.CameraManager->worldCamera->VTable.getCameraPosition.Hook.Disable();
            Common.CameraManager->worldCamera->VTable.getCameraPosition.Hook.Dispose();

            //Revert the chaos to what it was before the plugin was innitialised
            Common.CameraManager->worldCamera->currentVRotation = 0;
            Common.CameraManager->worldCamera->currentVRotation = 0;
            Common.CameraManager->worldCamera->maxVRotation = PreviousMaxVRotation;
            Common.CameraManager->worldCamera->minVRotation = PreviousMinVRotation;
            Common.CameraManager->worldCamera->currentFoV = PreviousCurrentFoV;
            Common.CameraManager->worldCamera->tilt = PreviousTilt;
            Common.CameraManager->worldCamera->minFoV = PreviousMinFOV;

            Service.Log.Information($"===CLOSING===");
        }

        public static void EnablePOVCamera()
        {
            if (POVEnabled == false)
            //if (1==1)
            {


                POVEnabled = true;
                Service.Log.Information($"===Enabled POV===");
                Common.CameraManager->worldCamera->VTable.getCameraPosition.Hook.Enable();
                Plugin.P.Hook_DrawGameObject.Enable();
            }
        }

        public static void KeepBodyVisible()
        {
            var player = Service.ObjectTable.LocalPlayer;
            if (player != null)
            {
                Plugin.P.KeepBodyVisible((FFXIVClientStructs.FFXIV.Client.Game.CameraBase*)Common.CameraManager->worldCamera, (StructsObject*)player.Address);
            }
        }


        public static void DisablePOVCamera()
        {
            if (POVEnabled == true)
            //if (1==1)
            {
                //Plugin.P.DisableDrawGameObject();
                POVEnabled = false;
                Service.Log.Information($"===Disabled POV===");

                Common.CameraManager->worldCamera->maxVRotation = PreviousMaxVRotation;
                Common.CameraManager->worldCamera->minVRotation = PreviousMinVRotation;
                Common.CameraManager->worldCamera->tilt = PreviousTilt;
                Common.CameraManager->worldCamera->minFoV = PreviousMinFOV;
                Common.CameraManager->worldCamera->currentFoV = PreviousCurrentFoV;


                FirstFrameOfZoom = true;
                //These need to be reset to 0 to avoid the zooming in from 0,0,0 issue when the next first person is innitialised.
                //CurrentCameraLocation = new Vector3(0,0,0);
                //PrevCameraTargetPosition = new Vector3(0, 0, 0);

                //PreviousRotationYaw = 0; // All over the fuckin place
                //YawChaser = 0; //Consistently at left 90 degrees of player
                //AccumulatedYaw = 0;


                Plugin.P.Hook_DrawGameObject.Disable();
                Common.CameraManager->worldCamera->VTable.getCameraPosition.Hook.Disable();
                var cameraManager = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CameraManager.Instance();

                //Wtf is this?
                //cameraManager->CurrentCamera->Scale = new Vector3(0, 0, 0);
                var sceneCamera = cameraManager->CurrentCamera;
                if (sceneCamera != null && sceneCamera->RenderCamera != null)
                {
                    var renderCam = sceneCamera->RenderCamera;
                    renderCam->NearPlane = 0.1f;
                }
            }
        }

        public static unsafe T* GetDrawObject<T>(this IGameObject go) where T : unmanaged
        {
            //return (T*)go.Native()->DrawObject;

            return (T*)((StructsObject*)go.Address)->DrawObject;
        }

        public static unsafe CharacterBase* GetCharacterBase(this ICharacter go) => go.GetDrawObject<CharacterBase>();


    }
}
