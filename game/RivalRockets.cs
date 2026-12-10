using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RivalRockets : Node3D
{
    private static readonly PackedScene RocketModel = GD.Load<PackedScene>("res://audio/new/rocet.fbx");
    private static readonly AudioStreamOggVorbis RocketSound = GD.Load<AudioStreamOggVorbis>("res://audio/new/rocet1121.ogg");
    private static readonly Shader FlameShader = GD.Load<Shader>("res://game/rocket_flame.gdshader");
    private static readonly Texture2D SmokeTexture = GD.Load<Texture2D>("res://textures/rocket_smoke.png");
    private static readonly List<string> EngineMeshes = ["Cylinder_017", "Cylinder_018", "Cylinder_019"];
    private static readonly List<string> EngineNames = ["LeftEngine", "RightEngine", "RoofEngine"];
    private static readonly List<Vector3> StowedNozzles = [new Vector3(-0.56f, 1.31f, 2.10f), new Vector3(0.56f, 1.31f, 2.10f), new Vector3(0.0f, 1.77f, 2.10f)];
    private static readonly List<Vector3> ExtendedNozzles = [new Vector3(-1.07f, 1.38f, 3.08f), new Vector3(1.07f, 1.38f, 3.08f), new Vector3(0.0f, 2.35f, 3.02f)];
    private const double EngineScale = 0.46;
    private const double FlameLength = 2.6;
    private const double FlameStart = 0.76;
    private const double DeploySeconds = 0.62;
    private const double IgnitionSeconds = 0.17;
    private const double SmokeLifetime = 1.68;
    private const double RocketVolumeDb = -10.0;

    private sealed class EnginePod
    {
        internal Node3D Mount;
        internal MeshInstance3D Housing;
        internal MeshInstance3D Flame;
        internal ShaderMaterial FlameMaterial;
        internal CpuParticles3D Smoke;
    }

    private List<RivalRockets.EnginePod> _pods = [];
    private double _extension = 0.0;
    private double _power = 0.0;
    private bool _exhaustStopped = false;
    private AudioStreamPlayer3D _sound = new();

    public override void _Ready()
    {
        var source = RocketModel.Instantiate() as Node3D;
        AddChild(source);
        var flameMesh = new CylinderMesh();
        flameMesh.TopRadius = 0.012f;
        flameMesh.BottomRadius = 0.23f;
        flameMesh.Height = 1.0f;
        flameMesh.RadialSegments = 12;
        flameMesh.Rings = 4;
        flameMesh.CapTop = false;
        flameMesh.CapBottom = false;
        var smokeMesh = SmokeMesh();
        var smokeOpacity = new Gradient();
        smokeOpacity.Offsets = [
            0.0f,
            0.07f,
            0.45f,
            0.80f,
            1.0f,
        ];
        smokeOpacity.Colors = [
            new Color(1, 1, 1, 0.28f),
            new Color(1, 1, 1, 0.78f),
            new Color(1, 1, 1, 0.65f),
            new Color(1, 1, 1, 0.21f),
            new Color(1, 1, 1, 0.0f),
        ];
        var smokeGrowth = new Curve();
        smokeGrowth.MaxValue = 3.0f;
        smokeGrowth.AddPoint(new Vector2(0.0f, 0.68f));
        smokeGrowth.AddPoint(new Vector2(0.23f, 1.55f));
        smokeGrowth.AddPoint(new Vector2(1.0f, 2.70f));
        for (int index = 0; index < EngineMeshes.Count; index++)
        {
            var pod = new RivalRockets.EnginePod();
            pod.Mount = new Node3D();
            pod.Mount.Name = EngineNames[index];
            pod.Mount.Position = StowedNozzles[index];
            AddChild(pod.Mount);
            pod.Housing = source.GetNode(EngineMeshes[index]) as MeshInstance3D;
            var bounds = pod.Housing.Transform * pod.Housing.GetAabb();
            var nozzle = new Vector3(bounds.Position.X, bounds.GetCenter().Y, bounds.GetCenter().Z);
            var frame = new Basis(Vector3.Up, (float)(Math.PI * 0.5)).Scaled(Vector3.One * (float)EngineScale);
            pod.Housing.Reparent(pod.Mount, false);
            pod.Housing.Transform = new Transform3D(frame, -(frame * nozzle)) * pod.Housing.Transform;
            pod.Housing.Name = "Housing";
            var paint = ModelParts.Paint(pod.Housing, 0, new Color("656269"));
            paint.TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps;
            pod.Housing.Hide();

            pod.Flame = new MeshInstance3D();
            pod.Flame.Name = "Flame";
            pod.Flame.Mesh = flameMesh;
            pod.Flame.Rotation = pod.Flame.Rotation with { X = (float)(Math.PI * 0.5) };
            pod.Flame.Scale = pod.Flame.Scale with { Y = (float)FlameLength };
            pod.Flame.Position = pod.Flame.Position with { Z = (float)(FlameLength * 0.5 - 0.04) };
            pod.Flame.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            pod.FlameMaterial = new ShaderMaterial();
            pod.FlameMaterial.Shader = FlameShader;
            pod.FlameMaterial.SetShaderParameter("phase", index * 2.1);
            pod.Flame.MaterialOverride = pod.FlameMaterial;
            pod.Flame.Hide();
            pod.Mount.AddChild(pod.Flame);
            pod.Smoke = MakeSmoke(smokeMesh, smokeOpacity, smokeGrowth);
            pod.Mount.AddChild(pod.Smoke);
            _pods.Add(pod);
        }
        source.QueueFree();

        _sound.Name = "RocketSound";
        _sound.Position = new Vector3(0.0f, 1.52f, 2.8f);
        _sound.Stream = RocketSound;
        _sound.VolumeDb = -80.0f;
        _sound.UnitSize = 22.0f;
        _sound.MaxDistance = 74.0f;
        AudioEvents.AddEffectPlayer(this, _sound);
        SetProcess(false);
    }

    internal void Deploy()
    {
        SetProcess(true);
    }

    internal void Warmup(EventWarmup warmup)
    {
        foreach (EnginePod pod in _pods)
        {
            warmup.AddMesh(pod.Housing);
            warmup.AddMesh(pod.Flame);
            warmup.AddParticles(pod.Smoke);
        }
    }

    internal void StopExhaust()
    {
        if (_exhaustStopped)
        {
            return;
        }
        _exhaustStopped = true;
        foreach (RivalRockets.EnginePod pod in _pods)
        {
            pod.Flame.Hide();
            pod.Smoke.Emitting = false;
        }
    }

    public override void _Process(double delta)
    {
        _extension = Math.Min(1.0, _extension + delta / DeploySeconds);
        var travel = Mathf.SmoothStep(0.0, 1.0, _extension);
        var firing = travel >= FlameStart;
        if (firing)
        {
            _power = Math.Min(1.0, _power + delta / IgnitionSeconds);
        }
        for (int index = 0; index < _pods.Count; index++)
        {
            var pod = _pods[index];
            pod.Mount.Position = StowedNozzles[index].Lerp(ExtendedNozzles[index], (float)travel);
            pod.Housing.Visible = _extension > 0.0;
            pod.Flame.Visible = _power > 0.0 && !_exhaustStopped;
            pod.FlameMaterial.SetShaderParameter("power", _power);
            pod.Smoke.Emitting = firing && !_exhaustStopped;
            pod.Smoke.Visible = firing;
        }

        _sound.VolumeDb = (float)(RocketVolumeDb + Mathf.LinearToDb(Math.Max(0.0001, _power)));
        if (firing && !_sound.Playing)
        {
            AudioEvents.PlayEffect(_sound);
        }
        if (_extension == 1.0 && _power == 1.0)
        {
            SetProcess(false);
        }
    }

    private static QuadMesh SmokeMesh()
    {
        var material = new StandardMaterial3D();
        material.AlbedoTexture = SmokeTexture;
        material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles;
        material.BillboardKeepScale = true;
        material.VertexColorUseAsAlbedo = true;
        material.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps;
        var mesh = new QuadMesh();
        mesh.Size = new Vector2(1.66f, 1.66f);
        mesh.Material = material;
        return mesh;
    }

    private static CpuParticles3D MakeSmoke(QuadMesh mesh, Gradient opacity, Curve growth)
    {
        var smoke = new CpuParticles3D();
        smoke.Name = "Smoke";
        smoke.Position = smoke.Position with { Z = 0.95f };
        smoke.Mesh = mesh;
        smoke.Emitting = false;
        smoke.Hide();
        smoke.Amount = 64;
        smoke.Lifetime = SmokeLifetime;
        smoke.LifetimeRandomness = 0.13;
        smoke.Randomness = 0.35f;
        smoke.LocalCoords = false;
        smoke.DrawOrder = CpuParticles3D.DrawOrderEnum.ViewDepth;
        smoke.VisibilityAabb = new Aabb(new Vector3(-65.0f, -6.0f, -24.0f), new Vector3(130.0f, 20.0f, 110.0f));
        smoke.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        smoke.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        smoke.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere;
        smoke.EmissionSphereRadius = 0.19f;
        smoke.Direction = Vector3.Back;
        smoke.Spread = 20.0f;
        smoke.Gravity = new Vector3(0.0f, 0.68f, 0.0f);
        smoke.InitialVelocityMin = 1.6f;
        smoke.InitialVelocityMax = 4.7f;
        smoke.DampingMin = 0.35f;
        smoke.DampingMax = 0.8f;
        smoke.AngleMin = -180.0f;
        smoke.AngleMax = 180.0f;
        smoke.AngularVelocityMin = -38.0f;
        smoke.AngularVelocityMax = 38.0f;
        smoke.ScaleAmountMin = 0.86f;
        smoke.ScaleAmountMax = 1.16f;
        smoke.ScaleAmountCurve = growth;
        smoke.ColorRamp = opacity;
        return smoke;
    }
}
