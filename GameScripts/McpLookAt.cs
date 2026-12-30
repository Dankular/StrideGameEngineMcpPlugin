using System;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace McpScripts;

/// <summary>Turns one bone (head, eye, turret) towards Target. ForwardAxis is the bone's local forward direction.</summary>
public class McpLookAt : SyncScript
{
    public string Bone { get; set; } = "";
    public Vector3 ForwardAxis { get; set; } = Vector3.UnitZ;
    public Entity Target { get; set; }
    public float Weight { get; set; } = 1f;
    public float MaxAngleDegrees { get; set; } = 80f;

    private SkeletonUpdater skeleton;
    private int bone;

    public override void Start()
    {
        skeleton = Entity.Get<ModelComponent>()?.Skeleton
            ?? throw new InvalidOperationException("McpLookAt needs a ModelComponent with a skeleton.");
        bone = Find(Bone);
    }

    public override void Update()
    {
        if (Target != null)
            Solve(skeleton, bone, ForwardAxis, Target.Transform.WorldMatrix.TranslationVector, Weight, MaxAngleDegrees);
    }

    public static void Solve(SkeletonUpdater skeleton, int bone, Vector3 forwardAxis, Vector3 target, float weight, float maxAngleDegrees)
    {
        skeleton.UpdateMatrices();
        Matrix world = skeleton.NodeTransformations[bone].WorldMatrix;
        Vector3 from = Vector3.TransformNormal(forwardAxis, world), to = target - world.TranslationVector;
        if (from.LengthSquared() < 1e-12f || to.LengthSquared() < 1e-12f)
            return;
        from.Normalize();
        to.Normalize();
        Vector3 axis = Vector3.Cross(from, to);
        if (axis.LengthSquared() < 1e-12f)
            return;
        float angle = MathF.Acos(MathUtil.Clamp(Vector3.Dot(from, to), -1, 1));
        angle = MathF.Min(angle, MathUtil.DegreesToRadians(maxAngleDegrees)) * MathUtil.Clamp(weight, 0, 1);
        Rotate(skeleton, bone, Quaternion.RotationAxis(Vector3.Normalize(axis), angle));
        skeleton.UpdateMatrices();
    }

    private int Find(string name)
    {
        int index = Array.FindIndex(skeleton.Nodes, node => node.Name == name);
        return index >= 0 ? index : throw new InvalidOperationException($"No bone named '{name}'.");
    }

    private static Vector3 Position(SkeletonUpdater skeleton, int node) =>
        skeleton.NodeTransformations[node].WorldMatrix.TranslationVector;

    /// <summary>Applies a world-space rotation to one node by rewriting its local rotation.</summary>
    private static void Rotate(SkeletonUpdater skeleton, int node, Quaternion world)
    {
        int parent = skeleton.NodeTransformations[node].ParentIndex;
        Quaternion parentRotation = Quaternion.Identity;
        if (parent >= 0)
        {
            Matrix matrix = skeleton.NodeTransformations[parent].WorldMatrix;
            matrix.Decompose(out _, out parentRotation, out _);
        }
        ref var local = ref skeleton.NodeTransformations[node].Transform;
        Quaternion nodeWorld = Then(local.Rotation, parentRotation);
        local.Rotation = Then(Then(nodeWorld, world), Quaternion.Conjugate(parentRotation));
    }

    /// <summary>The rotation that applies first, then second.</summary>
    private static Quaternion Then(Quaternion first, Quaternion second) => new(
        second.W * first.X + second.X * first.W + second.Y * first.Z - second.Z * first.Y,
        second.W * first.Y + second.Y * first.W + second.Z * first.X - second.X * first.Z,
        second.W * first.Z + second.Z * first.W + second.X * first.Y - second.Y * first.X,
        second.W * first.W - second.X * first.X - second.Y * first.Y - second.Z * first.Z);
}
