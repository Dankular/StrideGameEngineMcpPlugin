using System;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace McpScripts;

/// <summary>
/// Two-bone inverse kinematics (arm or leg): bends and aims the chain so the end bone reaches Target.
/// A playing animation on the same bones may overwrite the result.
/// </summary>
public class McpTwoBoneIk : SyncScript
{
    public string RootBone { get; set; } = "";
    public string MidBone { get; set; } = "";
    public string EndBone { get; set; } = "";
    public Entity Target { get; set; }

    private SkeletonUpdater skeleton;
    private int root, mid, end;

    public override void Start()
    {
        skeleton = Entity.Get<ModelComponent>()?.Skeleton
            ?? throw new InvalidOperationException("McpTwoBoneIk needs a ModelComponent with a skeleton.");
        root = Find(RootBone);
        mid = Find(MidBone);
        end = Find(EndBone);
    }

    public override void Update()
    {
        if (Target != null)
            Solve(skeleton, root, mid, end, Target.Transform.WorldMatrix.TranslationVector);
    }

    private int Find(string name)
    {
        int index = Array.FindIndex(skeleton.Nodes, node => node.Name == name);
        return index >= 0 ? index : throw new InvalidOperationException($"No bone named '{name}'.");
    }

    public static void Solve(SkeletonUpdater skeleton, int root, int mid, int end, Vector3 target)
    {
        skeleton.UpdateMatrices();
        Vector3 a = Position(skeleton, root), b = Position(skeleton, mid), c = Position(skeleton, end);
        float upper = Vector3.Distance(a, b), lower = Vector3.Distance(b, c);
        if (upper < 1e-6f || lower < 1e-6f)
            return;

        // 1. Bend the middle joint until the chain is as long as the distance to the target.
        float reach = MathUtil.Clamp(Vector3.Distance(a, target), Math.Abs(upper - lower) + 1e-5f, upper + lower - 1e-5f);
        float wanted = MathF.Acos(MathUtil.Clamp((upper * upper + lower * lower - reach * reach) / (2 * upper * lower), -1, 1));
        Vector3 toRoot = Vector3.Normalize(a - b), toEnd = Vector3.Normalize(c - b);
        float current = MathF.Acos(MathUtil.Clamp(Vector3.Dot(toRoot, toEnd), -1, 1));
        Vector3 axis = Vector3.Cross(toRoot, toEnd);
        if (axis.LengthSquared() < 1e-10f)
            axis = Vector3.Cross(toRoot, Math.Abs(toRoot.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
        Rotate(skeleton, mid, Quaternion.RotationAxis(Vector3.Normalize(axis), wanted - current));

        // 2. Swing the root so the end points at the target.
        skeleton.UpdateMatrices();
        Vector3 from = Vector3.Normalize(Position(skeleton, end) - a), to = Vector3.Normalize(target - a);
        Vector3 swing = Vector3.Cross(from, to);
        if (swing.LengthSquared() > 1e-12f)
        {
            float angle = MathF.Acos(MathUtil.Clamp(Vector3.Dot(from, to), -1, 1));
            Rotate(skeleton, root, Quaternion.RotationAxis(Vector3.Normalize(swing), angle));
        }
        skeleton.UpdateMatrices();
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
