using System;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace McpScripts;

/// <summary>
/// Inverse kinematics for a chain of any length (tail, spine, tentacle), solved by cyclic coordinate descent.
/// Bones runs from the root of the chain to its tip, separated by commas. There are no joint limits.
/// </summary>
public class McpChainIk : SyncScript
{
    public string Bones { get; set; } = "";
    public Entity Target { get; set; }
    public int Iterations { get; set; } = 10;

    private SkeletonUpdater skeleton;
    private int[] chain;

    public override void Start()
    {
        skeleton = Entity.Get<ModelComponent>()?.Skeleton
            ?? throw new InvalidOperationException("McpChainIk needs a ModelComponent with a skeleton.");
        chain = Array.ConvertAll(Bones.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), Find);
        if (chain.Length < 2)
            throw new InvalidOperationException("McpChainIk needs at least two bones.");
    }

    public override void Update()
    {
        if (Target != null)
            Solve(skeleton, chain, Target.Transform.WorldMatrix.TranslationVector, Iterations);
    }

    public static void Solve(SkeletonUpdater skeleton, int[] chain, Vector3 target, int iterations)
    {
        skeleton.UpdateMatrices();
        int tip = chain[^1];
        for (int pass = 0; pass < iterations; pass++)
        {
            for (int i = chain.Length - 2; i >= 0; i--)
            {
                Vector3 joint = Position(skeleton, chain[i]);
                Vector3 from = Position(skeleton, tip) - joint, to = target - joint;
                if (from.LengthSquared() < 1e-12f || to.LengthSquared() < 1e-12f)
                    continue;
                from.Normalize();
                to.Normalize();
                Vector3 axis = Vector3.Cross(from, to);
                if (axis.LengthSquared() < 1e-12f)
                    continue;
                float angle = MathF.Acos(MathUtil.Clamp(Vector3.Dot(from, to), -1, 1));
                Rotate(skeleton, chain[i], Quaternion.RotationAxis(Vector3.Normalize(axis), angle));
                skeleton.UpdateMatrices();
            }
        }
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
