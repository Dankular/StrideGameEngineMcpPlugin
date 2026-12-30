using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// A cutscene timeline held as JSON. {"time":0,"camera":"Wide"} cuts to that entity's camera;
/// {"time":2,"entity":"Door","component":"McpKeyframeAnimator","set":{"Playing":true}} sets script properties;
/// {"time":3,"entity":"Speaker","component":"AudioEmitterComponent","play":"Boom"} plays an emitter's sound.
/// Give every cutscene camera the same camera slot.
/// </summary>
public class McpSequencer : SyncScript
{
    public string Events { get; set; } = "[]";
    public bool Playing { get; set; } = true;

    private readonly List<(float Time, Action Run)> events = new();
    private readonly List<CameraComponent> cameras = new();
    private float time;
    private int next;
    private bool prepared;

    public override void Update()
    {
        if (!Playing)
            return;
        if (!prepared)
            Prepare();
        time += (float)Game.UpdateTime.Elapsed.TotalSeconds;
        while (next < events.Count && events[next].Time <= time)
            events[next++].Run();
    }

    private void Prepare()
    {
        using var document = JsonDocument.Parse(Events);
        foreach (var item in document.RootElement.EnumerateArray())
        {
            float at = item.GetProperty("time").GetSingle();
            if (item.TryGetProperty("camera", out var cameraName))
            {
                var camera = Find(cameraName.GetString()).Get<CameraComponent>()
                    ?? throw new InvalidOperationException($"'{cameraName}' has no camera.");
                cameras.Add(camera);
                events.Add((at, () =>
                {
                    foreach (var other in cameras)
                        other.Enabled = other == camera;
                }));
                continue;
            }

            string entityName = item.GetProperty("entity").GetString();
            string componentName = item.GetProperty("component").GetString();
            var component = Find(entityName).Components.FirstOrDefault(c => c.GetType().Name == componentName)
                ?? throw new InvalidOperationException($"'{entityName}' has no {componentName}.");
            if (item.TryGetProperty("play", out var soundName))
            {
                // Reflection keeps Stride.Audio optional: emitter["name"].Play().
                var indexer = component.GetType().GetProperty("Item", new[] { typeof(string) })
                    ?? throw new InvalidOperationException($"{componentName} has no named sounds.");
                string sound = soundName.GetString();
                events.Add((at, () =>
                {
                    object controller = indexer.GetValue(component, new object[] { sound });
                    controller.GetType().GetMethod("Play", Type.EmptyTypes).Invoke(controller, null);
                }));
                continue;
            }

            foreach (var setting in item.GetProperty("set").EnumerateObject())
            {
                var property = component.GetType().GetProperty(setting.Name)
                    ?? throw new InvalidOperationException($"{componentName} has no '{setting.Name}'.");
                object value = setting.Value.Deserialize(property.PropertyType);
                events.Add((at, () => property.SetValue(component, value)));
            }
        }

        // A stable sort keeps the written order for events at the same time.
        var ordered = events.OrderBy(e => e.Time).ToList();
        events.Clear();
        events.AddRange(ordered);
        prepared = true;
    }

    private Entity Find(string name)
    {
        var pending = new Stack<Entity>(Entity.Scene.Entities);
        while (pending.Count > 0)
        {
            var entity = pending.Pop();
            if (entity.Name == name)
                return entity;
            foreach (var child in entity.Transform.Children)
                pending.Push(child.Entity);
        }
        throw new InvalidOperationException($"No entity named '{name}' in this scene.");
    }
}
