using System;
using Stride.Animations;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// Plays the clips on this entity's AnimationComponent. Change <see cref="Clip"/> at runtime to
/// cross-fade; set <see cref="LayerClip"/> and <see cref="LayerWeight"/> to blend a second clip on top.
/// </summary>
public class McpAnimationPlayer : SyncScript
{
    public string Clip { get; set; } = "";
    public float FadeSeconds { get; set; } = 0.25f;
    public float Speed { get; set; } = 1f;
    public bool Loop { get; set; } = true;
    public string LayerClip { get; set; } = "";
    public float LayerWeight { get; set; }

    private AnimationComponent animation;
    private PlayingAnimation main;
    private PlayingAnimation layer;
    private string mainName = "";
    private string layerName = "";

    public override void Start()
    {
        animation = Entity.Get<AnimationComponent>()
            ?? throw new InvalidOperationException("McpAnimationPlayer needs an AnimationComponent.");
    }

    public override void Update()
    {
        if (Clip != mainName && animation.Animations.ContainsKey(Clip))
        {
            main = animation.Crossfade(Clip, TimeSpan.FromSeconds(FadeSeconds));
            mainName = Clip;
            layer = null; // a cross-fade removes other playing clips
            layerName = "";
        }

        if (LayerClip != layerName)
        {
            if (layer != null)
                animation.PlayingAnimations.Remove(layer);
            layer = null;
            if (animation.Animations.ContainsKey(LayerClip))
                layer = animation.Blend(LayerClip, LayerWeight, TimeSpan.FromSeconds(FadeSeconds));
            layerName = LayerClip;
        }

        Apply(main);
        Apply(layer);
        if (layer != null)
            layer.Weight = LayerWeight;
    }

    private void Apply(PlayingAnimation playing)
    {
        if (playing == null)
            return;
        playing.TimeFactor = Speed;
        playing.RepeatMode = Loop ? AnimationRepeatMode.LoopInfinite : AnimationRepeatMode.PlayOnce;
    }
}
