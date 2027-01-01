using System;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.Vector;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace PovPlus.Immersive;

internal sealed unsafe class PovRiderHead : IDisposable
{
    private Hook<Skeleton.Delegates.FinishAnimation>? hook;
    private nint rider, rigId, rootDefinition, selectedRig;
    private bool failed;
    private int head = -1;
    // Keep transforms invertible even on attached face and hair rigs.
    private const float HiddenScale = .0001f;
    private readonly Branch[] branches = new Branch[16];

    // The base rig and attached rigs each have their own local pose. Scale a
    // branch once at its root, then bring child joints in without changing
    // the attachment point, head orientation, or any joints above the neck.
    private sealed class Branch
    {
        private nint definition, poseId;
        private int root;
        private int[] indices = [];
        private hkVector4f[] saved = [];
        private int written;

        public bool Contains(int index) => Array.IndexOf(indices, index) >= 0;

        public void Apply(hkaPose* pose, int start)
        {
            if (pose == null || pose->Skeleton == null || pose->LocalPose.Data == null) return;
            var def = pose->Skeleton;
            int n = def->Bones.Length;
            if (n is < 1 or > 2048 || start < 0 || start >= n || pose->LocalPose.Length < n ||
                def->ParentIndices.Data == null || def->ParentIndices.Length < n) return;
            if (definition != (nint)def || root != start)
            {
                var list = new System.Collections.Generic.List<int> { start };
                for (int i = 0; i < n; i++)
                {
                    if (i == start) continue;
                    int parent = def->ParentIndices.Data[i];
                    for (int depth = 0; parent >= 0 && parent < n && depth < 128; depth++)
                    {
                        if (parent == start) { list.Add(i); break; }
                        parent = def->ParentIndices.Data[parent];
                    }
                }
                indices = list.ToArray();
                saved = new hkVector4f[indices.Length];
                definition = (nint)def;
                root = start;
            }
            poseId = (nint)pose;
            written = 0;
            for (int i = 0; i < indices.Length; i++)
            {
                if (indices[i] >= n) break;
                var bone = pose->AccessBoneLocalSpace(indices[i]);
                if (bone == null) break;
                ref var value = ref (i == 0 ? ref bone->Scale : ref bone->Translation);
                saved[i] = value;
                value.X = value.Y = value.Z = i == 0 ? HiddenScale : 0;
                written++;
            }
        }

        public void Restore(hkaPose* pose)
        {
            int count = written;
            written = 0;
            if (pose == null || (nint)pose != poseId || (nint)pose->Skeleton != definition ||
                pose->LocalPose.Data == null) return;
            for (int i = 0; i < count; i++)
            {
                int index = indices[i];
                if (index >= pose->LocalPose.Length || index >= pose->Skeleton->Bones.Length) continue;
                var current = pose->LocalPose.Data[index];
                var value = i == 0 ? current.Scale : current.Translation;
                float expected = i == 0 ? HiddenScale : 0;
                if (value.X != expected || value.Y != expected || value.Z != expected) continue;
                var bone = pose->AccessBoneLocalSpace(index);
                if (bone == null) continue;
                if (i == 0) bone->Scale = saved[i];
                else bone->Translation = saved[i];
            }
        }
    }

    private Skeleton* Current()
    {
        if (rider == 0) return null;
        var control = Control.Instance();
        var actor = control == null ? null : (GameObject*)control->LocalPlayer;
        if ((nint)actor != rider || actor->DrawObject == null || actor->DrawObject->GetObjectType() != ObjectType.CharacterBase)
            return null;
        var model = (CharacterBase*)actor->DrawObject;
        return model->GetModelType() == CharacterBase.ModelType.Human ? model->Skeleton : null;
    }

    // Re-resolve through the local player. A mount change can replace the rig
    // and animation sampling may already have supplied a fresh scale.
    private void Restore()
    {
        if (rigId == 0) return;
        var rig = Current();
        var old = rigId;
        rigId = 0;
        if ((nint)rig != old || rig->PartialSkeletons == null || rig->PartialSkeletonCount == 0) return;
        for (int i = 0; i < Math.Min(branches.Length, (int)rig->PartialSkeletonCount); i++)
            branches[i]?.Restore(rig->PartialSkeletons[i].GetHavokPose(0));
    }

    public void Clear()
    {
        Restore();
        rider = selectedRig = 0;
    }

    public void Select(GameObject* actor, bool enabled)
    {
        if (!enabled || (nint)actor != rider) Clear();
        if (!enabled || failed || actor == null) return;
        if (hook == null)
        {
            try
            {
                if (Skeleton.MemberFunctionPointers.FinishAnimation == null ||
                    hkaPose.MemberFunctionPointers.AccessBoneLocalSpace == null)
                    throw new InvalidOperationException("Head joint access unavailable");
                hook = Service.GameInteropProvider.HookFromAddress<Skeleton.Delegates.FinishAnimation>(
                    (nint)Skeleton.MemberFunctionPointers.FinishAnimation, Animate);
                hook.Enable();
            }
            catch (Exception ex)
            {
                failed = true;
                Service.Log.Warning(ex, "Head hiding unavailable");
                return;
            }
        }
        rider = (nint)actor;
        selectedRig = (nint)Current();
    }

    private void Animate(Skeleton* rig, float dt)
    {
        // Let animation finish with the previous local offsets restored.
        // Never restore over a newly sampled zero offset after the update.
        if (rider != 0 && (nint)rig == selectedRig)
        {
            try { Restore(); }
            catch (Exception ex) { Suspend(ex); }
        }
        hook!.Original(rig, dt);
        if (rider == 0 || (nint)rig != selectedRig) return;
        try { Hide(); }
        catch (Exception ex) { Suspend(ex); }
    }

    private void Suspend(Exception ex)
    {
        failed = true;
        Clear();
        Service.Log.Warning(ex, "Head hiding suspended");
    }

    private void Hide()
    {
        var rig = Current();
        if (rig == null || (nint)rig != selectedRig || rig->PartialSkeletons == null || rig->PartialSkeletonCount == 0) return;
        var main = rig->PartialSkeletons->GetHavokPose(0);
        if (main == null || main->Skeleton == null || main->ModelPose.Data == null) return;
        var def = main->Skeleton;
        var count = def->Bones.Length;
        if (count is < 1 or > 2048 || main->LocalPose.Length < count || def->Bones.Data == null ||
            main->LocalPose.Data == null) return;
        if (rootDefinition != (nint)def)
        {
            rootDefinition = (nint)def;
            head = -1;
            for (int i = 0; i < count; i++)
                if (def->Bones.Data[i].Name.String == "j_kao") { head = i; break; }
        }
        if (head < 0 || head >= count) return;
        rigId = (nint)rig;
        var root = branches[0] ??= new Branch();
        root.Apply(main, head);
        for (int i = 1; i < Math.Min(branches.Length, (int)rig->PartialSkeletonCount); i++)
        {
            ref var part = ref rig->PartialSkeletons[i];
            if (part.ConnectedBoneIndex < 0 || !root.Contains(part.ConnectedParentBoneIndex)) continue;
            (branches[i] ??= new Branch()).Apply(part.GetHavokPose(0), part.ConnectedBoneIndex);
        }
    }

    public void Dispose()
    {
        Clear();
        hook?.Dispose();
        hook = null;
        failed = false;
        rootDefinition = 0;
    }
}
