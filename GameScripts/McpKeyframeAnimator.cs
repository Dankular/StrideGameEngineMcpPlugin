using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Rendering;

namespace McpScripts;

/// <summary>
/// Plays keyframes held as JSON: [{"time":0,"bone":"Head","rotation":[x,y,z]},{"time":1,"morph":"Smile","value":1}].
/// A key with neither bone nor morph moves this entity. Rotation is in degrees. Interpolation is linear.
/// </summary>
public class McpKeyframeAnimator : SyncScript
{
    public string Keys { get; set; } = "[]";
    public bool Loop { get; set; } = true;
    public float Speed { get; set; } = 1f;
    public bool Playing { get; set; } = true;

    private Timeline timeline;
    private SkeletonUpdater skeleton;
    private ModelComponent model;
    private float time;

    public override void Start()
    {
        timeline = Timeline.Parse(Keys);
        model = Entity.Get<ModelComponent>();
        skeleton = model?.Skeleton;
        foreach (var track in timeline.Tracks)
        {
            if ((track.Bone != null && BoneIndex(track.Bone) < 0) || (track.Morph != null && model == null))
                throw new InvalidOperationException($"This entity has no bone or morph for '{track.Bone ?? track.Morph}'.");
        }
    }

    public override void Update()
    {
        if (!Playing)
            return;
        time += (float)Game.UpdateTime.Elapsed.TotalSeconds * Speed;
        float at = Loop && timeline.Duration > 0 ? time % timeline.Duration : time;
        foreach (var track in timeline.Tracks)
        {
            if (track.Morph != null)
                model.SetMorphWeight(track.Morph, track.Sample(at).X);
            else if (track.Bone != null)
            {
                int node = BoneIndex(track.Bone);
                ref var local = ref skeleton.NodeTransformations[node].Transform;
                track.Apply(at, ref local.Position, ref local.Rotation, ref local.Scale);
            }
            else
                track.Apply(at, ref Entity.Transform.Position, ref Entity.Transform.Rotation, ref Entity.Transform.Scale);
        }
    }

    private int BoneIndex(string name) => skeleton == null ? -1 : Array.FindIndex(skeleton.Nodes, node => node.Name == name);
}

/// <summary>Keys grouped into one track per target and channel.</summary>
public sealed class Timeline
{
    public sealed class Track
    {
        public string Bone, Morph, Channel;
        public readonly List<(float Time, Vector3 Value)> Keys = new();

        public Vector3 Sample(float time)
        {
            var (from, to, amount) = Span(time);
            return Vector3.Lerp(from, to, amount);
        }

        public void Apply(float time, ref Vector3 position, ref Quaternion rotation, ref Vector3 scale)
        {
            var (from, to, amount) = Span(time);
            if (Channel == "position")
                position = Vector3.Lerp(from, to, amount);
            else if (Channel == "scale")
                scale = Vector3.Lerp(from, to, amount);
            else
                rotation = Quaternion.Slerp(Degrees(from), Degrees(to), amount);
        }

        private (Vector3, Vector3, float) Span(float time)
        {
            int next = Keys.FindIndex(key => key.Time >= time);
            if (next < 0)
                return (Keys[^1].Value, Keys[^1].Value, 0);
            if (next == 0)
                return (Keys[0].Value, Keys[0].Value, 0);
            var (start, end) = (Keys[next - 1], Keys[next]);
            return (start.Value, end.Value, (time - start.Time) / (end.Time - start.Time));
        }

        private static Quaternion Degrees(Vector3 angles) => Quaternion.RotationYawPitchRoll(
            MathUtil.DegreesToRadians(angles.Y), MathUtil.DegreesToRadians(angles.X), MathUtil.DegreesToRadians(angles.Z));
    }

    public List<Track> Tracks { get; } = new();
    public float Duration { get; private set; }

    public static Timeline Parse(string json)
    {
        var timeline = new Timeline();
        using var document = JsonDocument.Parse(json);
        foreach (var key in document.RootElement.EnumerateArray())
        {
            float time = key.GetProperty("time").GetSingle();
            string bone = key.TryGetProperty("bone", out var b) ? b.GetString() : null;
            string morph = key.TryGetProperty("morph", out var m) ? m.GetString() : null;
            if (time < 0)
                throw new FormatException("Key times cannot be negative.");
            if (morph != null)
                timeline.Add(null, morph, "value", time, new Vector3(key.GetProperty("value").GetSingle(), 0, 0));
            else
            {
                bool any = false;
                foreach (string channel in new[] { "position", "rotation", "scale" })
                {
                    if (!key.TryGetProperty(channel, out var value))
                        continue;
                    var v = value.EnumerateArray().Select(item => item.GetSingle()).ToArray();
                    if (v.Length != 3)
                        throw new FormatException($"'{channel}' needs three numbers.");
                    timeline.Add(bone, null, channel, time, new Vector3(v[0], v[1], v[2]));
                    any = true;
                }
                if (!any)
                    throw new FormatException("Each key needs position, rotation, scale, or morph and value.");
            }
        }
        foreach (var track in timeline.Tracks)
            track.Keys.Sort((a, c) => a.Time.CompareTo(c.Time));
        return timeline;
    }

    private void Add(string bone, string morph, string channel, float time, Vector3 value)
    {
        var track = Tracks.Find(t => t.Bone == bone && t.Morph == morph && t.Channel == channel);
        if (track == null)
            Tracks.Add(track = new Track { Bone = bone, Morph = morph, Channel = channel });
        track.Keys.RemoveAll(existing => existing.Time == time);
        track.Keys.Add((time, value));
        Duration = Math.Max(Duration, time);
    }
}
