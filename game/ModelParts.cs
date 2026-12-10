using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

internal static class ModelParts
{
    internal const double ForwardRotation = -Math.PI * 0.5;
    private static Dictionary<Texture2D, Texture2D> _reducedPalettes = new();

    internal static Node3D VehicleModel(Node3D parent, PackedScene source, double modelScale)
    {
        var pivot = new Node3D();
        parent.AddChild(pivot);
        var model = source.Instantiate() as Node3D;
        pivot.AddChild(model);
        model.Rotation = model.Rotation with { Y = (float)ForwardRotation };
        model.Scale = Vector3.One * (float)modelScale;
        var bounds = ModelBounds(pivot);
        model.Position = new Vector3(-bounds.GetCenter().X, -bounds.Position.Y, -bounds.GetCenter().Z);
        return pivot;
    }

    internal static Aabb ModelBounds(Node3D model)
    {
        var result = new Aabb();
        var first = true;
        foreach (Node child in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = child as MeshInstance3D;
            var localBounds = model.GlobalTransform.AffineInverse() * mesh.GlobalTransform * mesh.GetAabb();
            result = first ? localBounds : result.Merge(localBounds);
            first = false;
        }
        return result;
    }

    internal static StandardMaterial3D Paint(MeshInstance3D mesh, int index, Color color)
    {
        var imported = mesh.GetActiveMaterial(index) as StandardMaterial3D;
        var material = Blocks.Material(color);
        if (imported != null && (imported.AlbedoTexture != null || imported.AlbedoColor != Colors.White))
        {
            material = imported.Duplicate() as StandardMaterial3D;
            if (material.AlbedoTexture != null)
            {
                material.AlbedoTexture = PosterizedAlbedo(material.AlbedoTexture);
            }
        }
        mesh.SetSurfaceOverrideMaterial(index, material);
        return material;
    }

    internal static IEnumerable PreparePalettes(PackedScene scene)
    {
        var model = scene.Instantiate();
        try
        {
            foreach (Node child in model.FindChildren("*", "MeshInstance3D", true, false))
            {
                var part = (MeshInstance3D)child;
                for (int surface = 0; surface < (part.Mesh?.GetSurfaceCount() ?? 0); surface++)
                {
                    if (part.GetActiveMaterial(surface) is StandardMaterial3D material
                        && material.AlbedoTexture is Texture2D texture && !_reducedPalettes.ContainsKey(texture))
                    {
                        PosterizedAlbedo(texture);
                        yield return null;
                    }
                }
            }
        }
        finally
        {
            model.Free();
        }
        yield return null;
    }

    internal static Texture2D PosterizedAlbedo(Texture2D source)
    {
        if (_reducedPalettes.ContainsKey(source))
        {
            return _reducedPalettes[source];
        }
        using var pixels = source.GetImage();
        if (pixels == null || pixels.IsEmpty() || pixels.IsCompressed() && pixels.Decompress() != Error.Ok)
        {
            return source;
        }
        var withMipmaps = pixels.HasMipmaps();
        pixels.ClearMipmaps();
        var format = pixels.GetFormat();
        if (format is Image.Format.Rgb8 or Image.Format.Rgba8)
        {
            // Match Godot's RGBA4444 round trip without converting each pixel through Color.
            var data = pixels.GetData();
            for (int index = 0; index < data.Length; index++)
            {
                data[index] = (byte)(data[index] / 17 * 17);
            }
            pixels.SetData(pixels.GetWidth(), pixels.GetHeight(), false, format, data);
        }
        else
        {
            pixels.Convert(Image.Format.Rgba4444);
            pixels.Convert(Image.Format.Rgba8);
        }
        if (withMipmaps)
        {
            pixels.GenerateMipmaps();
        }
        var texture = ImageTexture.CreateFromImage(pixels);
        texture.ResourceName = System.IO.Path.GetFileNameWithoutExtension(System.IO.Path.GetFileName(source.ResourcePath)) + " (16 shades)";
        _reducedPalettes[source] = texture;
        return texture;
    }
}
