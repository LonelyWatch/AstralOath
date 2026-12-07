using UnityEngine;
namespace AstralOath.Client.Skeletons
{
    // Optional capability: only materials created and retained by this player.
    // Textures and parsed source data remain borrowed. This never owns another player.
    public interface ISkeletonMaterialOwner
    {
        bool OwnsMaterial(Material material);
    }
}
