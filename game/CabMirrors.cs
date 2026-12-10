using System;
using System.Collections.Generic;
using Godot;

namespace SharpGazel;

public partial class CabMirrors : Node
{
    internal const int CabLayer = 1 << 19;
    private static readonly List<string> MirrorNames = ["LeftMirror", "CenterMirror", "RightMirror"];
    private const int FeedHeight = 256;

    private Node3D _body;
    private List<SubViewport> _viewports = [];
    private List<Camera3D> _cameras = [];
    private List<Transform3D> _mounts = [];
    private List<List<Vector3>> _paneVertices = [];

    internal void Bind(Node3D body, Node3D model)
    {
        _body = body;
        foreach (GeometryInstance3D part in body.FindChildren("*", "GeometryInstance3D", true, false))
        {
            part.Layers = (uint)CabLayer;
        }

        var glass = model.FindChildren("*", "MeshInstance3D", true, false)[0] as MeshInstance3D;
        var toCab = body.GlobalTransform.AffineInverse() * glass.GlobalTransform;
        var source = glass.Mesh.SurfaceGetArrays(0);
        List<Vector3> vertices = new List<Vector3>((Vector3[])source[(int)Mesh.ArrayType.Vertex]);
        List<int> indices = new List<int>((int[])source[(int)Mesh.ArrayType.Index]);
        var cabPoints = new List<Vector3>();
        foreach (Vector3 vertex in vertices)
        {
            cabPoints.Add(toCab * vertex);
        }

        // The FBX stores all three panes in one surface. Separate them by their place on the cab.
        List<List<int>> panes = [new List<int>(), new List<int>(), new List<int>()];
        for (int offset = 0; offset < indices.Count; offset += 3)
        {
            double x = cabPoints[indices[offset]].X;
            var pane = 1;
            if (Math.Abs(x) > 0.6)
            {
                pane = x < 0.0 ? 0 : 2;
            }
            for (int corner = 0; corner < 3; corner++)
            {
                panes[pane].Add(indices[offset + corner]);
            }
        }

        var reflectiveMesh = new ArrayMesh();
        List<StandardMaterial3D> materials = [];
        for (int index = 0; index < MirrorNames.Count; index++)
        {
            var axes = PaneAxes(cabPoints, panes[index]);
            var bounds = new Aabb(cabPoints[panes[index][0]], Vector3.Zero);
            var points = new List<Vector3>();
            var low = Vector2.Inf;
            var high = -Vector2.Inf;
            foreach (int corner in panes[index])
            {
                var point = cabPoints[corner];
                bounds = bounds.Expand(point);
                var projected = new Vector2(point.Dot(axes.X), point.Dot(axes.Y));
                low = low.Min(projected);
                high = high.Max(projected);
                if (!points.Contains(point))
                {
                    points.Add(point);
                }
            }
            _paneVertices.Add(points);
            var pane = new SurfaceTool();
            pane.Begin(Mesh.PrimitiveType.Triangles);
            foreach (int corner in panes[index])
            {
                var point = cabPoints[corner];
                pane.SetUV(new Vector2((float)Mathf.InverseLerp(high.X, low.X, point.Dot(axes.X)), (float)Mathf.InverseLerp(high.Y, low.Y, point.Dot(axes.Y))));
                pane.AddVertex(vertices[corner]);
            }
            pane.Index();
            pane.Commit(reflectiveMesh);
            reflectiveMesh.SurfaceSetName(index, MirrorNames[index]);
            double aspect = (high.X - low.X) / (high.Y - low.Y);
            materials.Add(MakeFeed(index, bounds.GetCenter(), aspect));
        }

        glass.Mesh = reflectiveMesh;
        glass.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        for (int index = 0; index < materials.Count; index++)
        {
            glass.SetSurfaceOverrideMaterial(index, materials[index]);
        }
    }

    private Basis PaneAxes(List<Vector3> points, List<int> corners)
    {
        var normal = Vector3.Zero;
        for (int index = 0; index < corners.Count; index += 3)
        {
            var start = points[corners[index]];
            normal += (points[corners[index + 1]] - start).Cross(points[corners[index + 2]] - start);
        }
        normal = normal.Normalized();
        if (normal.Z < 0.0)
        {
            normal = -normal;
        }
        var right = Vector3.Up.Cross(normal).Normalized();
        return new Basis(right, normal.Cross(right), normal);
    }

    internal StandardMaterial3D MakeFeed(int index, Vector3 center, double aspect)
    {
        var side = index - 1;
        var viewport = new SubViewport();
        viewport.Name = MirrorNames[index] + "View";
        viewport.Size = new Vector2I(Mathf.RoundToInt(FeedHeight * aspect), FeedHeight);
        viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        AddChild(viewport);

        var camera = new Camera3D();
        camera.CullMask &= ~(uint)CabLayer;
        camera.KeepAspect = side == 0 ? Camera3D.KeepAspectEnum.Width : Camera3D.KeepAspectEnum.Height;
        camera.Fov = side == 0 ? 77.0f : 94.0f;
        camera.Near = 0.09f;
        camera.Far = 79.0f;
        viewport.AddChild(camera);
        camera.MakeCurrent();
        Vector3 at = side == 0 ? new Vector3(0, center.Y, 2.55f) : center + new Vector3((float)(side * 0.22), 0.1f, 0);
        var looking = new Vector3((float)(side * 0.20), -0.15f, 1.0f);
        _mounts.Add(new Transform3D(Basis.LookingAt(looking), at));
        _cameras.Add(camera);
        _viewports.Add(viewport);

        var material = new StandardMaterial3D();
        material.ResourceName = MirrorNames[index];
        material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        material.AlbedoTexture = viewport.GetTexture();
        material.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        material.TextureRepeat = false;
        return material;
    }

    internal Vector4[] UpdateFeeds(Camera3D camera, bool warmAll = false)
    {
        var regions = new Vector4[MirrorNames.Count];
        var size = camera.GetViewport().GetVisibleRect().Size;
        var screen = new Rect2(Vector2.Zero, size);
        var bodyTransform = _body.GlobalTransform;
        for (int index = 0; index < _paneVertices.Count; index++)
        {
            var low = Vector2.Inf;
            var high = -Vector2.Inf;
            foreach (Vector3 vertex in _paneVertices[index])
            {
                var point = bodyTransform * vertex;
                if (!camera.IsPositionBehind(point))
                {
                    var pixel = camera.UnprojectPosition(point);
                    low = low.Min(pixel);
                    high = high.Max(pixel);
                }
            }
            bool visible = low.IsFinite() && new Rect2(low - Vector2.One, high - low + 2.0f * Vector2.One).Intersects(screen);
            bool update = visible || warmAll;
            if (update)
                _cameras[index].GlobalTransform = bodyTransform * _mounts[index];
            var mode = update ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
            if (_viewports[index].RenderTargetUpdateMode != mode)
                _viewports[index].RenderTargetUpdateMode = mode;

            if (!visible)
            {
                regions[index] = new Vector4(1, 1, 0, 0);
                continue;
            }
            low = (low - Vector2.One) / size;
            high = (high + Vector2.One) / size;
            regions[index] = new Vector4(low.X, low.Y, high.X, high.Y);
        }
        return regions;
    }
}
