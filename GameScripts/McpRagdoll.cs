using System;
using System.Collections.Generic;
using System.Linq;
using Stride.BepuPhysics;
using Stride.BepuPhysics.Constraints;
using Stride.BepuPhysics.Definitions;
using Stride.BepuPhysics.Definitions.Colliders;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace McpScripts;

/// <summary>
/// Turns bones of this entity's skinned model into jointed physics bodies when Active is set.
/// Bones is a comma separated list; each bone joins to its nearest listed ancestor. Not the skeleton's first node.
/// </summary>
public class McpRagdoll : SyncScript
{
    public string Bones { get; set; } = "";
    public float Radius { get; set; } = 0.08f;
    public float SwingDegrees { get; set; } = 45f;
    public bool Active { get; set; }

    private sealed class Part
    {
        public int Node;
        public Part Parent;
        public int Depth;
        public Entity Entity;
        public BodyComponent Body;
        public Matrix Offset; // bone world = Offset * body world
        public Vector3 Joint, Direction;
    }

    private SkeletonUpdater skeleton;
    private readonly List<Part> parts = new();
    private static ushort nextGroup;

    public override void Start()
    {
        skeleton = Entity.Get<ModelComponent>()?.Skeleton
            ?? throw new InvalidOperationException("McpRagdoll needs a ModelComponent with a skeleton.");
    }

    public override void Update()
    {
        if (!Active)
            return;
        if (parts.Count == 0)
            Build();
        else
            Pose();
    }

    private void Build()
    {
        var nodes = skeleton.Nodes;
        var chosen = Bones.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => Array.FindIndex(nodes, node => node.Name == name) is var index && index > 0
                ? index
                : throw new InvalidOperationException($"No usable bone named '{name}'."))
            .Distinct().OrderBy(index => index).ToArray();
        if (chosen.Length == 0)
            throw new InvalidOperationException("McpRagdoll needs at least one bone.");
        Entity.Get<AnimationComponent>()?.PlayingAnimations.Clear();
        // On the first frame the skeleton may not have this entity's transform yet.
        Entity.Transform.UpdateWorldMatrix();
        skeleton.NodeTransformations[0].LocalMatrix = Entity.Transform.WorldMatrix;
        skeleton.UpdateMatrices();

        var byNode = new Dictionary<int, Part>();
        foreach (int node in chosen)
        {
            int up = nodes[node].ParentIndex;
            while (up >= 0 && !byNode.ContainsKey(up))
                up = nodes[up].ParentIndex;
            var parent = up >= 0 ? byNode[up] : null;
            byNode[node] = new Part { Node = node, Parent = parent, Depth = parent == null ? 0 : parent.Depth + 1 };
        }

        ushort group = ++nextGroup;
        foreach (Part part in byNode.Values.OrderBy(p => p.Node))
        {
            Vector3 start = Position(part.Node), end = End(part, byNode);
            Vector3 along = end - start;
            float length = along.Length();
            part.Joint = start;
            part.Direction = length > 1e-5f ? along / length : Vector3.UnitY;

            var compound = new CompoundCollider();
            compound.Colliders.Add(new CapsuleCollider { Radius = Radius, Length = MathF.Max(length - 2 * Radius, 0.01f) });
            // Neighbouring depths in one group do not collide, so joined capsules can overlap.
            part.Body = new BodyComponent { Collider = compound, CollisionGroup = new CollisionGroup { Id = group, IndexA = (ushort)part.Depth } };
            part.Entity = new Entity($"{Entity.Name}_ragdoll_{nodes[part.Node].Name}") { part.Body };
            part.Entity.Transform.Position = start + along * 0.5f;
            part.Entity.Transform.Rotation = FromUp(part.Direction);
            Entity.Scene.Entities.Add(part.Entity);

            Matrix body = Matrix.RotationQuaternion(part.Entity.Transform.Rotation) * Matrix.Translation(part.Entity.Transform.Position);
            part.Offset = skeleton.NodeTransformations[part.Node].WorldMatrix * Matrix.Invert(body);
            parts.Add(part);
        }

        foreach (Part part in parts.Where(p => p.Parent != null))
        {
            Part parent = part.Parent;
            part.Entity.Add(new BallSocketConstraintComponent
            {
                A = parent.Body,
                B = part.Body,
                LocalOffsetA = Local(parent, part.Joint - parent.Entity.Transform.Position),
                LocalOffsetB = Local(part, part.Joint - part.Entity.Transform.Position)
            });
            part.Entity.Add(new SwingLimitConstraintComponent
            {
                A = parent.Body,
                B = part.Body,
                AxisLocalA = Local(parent, part.Direction),
                AxisLocalB = Local(part, part.Direction),
                MaximumSwingAngle = MathUtil.DegreesToRadians(SwingDegrees),
                SpringFrequency = 15,
                SpringDampingRatio = 1
            });
        }
    }

    private void Pose()
    {
        foreach (Part part in parts)
        {
            Matrix body = Matrix.RotationQuaternion(part.Body.Orientation) * Matrix.Translation(part.Body.Position);
            int parent = skeleton.NodeTransformations[part.Node].ParentIndex;
            Matrix local = part.Offset * body * Matrix.Invert(skeleton.NodeTransformations[parent].WorldMatrix);
            ref var transform = ref skeleton.NodeTransformations[part.Node].Transform;
            local.Decompose(out transform.Scale, out transform.Rotation, out transform.Position);
            skeleton.UpdateMatrices();
        }
    }

    /// <summary>Where a bone's segment ends: the next ragdoll bone, else its first child, else onwards from its parent.</summary>
    private Vector3 End(Part part, Dictionary<int, Part> byNode)
    {
        Vector3 start = Position(part.Node);
        var listed = byNode.Values.Where(p => p.Parent == part).OrderBy(p => p.Node).Select(p => p.Node);
        var children = Enumerable.Range(0, skeleton.Nodes.Length).Where(i => skeleton.Nodes[i].ParentIndex == part.Node);
        foreach (int node in listed.Concat(children))
            if (Vector3.Distance(Position(node), start) > 1e-4f)
                return Position(node);
        Vector3 from = Position(skeleton.Nodes[part.Node].ParentIndex);
        return Vector3.Distance(from, start) > 1e-4f ? start + (start - from) * 0.5f : start + Vector3.UnitY * (4 * Radius);
    }

    private Vector3 Position(int node) => skeleton.NodeTransformations[node].WorldMatrix.TranslationVector;

    private static Vector3 Local(Part part, Vector3 world) =>
        Vector3.Transform(world, Quaternion.Conjugate(part.Entity.Transform.Rotation));

    private static Quaternion FromUp(Vector3 direction)
    {
        Vector3 axis = Vector3.Cross(Vector3.UnitY, direction);
        if (axis.LengthSquared() < 1e-10f)
            return direction.Y > 0 ? Quaternion.Identity : Quaternion.RotationAxis(Vector3.UnitX, MathF.PI);
        return Quaternion.RotationAxis(Vector3.Normalize(axis), MathF.Acos(MathUtil.Clamp(direction.Y, -1, 1)));
    }
}
