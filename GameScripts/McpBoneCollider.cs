using System;
using Stride.BepuPhysics;
using Stride.Core.Mathematics;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// Drives this entity's kinematic body so it follows a bone of Model. A physics body does not follow
/// a ModelNodeLinkComponent, so the pose has to be pushed to the simulation every frame.
/// </summary>
public class McpBoneCollider : SyncScript
{
    public ModelComponent Model { get; set; }
    public string Bone { get; set; } = "";
    /// <summary>Position relative to the bone, in the bone's axes.</summary>
    public Vector3 Offset { get; set; }

    private BodyComponent body;
    private int bone;
    private bool placed;

    public override void Start()
    {
        body = Entity.Get<BodyComponent>()
            ?? throw new InvalidOperationException("McpBoneCollider needs a kinematic BodyComponent.");
        var nodes = Model?.Skeleton?.Nodes ?? throw new InvalidOperationException("McpBoneCollider needs a skinned Model.");
        bone = Array.FindIndex(nodes, node => node.Name == Bone);
        if (bone < 0)
            throw new InvalidOperationException($"No bone named '{Bone}'.");
    }

    public override void Update()
    {
        if (!placed)
        {
            // On the first frame the skeleton may not have the model's transform yet.
            Model.Entity.Transform.UpdateWorldMatrix();
            Model.Skeleton.NodeTransformations[0].LocalMatrix = Model.Entity.Transform.WorldMatrix;
            Model.Skeleton.UpdateMatrices();
        }
        Matrix world = Model.Skeleton.NodeTransformations[bone].WorldMatrix;
        world.Decompose(out _, out Quaternion rotation, out Vector3 position);
        position += Vector3.Transform(Offset, rotation);
        if (placed)
            body.SetTargetPose(position, rotation);
        else
            body.Teleport(position, rotation);
        placed = true;
    }
}
