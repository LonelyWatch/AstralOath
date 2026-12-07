using System;
using UnityEngine;

namespace AstralOath.Client.Skeletons
{
    // Owns two transform wrappers, never the parent player or the supplied child.
    // Two rotations around a signed scale retain general 2D affine shear and collapse.
    public sealed class SkeletonBoneBind : IDisposable
    {
        readonly ISkeletonPlayer parent;
        readonly ISkeletonBoneMatrix matrices;
        readonly string bone;
        readonly Transform child, originalParent, frame, axes;
        readonly Vector3 originalPosition, originalScale, boundPosition;
        readonly Quaternion originalRotation;
        readonly float originalWorldDepth;
        bool disposed;

        public SkeletonBoneBind(ISkeletonPlayer parent, string bone, Transform child,
            Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
        {
            this.parent = parent ?? throw new ArgumentNullException(nameof(parent));
            matrices = parent as ISkeletonBoneMatrix ?? throw new NotSupportedException("Skeleton player does not expose evaluated bone matrices.");
            if (string.IsNullOrEmpty(bone)) throw new ArgumentException("A source bone is required.", nameof(bone));
            if (!parent.Root || !child) throw new ArgumentException("A live parent player and child transform are required.");
            if (child == parent.Root.transform || parent.Root.transform.IsChildOf(child)) throw new ArgumentException("Bone attachment would create a transform cycle.");
            if (!matrices.TryGetBoneSkeletonMatrix(bone, out _)) throw new ArgumentException("Missing source attachment bone: " + bone, nameof(bone));
            this.bone = bone; this.child = child; boundPosition = localPosition;
            originalWorldDepth = child.position.z;
            originalParent = child.parent; originalPosition = child.localPosition;
            originalRotation = child.localRotation; originalScale = child.localScale;
            frame = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("SkeletonBoneFrame")).transform;
            frame.gameObject.layer = child.gameObject.layer;
            axes = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("SkeletonBoneAxes")).transform;
            axes.gameObject.layer = child.gameObject.layer;
            try
            {
                frame.SetParent(parent.Root.transform, false); axes.SetParent(frame, false);
                child.SetParent(axes, false); child.localPosition = localPosition;
                child.localRotation = localRotation; child.localScale = localScale;
                if (!Update()) throw new InvalidOperationException("Attachment parent or child is inactive.");
            }
            catch { Dispose(); throw; }
        }

        public bool Update()
        {
            if (disposed) return false;
            if (!parent.Root || !parent.Root.activeSelf || !child || !child.gameObject.activeSelf ||
                !matrices.TryGetBoneSkeletonMatrix(bone, out var matrix)) { Dispose(); return false; }
            for (int row = 0; row < 4; row++) for (int col = 0; col < 4; col++)
                if (!float.IsFinite(matrix[row, col])) throw new InvalidOperationException("Non-finite bone matrix: " + bone);
            if (matrix.m02 != 0 || matrix.m12 != 0 || matrix.m20 != 0 || matrix.m21 != 0 || matrix.m22 != 1 ||
                matrix.m23 != 0 || matrix.m30 != 0 || matrix.m31 != 0 || matrix.m32 != 0 || matrix.m33 != 1)
                throw new InvalidOperationException("A 2D affine bone matrix is required: " + bone);
            double a = matrix.m00, b = matrix.m01, c = matrix.m10, d = matrix.m11;
            double first = Math.Atan2(c - b, a + d), second = Math.Atan2(c + b, a - d);
            double q = Math.Sqrt((a + d) * (a + d) + (c - b) * (c - b));
            double r = Math.Sqrt((a - d) * (a - d) + (c + b) * (c + b));
            frame.localPosition = new Vector3(matrix.m03, matrix.m13, 0);
            frame.localRotation = Quaternion.Euler(0, 0, (float)((first + second) * .5 * Mathf.Rad2Deg));
            frame.localScale = new Vector3((float)((q + r) * .5), (float)((q - r) * .5), 1);
            axes.localRotation = Quaternion.Euler(0, 0, (float)((first - second) * .5 * Mathf.Rad2Deg));
            // Depth is independent of the 2D attachment. Do not invert a possibly
            // collapsed XY matrix merely to preserve Z.
            float depthAxis = axes.TransformVector(Vector3.forward).z;
            float localDepth = Mathf.Abs(depthAxis) > 1e-7f ? (originalWorldDepth - axes.position.z) / depthAxis : boundPosition.z;
            child.localPosition = new Vector3(boundPosition.x, boundPosition.y, localDepth);
            return true;
        }

        public void Dispose()
        {
            if (disposed) return; disposed = true;
            if (child)
            {
                child.SetParent(originalParent ? originalParent : null, false);
                child.localPosition = originalPosition; child.localRotation = originalRotation; child.localScale = originalScale;
            }
            Destroy(frame ? frame.gameObject : null);
        }
        static void Destroy(UnityEngine.Object value)
        {
            if (!value) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
