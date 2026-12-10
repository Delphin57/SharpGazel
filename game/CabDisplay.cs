using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class CabDisplay : Control
{
    public enum Kind
    {
        Route,
        Speedometer,
        Manifest,
    }

    internal static readonly Font Font = GD.Load<Font>("res://fonts/vcrosdmonorus_vhsicons.ttf");
    private static readonly Shader SurfaceShader = GD.Load<Shader>("res://game/instrument_surface.gdshader");
    private static readonly Color Ink = new Color("0b2120");
    internal static readonly Color Light = new Color("49ff5f");
    private static readonly Color Muted = new Color("34d674");
    private static readonly Color Line = new Color("287649");
    private static readonly Color RouteLine = new Color("39d069");
    private static readonly Color Active = new Color("ffae00");
    internal static readonly Color Departure = Colors.Red;
    private static readonly Color ScoreGain = new Color("27ff43");
    private static readonly Color ScoreLoss = new Color("ff2525");
    private const double ScoreChangeSeconds = 0.9;
    private const double MapFeedTop = 47.0;
    private const double MapFeedBottom = 230.0;
    private const double MapFeedHeight = MapFeedBottom - MapFeedTop;
    private const double MapCursorY = 114.0;
    private const double MapRowSpacing = 68.0;
    private const double MapBendLimit = 14.0;
    private static readonly double MapBendAngle = Mathf.DegToRad(42.0);
    private const int MapCurveSteps = 16;

    internal MeshInstance3D Surface;
    private CabDisplay.Kind _kind;
    private SubViewport _viewport;
    private ShaderMaterial _material;
    private bool _powered = false;
    private Control _mapFeed;
    private List<string> _names = new();
    private List<float> _distances = new();
    private Func<double, Transform3D> _roadSample;
    internal double _finishDistance = 0.0;
    private int _speed = -1;
    private double _marker = 0.0;
    private double _mapBend = 0.0;
    private bool _finish = false;
    private int _stop = 0;
    private string _status = "";
    private bool _departing = false;
    private bool _stopWarning = false;
    private bool _warningLit = false;
    private int _score = 0;
    private int _passengers = 0;
    private int _capacity = 0;
    private int _scoreChange = 0;
    private double _scoreChangeLeft = 0.0;

    internal void Bind(Node3D model, CabDisplay.Kind kind)
    {
        _kind = kind;
        _viewport = new SubViewport();
        _viewport.Name = "InstrumentContent";
        _viewport.Disable3D = true;
        switch (_kind)
        {
            case CabDisplay.Kind.Route:
            {
                _viewport.Size = new Vector2I(400, 280);
                break;
            }
            case CabDisplay.Kind.Speedometer:
            {
                _viewport.Size = new Vector2I(192, 192);
                break;
            }
            case CabDisplay.Kind.Manifest:
            {
                _viewport.Size = new Vector2I(384, 160);
                break;
            }
        }
        model.AddChild(_viewport);
        _viewport.AddChild(this);
        SetProcess(false);
        Size = (Vector2)_viewport.Size;
        Surface = model.FindChildren("*", "MeshInstance3D", true, false)[0] as MeshInstance3D;
        ProjectTexture(Surface);
        if (_kind == CabDisplay.Kind.Route)
        {
            BuildMapFeed();
        }
        Refresh();
    }

    internal void ConfigureRoute(List<string> stopNames, List<float> stopDistances, double finishDistance, Func<double, Transform3D> roadSample)
    {
        _names = stopNames;
        _distances = stopDistances;
        _finishDistance = finishDistance;
        _roadSample = roadSample;
        Refresh();
    }

    internal void PowerOn()
    {
        _powered = true;
        _material.SetShaderParameter("powered_on", true);
        Refresh();
    }

    internal void UpdateSpeed(double speed)
    {
        var kmh = Mathf.RoundToInt(speed * 3.6);
        if (_speed == kmh)
        {
            return;
        }
        _speed = kmh;
        Refresh();
    }

    internal void UpdateManifest(int score, int passengers, int capacity)
    {
        if (_score == score && _passengers == passengers && _capacity == capacity)
        {
            return;
        }
        if (_capacity > 0 && _score != score)
        {
            _scoreChange = score - _score;
            _scoreChangeLeft = ScoreChangeSeconds;
            SetProcess(true);
        }
        _score = score;
        _passengers = passengers;
        _capacity = capacity;
        Refresh();
    }

    public override void _Process(double delta)
    {
        _scoreChangeLeft -= delta;
        if (_scoreChangeLeft <= 0.0)
        {
            _scoreChange = 0;
            SetProcess(false);
            Refresh();
        }
    }

    internal void UpdatePosition(double progress, int stopIndex, string status, bool departing, bool stopWarning, bool warningLit)
    {
        var marker = 0.0;
        if (!(_distances.Count == 0))
        {
            var index = 0;
            while (index < _distances.Count && progress >= _distances[index])
            {
                index += 1;
            }
            double start = index > 0 ? _distances[index - 1] : 0.0;
            double end = index < _distances.Count ? _distances[index] : _finishDistance;
            var fraction = Math.Clamp(Mathf.InverseLerp(start, end, progress), 0.0, 1.0);
            marker = Mathf.Snapped((index + fraction) * MapRowSpacing, 0.125);
        }
        var bend = LocalRoadBend(progress);
        var finish = stopIndex >= _distances.Count;
        if (_marker == marker && _mapBend == bend && _stop == stopIndex && _status == status && _finish == finish && _departing == departing && _stopWarning == stopWarning && _warningLit == warningLit)
        {
            return;
        }
        _marker = marker;
        _mapBend = bend;
        _stop = stopIndex;
        _status = status;
        _finish = finish;
        _departing = departing;
        _stopWarning = stopWarning;
        _warningLit = warningLit;
        _mapFeed.Visible = !(departing || stopWarning);
        Refresh();
    }

    private double LocalRoadBend(double progress)
    {
        if (!(_roadSample != null))
        {
            return 0.0;
        }
        // Show the nearby change of heading at a readable scale on the small screen.
        Transform3D before = _roadSample(Math.Clamp(progress - 8.0, 0.0, _finishDistance));
        Transform3D ahead = _roadSample(Math.Clamp(progress + 32.0, 0.0, _finishDistance));
        var forward = -ahead.Basis.Z;
        var angle = Math.Atan2(before.Basis.X.Dot(forward), -before.Basis.Z.Dot(forward));
        return Mathf.Snapped(MapBendLimit * Math.Clamp(angle / MapBendAngle, -1.0, 1.0), 0.25);
    }

    private void BuildMapFeed()
    {
        var window = new Control();
        window.Position = new Vector2(0, (float)MapFeedTop);
        window.Size = new Vector2(Size.X, (float)MapFeedHeight);
        window.ClipContents = true;
        AddChild(window);
        _mapFeed = new Control();
        window.AddChild(_mapFeed);
        _mapFeed.Draw += DrawMapFeed;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Ink);
        if (_kind == CabDisplay.Kind.Manifest)
        {
            DrawManifest();
            return;
        }
        if (_kind == CabDisplay.Kind.Speedometer)
        {
            Centered(Math.Max(_speed, 0).ToString(), 113, 58, Light);
            Centered("КМ/Ч", 143, 19, Muted);
            return;
        }
        DrawRect(new Rect2(7, 7, 386, 266), Line, false, 2.0f);
        if (_departing)
        {
            Centered("ГОНИТЕ!", 168, 70, Departure);
            return;
        }
        if (_stopWarning)
        {
            Centered("ОСТАНОВКА", 102, 54, Active);
            Centered(_names[_stop], 156, 34, Light);
            if (_warningLit)
            {
                DrawString(Font, new Vector2(102, 231), "!", HorizontalAlignment.Left, -1, 58, Active);
            }
            DrawLine(new Vector2(162, 211), new Vector2(259, 211), Active, 9.0f);
            DrawPolyline([new Vector2(234, 188), new Vector2(259, 211), new Vector2(234, 234)], Active, 9.0f);
            return;
        }
        Centered("МАРШРУТ", 36, 28, Light);
        DrawLine(new Vector2(18, 235), new Vector2(382, 235), Line, 2);
        Centered(_status, 263, 28, Light);
    }

    private void DrawManifest()
    {
        var half = Size.X * 0.5;
        DrawRect(new Rect2(new Vector2(5, 5), Size - new Vector2(10, 10)), Line, false, 2.0f);
        DrawLine(new Vector2((float)half, 16), new Vector2((float)half, Size.Y - 16), Line, 2.0f);
        Centered("ОЧКИ", 39, 32, Muted, 0.0, half);
        Centered("В САЛОНЕ", 39, 32, Muted, half, half);
        Centered(_score.ToString(), 106, 62, Light, 0.0, half);
        Centered($"{_passengers}/{_capacity}", 106, 58, Light, half, half);
        if (_scoreChange != 0)
        {
            Color color = _scoreChange > 0 ? ScoreGain : ScoreLoss;
            Centered($"{_scoreChange:+0;-0;0}", 142, 30, color, 0.0, half);
        }
    }

    private void DrawMapFeed()
    {
        if (!(_roadSample != null))
        {
            return;
        }
        var startY = MapCursorY + _marker;
        var finishY = startY - (_names.Count + 1) * MapRowSpacing;
        if (finishY < MapCursorY)
        {
            _mapFeed.DrawPolyline(MapCurve(Math.Max(0.0, finishY), MapCursorY).ToArray(), RouteLine, 5.0f, true);
        }
        if (startY > MapCursorY)
        {
            _mapFeed.DrawPolyline(MapCurve(MapCursorY, Math.Min(MapFeedHeight, startY)).ToArray(), Line, 5.0f, true);
        }
        DrawStop(0, "Старт", Muted);
        for (int index = 0; index < _names.Count; index++)
        {
            Color color = index == _stop ? Active : index < _stop ? Muted : Light;
            DrawStop(index + 1, _names[index], color);
        }
        DrawStop(_names.Count + 1, "Конечная", _finish ? Active : Light);
        var cursor = MapPoint(MapCursorY);
        _mapFeed.DrawColoredPolygon([cursor + new Vector2(0, -11), cursor + new Vector2(8, 8), cursor + new Vector2(-8, 8)], Active);
    }

    internal List<Vector2> MapCurve(double from, double to)
    {
        var points = new List<Vector2>();
        for (int step = 0; step < MapCurveSteps + 1; step++)
        {
            points.Add(MapPoint(Mathf.Lerp(from, to, step / MapCurveSteps)));
        }
        return points;
    }

    private Vector2 MapPoint(double y)
    {
        var ahead = (MapCursorY - y) / MapCursorY;
        var steering = ahead * (0.50 + 0.50 * Math.Abs(ahead));
        return new Vector2((float)(Size.X * 0.5 + _mapBend * steering), (float)y);
    }

    internal void DrawStop(int index, string textValue, Color color)
    {
        var y = MapCursorY + _marker - index * MapRowSpacing;
        if (y < 0.0 || y > MapFeedHeight)
        {
            return;
        }
        var point = MapPoint(y);
        var labelX = Size.X * 0.5 + MapBendLimit + 16.0;
        _mapFeed.DrawCircle(point, 5, color);
        _mapFeed.DrawLine(point + new Vector2(7, 0), new Vector2((float)(labelX - 6), (float)y), Line, 1.5f);
        DrawFitted(_mapFeed, new Vector2((float)labelX, (float)(y + 8)), textValue, 28, color);
    }

    internal void DrawFitted(Control canvas, Vector2 at, string textValue, int fontSize, Color color)
    {
        var available = Size.X - 18.0 - at.X;
        double width = Font.GetStringSize(textValue, HorizontalAlignment.Left, -1, fontSize).X;
        int fittedSize = width > available ? Math.Max(1, Mathf.FloorToInt(fontSize * available / width)) : fontSize;
        canvas.DrawString(Font, at, textValue, HorizontalAlignment.Left, -1, fittedSize, color);
    }

    private void Centered(string textValue, double baseline, int fontSize, Color color, double left = 0.0, double span = 0.0)
    {
        var width = (span > 0.0 ? span : Size.X) - 36.0;
        double textWidth = Font.GetStringSize(textValue, HorizontalAlignment.Left, -1, fontSize).X;
        int fittedSize = textWidth > width ? Math.Max(1, Mathf.FloorToInt(fontSize * width / textWidth)) : fontSize;
        DrawString(Font, new Vector2((float)(left + 18.0), (float)baseline), textValue, HorizontalAlignment.Center, (float)width, fittedSize, color);
    }

    private void Refresh()
    {
        if (!_powered)
        {
            return;
        }
        QueueRedraw();
        if (_mapFeed != null)
        {
            _mapFeed.QueueRedraw();
        }
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void ProjectTexture(MeshInstance3D face)
    {
        var arrays = face.Mesh.SurfaceGetArrays(0);
        List<Vector3> vertices = new List<Vector3>((Vector3[])arrays[(int)Mesh.ArrayType.Vertex]);
        List<Vector3> normals = new List<Vector3>((Vector3[])arrays[(int)Mesh.ArrayType.Normal]);
        var basis = face.GlobalTransform.Basis;
        var normal = (basis.Inverse().Transposed() * normals[0]).Normalized();
        var right = Vector3.Up.Cross(normal).Normalized();
        var up = normal.Cross(right).Normalized();
        if (_kind != CabDisplay.Kind.Speedometer)
        {
            // Use the FBX panel edges, including the tilt of its bezel.
            var topLeft = Corner(vertices, basis, up - right);
            var topRight = Corner(vertices, basis, up + right);
            var bottomLeft = Corner(vertices, basis, -up - right);
            right = (topRight - topLeft).Normalized();
            up = (topLeft - bottomLeft).Normalized();
        }
        var localRight = basis.Transposed() * right;
        var localUp = basis.Transposed() * up;
        var low = new Vector2((float)double.PositiveInfinity, (float)double.PositiveInfinity);
        var high = new Vector2((float)-double.PositiveInfinity, (float)-double.PositiveInfinity);
        foreach (Vector3 vertex in vertices)
        {
            var uv = new Vector2(vertex.Dot(localRight), vertex.Dot(localUp));
            low = low.Min(uv);
            high = high.Max(uv);
        }
        _material = new ShaderMaterial();
        _material.Shader = SurfaceShader;
        _material.SetShaderParameter("screen_display", _viewport.GetTexture());
        _material.SetShaderParameter("right_axis", localRight);
        _material.SetShaderParameter("up_axis", localUp);
        _material.SetShaderParameter("bounds_min", low);
        _material.SetShaderParameter("bounds_size", high - low);
        face.SetSurfaceOverrideMaterial(0, _material);
    }

    private Vector3 Corner(List<Vector3> vertices, Basis basis, Vector3 direction)
    {
        var best = basis * vertices[0];
        foreach (Vector3 vertex in vertices)
        {
            var candidate = basis * vertex;
            if (candidate.Dot(direction) > best.Dot(direction))
            {
                best = candidate;
            }
        }
        return best;
    }
}
