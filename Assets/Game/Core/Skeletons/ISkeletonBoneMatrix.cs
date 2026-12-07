using UnityEngine;

namespace AstralOath.Client.Skeletons
{
    // Optional capability: existing ISkeletonPlayer callers and implementations remain valid.
    public interface ISkeletonBoneMatrix
    {
        // Evaluated 2D affine pose in skeleton/mesh coordinates, before Root.transform.
        // Translation already uses source.Scale; linear axes include inherited scale,
        // rotation, shear and runtime flips. Reading never advances the animation or IK.
        bool TryGetBoneSkeletonMatrix(string bone, out Matrix4x4 matrix);
    }
}
