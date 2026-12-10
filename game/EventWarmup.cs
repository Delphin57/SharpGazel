using Godot;

namespace SharpGazel;

internal sealed class EventWarmup
{
    internal SubViewport Viewport { get; }
    private readonly Node3D _objects = new();

    internal EventWarmup(Godot.Environment environment)
    {
        Viewport = new SubViewport
        {
            Name = "EventWarmup",
            Size = new Vector2I(96, 96),
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        Viewport.AddChild(new Camera3D { Current = true, Far = 20.0f });
        Viewport.AddChild(new WorldEnvironment { Environment = environment });
        Viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-45.0f, 20.0f, 0.0f) });
        Viewport.AddChild(_objects);
    }

    internal void AddMesh(MeshInstance3D source)
    {
        Aabb bounds = source.GetAabb();
        float scale = 2.0f / Mathf.Max(bounds.GetLongestAxisSize(), 0.01f);
        var mesh = new MeshInstance3D
        {
            Mesh = source.Mesh,
            MaterialOverride = source.MaterialOverride,
            CastShadow = source.CastShadow,
            Position = new Vector3(0, 0, -6.0f) - bounds.GetCenter() * scale,
            Scale = Vector3.One * scale,
        };
        for (int surface = 0; surface < source.Mesh.GetSurfaceCount(); surface++)
            mesh.SetSurfaceOverrideMaterial(surface, source.GetSurfaceOverrideMaterial(surface));
        _objects.AddChild(mesh);
    }

    internal void AddParticles(CpuParticles3D source)
    {
        var particles = (CpuParticles3D)source.Duplicate();
        particles.Position = new Vector3(0, 0, -6.0f);
        particles.Amount = 4;
        particles.Preprocess = 0.25;
        particles.LocalCoords = true;
        particles.Show();
        _objects.AddChild(particles);
        particles.Emitting = true;
    }

    internal void AddExplosion(AnimatedSprite3D sprite)
    {
        sprite.Position = new Vector3(0, 0, -6.0f);
        sprite.Scale = Vector3.One * 0.25f;
        _objects.AddChild(sprite);
    }

    internal void Clear()
    {
        foreach (Node child in _objects.GetChildren())
        {
            _objects.RemoveChild(child);
            child.QueueFree();
        }
    }
}
