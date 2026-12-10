using System;
using Godot;

namespace SharpGazel;

public partial class SpeedView : CanvasLayer
{
    private static readonly Shader Retroscreen = GD.Load<Shader>("res://game/speed_blur.gdshader");
    private const double Response = 6.0;
    private const double CameraFar = 82.0;
    private const double EffectSpeedFraction = 0.70;

    [Export]
    public WorldEnvironment WorldEnvironment;
    [Export]
    public VisualEffects Effects = new();
    // Set to 0–1 in the Remote Inspector to preview the effects at a fixed speed. -1 follows the race.
    [Export(PropertyHint.Range, "-1.0,1.0,0.05")]
    public double PreviewSpeed = -1.0;
    // Trigger one camera kick in the Remote Inspector.
    [Export]
    public bool PreviewImpact = false;
    [Export(PropertyHint.Range, "30.0,66.0,1.0")]
    public double FogEndAtSpeed = 56.0;

    private MeshInstance3D _screen = new();
    private ShaderMaterial _material = new();
    internal Camera3D _camera;
    private double _baseFogEnd;
    private double _target = 0.0;
    private double _strength = 0.0;
    private SpeedStreaks _streaks = new();
    private Cab _cab;
    private CabMirrors _mirrors;

    internal void Prepare()
    {
        _camera = GetViewport().GetCamera3D();
        _cab = GetNode<Cab>("../Cab");
        _mirrors = _cab.GetNode("RearviewCameras") as CabMirrors;
        _camera.Far = (float)CameraFar;
        _baseFogEnd = WorldEnvironment.Environment.FogDepthEnd;
        _material.Shader = Retroscreen;
        var sky = WorldEnvironment.Environment.Sky.SkyMaterial as ShaderMaterial;
        var fogTint = WorldEnvironment.Environment.FogLightColor;
        sky.SetShaderParameter("fog_tint", fogTint);
        _material.SetShaderParameter("panorama", sky.GetShaderParameter("panorama"));
        _material.SetShaderParameter("fog_tint", fogTint);
        _material.RenderPriority = -127;
        _screen.Name = "RetroScreen";
        var quad = new QuadMesh();
        quad.Size = new Vector2(2.0f, 2.0f);
        _screen.Mesh = quad;
        _screen.MaterialOverride = _material;
        _screen.Layers = (uint)CabMirrors.CabLayer;
        _screen.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _screen.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        _screen.Position = _screen.Position with { Z = -1.0f };
        _camera.AddChild(_screen);
        _streaks.Name = "SpeedStreaks";
        AddChild(_streaks);
        _streaks.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    internal void SetSpeedFraction(double fraction)
    {
        _target = Mathf.SmoothStep(EffectSpeedFraction, 1.0, fraction);
    }

    internal void UpdateMirrors(bool warmAll = false)
    {
        _material.SetShaderParameter("mirror_regions", _mirrors.UpdateFeeds(_camera, warmAll));
    }

    public override void _Process(double delta)
    {
        _strength = Mathf.Lerp(_strength, _target, 1.0 - Math.Exp(-Response * delta));
        if (Math.Abs(_strength - _target) < 0.001)
        {
            _strength = _target;
        }
        ApplyEffect(delta);
    }

    private void ApplyEffect(double delta)
    {
        double visualStrength = PreviewSpeed >= 0.0 ? PreviewSpeed : _strength;
        var lineStrength = Mathf.SmoothStep(Effects.LineThreshold, 1.001, visualStrength) * 0.53;
        _cab.ApplyCameraEffects(Effects, PreviewSpeed);
        if (PreviewImpact)
        {
            PreviewImpact = false;
            _cab.Impact(1.0);
        }
        _camera.Fov = Effects.DynamicFov ? (float)Mathf.Lerp(Effects.BaseFov, Effects.MaximumFov, visualStrength) : (float)Effects.BaseFov;
        var fogEnd = Mathf.Lerp(_baseFogEnd, FogEndAtSpeed, visualStrength);
        WorldEnvironment.Environment.FogDepthEnd = (float)fogEnd;
        _material.SetShaderParameter("fog_end", fogEnd);
        _material.SetShaderParameter("strength", visualStrength * Effects.MotionBlur);
        _material.SetShaderParameter("vignette_strength", Effects.VignetteStrength);
        UpdateMirrors();
        _material.SetShaderParameter("pixel_height", Effects.Pixelation ? Effects.PixelHeight : 0.0);
        _material.SetShaderParameter("color_steps", Effects.ColorLevels - 1);
        _material.SetShaderParameter("posterization", Effects.Posterization ? Effects.PosterizationStrength : 0.0);
        _material.SetShaderParameter("dithering", Effects.Dithering);
        var forward = -_cab.GlobalBasis.Z;
        var facing = Mathf.SmoothStep(0.38, 0.92, forward.Dot(-_camera.GlobalBasis.Z));
        double flow = Effects.SpeedLines ? Math.Clamp(lineStrength * Effects.LineIntensity, 0.0, 1.0) : 0.0;
        var center = new Vector2(0.5f, 0.46f);
        if (flow * facing > 0.01)
        {
            var vanishingPoint = _camera.GlobalPosition + forward * 64.0f;
            center = (_camera.UnprojectPosition(vanishingPoint) / GetViewport().GetVisibleRect().Size).Clamp(new Vector2(0.22f, 0.25f), new Vector2(0.78f, 0.75f));
        }
        _streaks.Advance(delta, flow * facing, center, Effects);
    }
}
