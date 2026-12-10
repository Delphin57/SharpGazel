using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class WheelRig : RefCounted
{
    private List<Node3D> _axles = [];
    private List<float> _radii = new();

    internal void Bind(Node3D vehicle)
    {
        // The FBX files contain one separate mesh per axle, with a pivot on the hub.
        foreach (Node node in vehicle.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = node as MeshInstance3D;
            var inVehicle = vehicle.GlobalTransform.AffineInverse() * mesh.GlobalTransform;
            var bounds = inVehicle * mesh.GetAabb();
            if (bounds.Size.X < 1.2 || bounds.Size.Y > 0.94 || bounds.Size.Z > 0.96 || bounds.GetCenter().Y > 0.52)
            {
                continue;
            }
            var axle = new Node3D();
            axle.Name = "WheelAxle";
            vehicle.AddChild(axle);
            axle.Position = vehicle.ToLocal(mesh.GlobalPosition);
            mesh.Reparent(axle, true);
            _axles.Add(axle);
            _radii.Add((float)(bounds.Size.Y * 0.5));
        }
    }

    internal void Roll(double distance)
    {
        for (int index = 0; index < _axles.Count; index++)
        {
            var axle = _axles[index];
            axle.Rotation = axle.Rotation with { X = (float)(Mathf.Wrap(axle.Rotation.X - distance / _radii[index], -Math.PI, Math.PI)) };
        }
    }
}
