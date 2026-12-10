using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class Passenger : Node3D
{
    internal static readonly List<PackedScene> Models = [
        GD.Load<PackedScene>("res://people/pers1.fbx"),
        GD.Load<PackedScene>("res://people/pers2.fbx"),
        GD.Load<PackedScene>("res://people/pers3.fbx"),
        GD.Load<PackedScene>("res://people/pers4.fbx"),
        GD.Load<PackedScene>("res://people/pers5.fbx"),
    ];

    internal int Variant = -1;
    internal double Height = 1.65;
    internal double MaxWidth = 0.60;
    internal int RenderLayers = 1;
    private Node3D _meshRoot;

    internal void SetVariant(int index)
    {
        if (index == Variant)
        {
            return;
        }
        if (_meshRoot != null)
        {
            _meshRoot.Hide();
            _meshRoot.QueueFree();
        }
        Variant = index;
        _meshRoot = Models[Variant].Instantiate() as Node3D;
        AddChild(_meshRoot);
        _meshRoot.Rotation = _meshRoot.Rotation with { Y = (float)(Math.PI) };
        var bounds = _meshRoot.Transform * ModelParts.ModelBounds(_meshRoot);
        var factor = Height / bounds.Size.Y;
        var proportions = new Vector3((float)Math.Min(factor, MaxWidth / bounds.Size.X), (float)factor, (float)factor);
        _meshRoot.Scale = proportions;
        var center = bounds.GetCenter();
        _meshRoot.Position = -new Vector3(center.X, bounds.Position.Y, center.Z) * proportions;
        foreach (Node node in _meshRoot.FindChildren("*", "MeshInstance3D", true, false))
        {
            var part = node as MeshInstance3D;
            part.Layers = (uint)RenderLayers;
            part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            for (int surface = 0; surface < part.Mesh.GetSurfaceCount(); surface++)
            {
                var material = ModelParts.Paint(part, surface, new Color("a39c91"));
                material.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
            }
        }
    }

    internal void Pose(Vector3 at, Vector3 direction, double stride = 0.0, double motion = 0.0)
    {
        Position = at;
        if (new Vector2(direction.X, direction.Z).LengthSquared() > 0.000001)
        {
            Rotation = Rotation with { Y = (float)(Math.Atan2(-direction.X, -direction.Z)) };
        }
        var sway = Math.Sin(stride * Math.Tau);
        Rotation = Rotation with { Z = (float)(Mathf.DegToRad(13.0) * sway * motion) };
        Position = Position with { Y = (float)(Position.Y + Math.Abs(sway) * 0.045 * motion) };
    }
}
