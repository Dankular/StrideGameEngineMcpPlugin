using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Stride.BepuPhysics.Navigation.Components;
using Stride.BepuPhysics.Navigation.Processors;
using Stride.Core.Mathematics;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// Walks this entity over a navigation mesh built from the scene's static colliders: after Target,
/// or round Waypoints (entity names separated by commas). Needs Stride.BepuPhysics.Navigation.
/// Changes to static colliders after the first build are not picked up.
/// </summary>
public class McpNavAgent : SyncScript
{
    public Entity Target { get; set; }
    public string Waypoints { get; set; } = "";
    public float Speed { get; set; } = 3f;
    public float StopDistance { get; set; } = 0.5f;

    private static readonly ConditionalWeakTable<RecastMeshSystem, object> built = new();
    private RecastNavigationComponent agent;
    private Entity[] route = Array.Empty<Entity>();
    private int waypoint, frames;
    private Vector3 planned;

    public override void Start()
    {
        agent = Entity.Get<RecastNavigationComponent>();
        if (agent == null)
            Entity.Add(agent = new RecastNavigationComponent());
        route = Waypoints.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => Entity.Scene.Entities.FirstOrDefault(e => e.Name == name)
                ?? throw new InvalidOperationException($"No root entity named '{name}'."))
            .ToArray();
    }

    public override void Update()
    {
        // Give static colliders a couple of frames to reach the simulation before building.
        if (++frames < 3)
            return;
        var mesh = Services.GetService<RecastMeshSystem>();
        if (mesh == null)
            return;
        if (!built.TryGetValue(mesh, out _))
        {
            built.Add(mesh, null);
            mesh.RebuildNavMesh();
        }

        var goal = route.Length > 0 ? route[waypoint] : Target;
        if (goal == null)
            return;
        agent.Speed = Speed;
        Vector3 to = goal.Transform.WorldMatrix.TranslationVector;
        Vector3 offset = to - Entity.Transform.WorldMatrix.TranslationVector;
        offset.Y = 0;
        if (offset.Length() <= StopDistance)
        {
            agent.StopFollowingPath();
            if (route.Length > 0)
                waypoint = (waypoint + 1) % route.Length;
            planned = default;
            return;
        }

        if (agent.IsMoving && agent.Path.Count > 0 && Vector3.Distance(to, planned) < 0.5f)
            return;
        if (agent.TryFindPath(to))
        {
            planned = to;
            agent.StartFollowingPath();
        }
    }
}
