using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

internal static class Blocks
{
	internal static StandardMaterial3D Material(Color color)
	{
		var surface = new StandardMaterial3D();
		surface.AlbedoColor = color;
		surface.Roughness = 0.86f;
		return surface;
	}

	internal static MeshInstance3D Box(Node3D parent, string partName, Vector3 size, Vector3 center, Material surface)
	{
		var shape = new BoxMesh();
		shape.Size = size;
		var part = new MeshInstance3D();
		part.Name = partName;
		part.Mesh = shape;
		part.MaterialOverride = surface;
		part.Position = center;
		parent.AddChild(part);
		return part;
	}
}
