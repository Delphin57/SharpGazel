using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class Road : Node3D
{
    private static readonly Texture2D AsphaltTexture = GD.Load<Texture2D>("res://textures/asphalt.png");
    private static readonly Texture2D SidewalkTexture = GD.Load<Texture2D>("res://textures/sidewalk.png");
    private static readonly PackedScene StreetLamp = GD.Load<PackedScene>("res://new_models/models1/fonar.fbx");
    private static readonly PackedScene Guardrail = GD.Load<PackedScene>("res://new_models/models1/otboinik.fbx");
    private static readonly Font StreetFont = GD.Load<Font>("res://fonts/vcrosdmonorus_vhsicons.ttf");

    internal const int LaneCount = 4;
    internal const double LaneWidth = 3.35;
    internal const int RightLane = LaneCount - 1;
    internal const int BusLane = LaneCount;
    internal const double ParkingX = 2.5 * LaneWidth;
    internal const double CurbX = 10.26;
    internal const double RoadEdge = 7.30;
    internal const double BayEdge = 10.10;
    internal const double SidewalkWidth = 4.5;
    internal const double SidewalkY = 0.10;
    internal const double BranchX = -47.2;
    internal const double BranchLength = 82.0;
    private const double BranchWidth = 9.6;
    internal const double BranchSidewalkEdge = BranchWidth * 0.5 + 2.05;
    internal const double BayBefore = 110.0;
    private const double BayAfter = 48.0;
    internal const double BayTaper = 15.0;
    internal const double SightLimit = 74.0;
    internal const double BuildAhead = 96.0;
    internal const double SectionLength = 24.0;
    private const double TurnLength = 42.0;
    internal const double TurnRadius = TurnLength / (Math.PI * 0.5);
    private const double StopStraightBefore = BayBefore;
    private const double StopStraightAfter = BayAfter;
    private const double JunctionStraightBefore = 46.0;
    private const double JunctionStraightAfter = 24.0;
    private const double SweepLength = 108.0;
    private const double SweepGap = 12.0;
    private const double SweepRadius = 55.0;
    private const int RailsPerSection = 10;
    private const double LampWireHeight = 5.15;
    private const double LayoutBudgetMilliseconds = 3.0;

    private sealed class Bend
    {
        internal double Start;
        internal double Length;
        internal double Radius;
        internal double Direction;
        internal Transform3D Entrance;
        internal Transform3D Exit;
    }

    private CourseEvents _events;
    private List<float> _stops = new();
    private List<float> _busBays = new();
    private double _finish = 0.0;
    private List<Road.Bend> _turns = [];
    private double _sweepDirection = 1.0;
    private Dictionary<int, Node3D> _sections = new();
    private RoadsideBuildings _buildings;
    private RoadsideBuildings _pendingBuildings;
    private IEnumerator<int> _layoutSteps;
    private int _changedSection;
    private double _layoutNeededAt;
    private double _followProgress;
    private SidewalkWalkers _walkers;
    private int _firstSection;
    private int _lastSection;
    private Mesh _railMesh;
    private Material _railMaterial;
    private Transform3D _railTransform;
    private double _railLength;

    private StandardMaterial3D _asphalt = Blocks.Material(Colors.White);
    private StandardMaterial3D _ground = Blocks.Material(new Color("606361"));
    private StandardMaterial3D _sidewalk = Blocks.Material(Colors.White);
    private StandardMaterial3D _paint = Blocks.Material(new Color("c8c0a3"));
    private StandardMaterial3D _lamp = Blocks.Material(new Color("aca77f"));
    private StandardMaterial3D _wire = Blocks.Material(new Color("242723"));
    private StandardMaterial3D _busPaint = Blocks.Material(new Color("f0c65e"));

    internal static double LaneCenter(int lane)
    {
        return (lane - (LaneCount - 1) * 0.5) * LaneWidth;
    }

    private void BuildRoadBase()
    {
        SetProcess(false);
        Blocks.Box(this, "Ground", new Vector3(20000, 0.2f, 20000), new Vector3(0, -0.22f, 0), _ground);
        _asphalt.AlbedoTexture = ModelParts.PosterizedAlbedo(AsphaltTexture);
        _asphalt.Uv1Triplanar = true;
        _asphalt.Uv1WorldTriplanar = true;
        _asphalt.Uv1Scale = Vector3.One / 8.0f;
        _asphalt.TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps;
        _asphalt.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        _sidewalk.AlbedoTexture = SidewalkTexture;
        _sidewalk.Uv1Triplanar = true;
        _sidewalk.Uv1WorldTriplanar = true;
        _sidewalk.Uv1Scale = Vector3.One / 2.4f;
        _sidewalk.TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps;
        _sidewalk.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        _paint.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        _busPaint.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        _wire.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        _lamp.EmissionEnabled = true;
        _lamp.Emission = new Color("aca77f");
        _lamp.EmissionEnergyMultiplier = 0.4f;

        var rail = Guardrail.Instantiate() as Node3D;
        AddChild(rail);
        var part = rail.GetNode("Cylinder_016") as MeshInstance3D;
        var bounds = ModelParts.ModelBounds(rail);
        _railMesh = part.Mesh;
        _railMaterial = ModelParts.Paint(part, 0, new Color("7b8282"));
        _railLength = bounds.Size.X;
        _railTransform = part.Transform;
        _railTransform.Origin = _railTransform.Origin with { X = _railTransform.Origin.X - bounds.GetCenter().X };
        _railTransform.Origin = _railTransform.Origin with { Z = _railTransform.Origin.Z - bounds.GetCenter().Z };
        rail.Free();
        _buildings = new RoadsideBuildings(this);
        _walkers = new SidewalkWalkers();
        _walkers.Name = "SidewalkWalkers";
        AddChild(_walkers);
    }

    internal IEnumerable<int> Configure(CourseEvents events, List<float> stops, double finish, double tutorialStop = -double.PositiveInfinity)
    {
        BuildRoadBase();
        foreach (int measured in _buildings.MeasureAssets())
            yield return measured;
        _events = events;
        _stops = stops;
        _busBays = new List<float>(stops);
        if (double.IsFinite(tutorialStop))
        {
            _busBays.Insert(0, (float)tutorialStop);
        }
        _finish = finish;
        RebuildBends();
        double start = double.IsFinite(tutorialStop) ? tutorialStop : 0.0;
        _firstSection = Mathf.FloorToInt((start - SightLimit - SectionLength) / SectionLength);
        _lastSection = Mathf.CeilToInt((finish + BuildAhead + SightLimit) / SectionLength);
        foreach (int step in _buildings.RebuildSections(_firstSection, _lastSection, _firstSection, BranchDistances()))
            yield return step;
        _walkers.Configure(_firstSection * SectionLength, (_lastSection + 1) * SectionLength, _busBays, BranchDistances(true));
    }

    internal double BusBayEnd(double progress)
    {
        foreach (float stop in _busBays)
        {
            if (progress >= stop - BayBefore + BayTaper && progress <= stop + BayAfter - BayTaper)
            {
                return stop + BayAfter - BayTaper;
            }
        }
        return -double.PositiveInfinity;
    }

    internal bool HasBusLane(double progress)
    {
        return double.IsFinite(BusBayEnd(progress));
    }

    private double RightEdge(double progress)
    {
        foreach (float stop in _busBays)
        {
            if (progress >= stop - BayBefore && progress <= stop + BayAfter)
            {
                var entering = Mathf.SmoothStep(stop - BayBefore, stop - BayBefore + BayTaper, progress);
                var leaving = 1.0 - Mathf.SmoothStep(stop + BayAfter - BayTaper, stop + BayAfter, progress);
                return Mathf.Lerp(RoadEdge, BayEdge, entering * leaving);
            }
        }
        return RoadEdge;
    }

    internal double SidewalkLateral(double progress, int side, double offset)
    {
        return side > 0 ? RightEdge(progress) + offset : -RoadEdge - offset;
    }

    internal void RefreshFrom(CourseEvents.Encounter encounter, double progress)
    {
        FinishPendingLayout();
        RebuildBends();
        _changedSection = Mathf.FloorToInt((encounter.Distance - TurnLength * 0.5 - BranchSidewalkEdge) / SectionLength);
        _layoutNeededAt = encounter.Distance - TurnLength * 0.5 - SightLimit;
        _followProgress = progress;
        _pendingBuildings = _buildings.CopyLayout();
        _layoutSteps = _pendingBuildings.RebuildSections(_firstSection, _lastSection, _changedSection, BranchDistances()).GetEnumerator();
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_layoutSteps == null)
            return;
        long start = Stopwatch.GetTimestamp();
        do
        {
            if (!AdvanceLayout())
            {
                Follow(_followProgress);
                return;
            }
        }
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < LayoutBudgetMilliseconds);
    }

    public override void _ExitTree()
    {
        _layoutSteps?.Dispose();
        _layoutSteps = null;
        _pendingBuildings = null;
    }

    private void FinishPendingLayout()
    {
        while (_layoutSteps != null && AdvanceLayout()) { }
    }

    private bool AdvanceLayout()
    {
        if (_layoutSteps.MoveNext())
        {
            _changedSection = _layoutSteps.Current;
            return true;
        }

        _layoutSteps.Dispose();
        _layoutSteps = null;
        _buildings = _pendingBuildings;
        _pendingBuildings = null;
        SetProcess(false);
        foreach (int index in _sections.Keys.ToArray())
        {
            if (index >= _changedSection)
            {
                _sections[index].Hide();
                _sections[index].QueueFree();
                _sections.Remove(index);
            }
        }
        return false;
    }

    internal Transform3D Sample(double progress, double lateral = 0.0)
    {
        var frame = Transform3D.Identity;
        var previousEnd = 0.0;
        foreach (Road.Bend bend in _turns)
        {
            if (progress < bend.Start)
            {
                break;
            }
            if (progress < bend.Start + bend.Length)
            {
                return BendFrame(bend, progress - bend.Start).TranslatedLocal(new Vector3((float)lateral, 0, 0));
            }
            frame = bend.Exit;
            previousEnd = bend.Start + bend.Length;
        }
        return frame.TranslatedLocal(new Vector3((float)lateral, 0, (float)(previousEnd - progress)));
    }

    internal double LaneDistanceScale(double progress, double lateral)
    {
        foreach (Road.Bend bend in _turns)
        {
            if (progress < bend.Start)
            {
                break;
            }
            if (progress < bend.Start + bend.Length)
            {
                return 1.0 + lateral * bend.Direction / bend.Radius;
            }
        }
        return 1.0;
    }

    internal void Follow(double progress)
    {
        _followProgress = progress;
        if (_layoutSteps != null && progress >= _layoutNeededAt)
            FinishPendingLayout();
        _walkers.Follow(progress);
        var first = Mathf.FloorToInt((progress - SightLimit - SectionLength) / SectionLength);
        var last = Mathf.FloorToInt((progress + BuildAhead) / SectionLength);
        foreach (int index in _sections.Keys.ToArray())
        {
            if (index < first || index > last)
            {
                _sections[index].Hide();
                _sections[index].QueueFree();
                _sections.Remove(index);
            }
        }
        foreach (int _ in BuildSections(first, last)) { }
    }

    internal IEnumerable<int> PrepareVisibleSections(double progress)
    {
        return BuildSections(Mathf.FloorToInt((progress - SightLimit - SectionLength) / SectionLength),
            Mathf.FloorToInt((progress + BuildAhead) / SectionLength));
    }

    private IEnumerable<int> BuildSections(int first, int last)
    {
        for (int index = first; index <= last; index++)
        {
            if (!_sections.ContainsKey(index))
            {
                _sections[index] = BuildSection(index);
                yield return index;
            }
        }
    }

    private void RebuildBends()
    {
        _turns.Clear();
        _sweepDirection = 1.0;
        var from = 48.0;
        for (int leg = 0; leg < _stops.Count + 1; leg++)
        {
            double to = leg < _stops.Count ? _stops[leg] : _finish;
            var end = to - StopStraightBefore;
            var encounter = _events.ForLeg(leg);
            if (encounter != null && (encounter.IsSignal() || encounter.Kind is CourseEvents.Kind.TurnLeft or CourseEvents.Kind.TurnRight or CourseEvents.Kind.Drift))
            {
                AddSweeps(from, Math.Min(end, encounter.Distance - JunctionStraightBefore));
                if (encounter.Kind is CourseEvents.Kind.TurnLeft or CourseEvents.Kind.TurnRight)
                {
                    double direction = encounter.Kind == CourseEvents.Kind.TurnLeft ? 1.0 : -1.0;
                    AddBend(encounter.Distance - TurnLength * 0.5, TurnLength, TurnRadius, direction);
                }
                from = Math.Max(from, encounter.Distance + JunctionStraightAfter);
            }
            AddSweeps(from, end);
            from = to + StopStraightAfter;
        }
    }

    internal void AddSweeps(double from, double to)
    {
        var region = to - from;
        if (region < 50.0)
        {
            return;
        }
        var count = Math.Max(1, Mathf.RoundToInt(region / SweepLength));
        var cell = region / count;
        var arc = Math.Min(45.0, (cell - 2.0 * SweepGap) * 0.5);
        for (int index = 0; index < count; index++)
        {
            var start = from + cell * index + (cell - 2.0 * arc) * 0.5 - SweepGap * 0.5;
            AddBend(start, arc, SweepRadius, _sweepDirection);
            AddBend(start + arc + SweepGap, arc, SweepRadius, -_sweepDirection);
            _sweepDirection = -_sweepDirection;
        }
    }

    internal void AddBend(double start, double length, double radius, double direction)
    {
        var bend = new Road.Bend();
        bend.Start = start;
        bend.Length = length;
        bend.Radius = radius;
        bend.Direction = direction;
        bend.Entrance = Sample(start);
        bend.Exit = BendFrame(bend, length);
        _turns.Add(bend);
    }

    private Transform3D BendFrame(Road.Bend bend, double distance)
    {
        var arc = distance / bend.Radius;
        var localPoint = new Vector3((float)(-bend.Direction * bend.Radius * (1.0 - Math.Cos(arc))), 0, (float)(-bend.Radius * Math.Sin(arc)));
        return bend.Entrance * new Transform3D(new Basis(Vector3.Up, (float)(bend.Direction * arc)), localPoint);
    }

    private Node3D BuildSection(int index)
    {
        var chunkStart = index * SectionLength;
        var chunkEnd = chunkStart + SectionLength;
        var section = new Node3D();
        section.Name = $"Street_{index}";
        AddChild(section);
        Ribbon(section, chunkStart, chunkEnd, -RoadEdge, RoadEdge, 0.0, _asphalt, 0.0, 1.0);
        BuildSidewalks(section, chunkStart, chunkEnd);
        Markings(section, chunkStart);
        BuildGuardrails(section, chunkStart);

        var rng = new RandomNumberGenerator();
        rng.Seed = (ulong)(5502 + index * 137);
        foreach (var wire in _buildings.Populate(section, index))
        {
            HangingWire(section, "BuildingWire", wire.From, wire.To, rng.RandfRange(0.55f, 1.10f), 0.075);
        }
        var lampDistance = chunkStart + 17.0;
        if (!NearBranch(lampDistance, 8.0))
        {
            foreach (int side in new int[] { -1, 1 })
            {
                var x = LampX(lampDistance, side);
                var lamp = StreetLamp.Instantiate() as Node3D;
                lamp.Name = side < 0 ? "LeftStreetLamp" : "RightStreetLamp";
                lamp.Transform = Sample(lampDistance, x).TranslatedLocal(Vector3.Up * (float)SidewalkY);
                lamp.RotateObjectLocal(Vector3.Up, (float)(-side * Math.PI * 0.5));
                section.AddChild(lamp);
                ModelParts.Paint(lamp.GetNode("Cube_015") as MeshInstance3D, 0, new Color("404744"));
                (lamp.GetNode("Cube_017") as MeshInstance3D).MaterialOverride = _lamp;
                var next = lampDistance + SectionLength;
                if (!NearBranch(next, 8.0) && !NearBranch((lampDistance + next) * 0.5, 15.0))
                {
                    var from = Sample(lampDistance, x).Origin + Vector3.Up * (float)LampWireHeight;
                    var to = Sample(next, LampX(next, side)).Origin + Vector3.Up * (float)LampWireHeight;
                    HangingWire(section, "LampWire", from, to, rng.RandfRange(0.38f, 0.68f), 0.048);
                }
            }
        }
        foreach (float stop in _busBays)
        {
            foreach (double distance in new double[] { stop - 78.0, stop - 25.0, stop + 16.0 })
            {
                if (distance >= chunkStart && distance < chunkEnd)
                {
                    BusStencil(section, distance);
                }
            }
        }
        foreach (CourseEvents.Encounter encounter in _events.Encounters)
        {
            if (encounter.Kind == CourseEvents.Kind.Drift && encounter.Distance >= chunkStart && encounter.Distance < chunkEnd)
            {
                BuildBranch(section, encounter.Distance);
            }
        }
        return section;
    }

    internal void BuildSidewalks(Node3D section, double start, double end)
    {
        Ribbon(section, start, end, RoadEdge, RoadEdge + SidewalkWidth, SidewalkY, _sidewalk, 1.0, 1.0);
        var cursor = start;
        foreach (CourseEvents.Encounter encounter in _events.Encounters)
        {
            if (encounter.Kind != CourseEvents.Kind.Drift)
            {
                continue;
            }
            var gapStart = encounter.Distance - BranchSidewalkEdge;
            var gapEnd = encounter.Distance + BranchSidewalkEdge;
            if (gapStart >= end || gapEnd <= cursor)
            {
                continue;
            }
            if (gapStart > cursor)
            {
                Ribbon(section, cursor, gapStart, -RoadEdge - SidewalkWidth, -RoadEdge, SidewalkY, _sidewalk);
            }
            cursor = gapEnd;
        }
        if (cursor < end)
        {
            Ribbon(section, cursor, end, -RoadEdge - SidewalkWidth, -RoadEdge, SidewalkY, _sidewalk);
        }
    }

    internal void Markings(Node3D section, double chunkStart)
    {
        using var paint = BeginRibbon(_paint);
        using var busPaint = BeginRibbon(_busPaint);
        var hasBusPaint = false;
        for (int offset = 0; offset < 24; offset += 2)
        {
            var start = chunkStart + offset;
            if (!NearBranch(start + 1.0, 5.1))
            {
                AddRibbon(paint, start, start + 2.0, -6.86, -6.76, 0.012);
            }
        }
        for (int offset = 0; offset < 24; offset += 4)
        {
            var start = chunkStart + offset;
            if (HasBusLane(start + 2.0))
            {
                AddRibbon(busPaint, start, start + 2.5, 6.67, 6.79, 0.012);
                hasBusPaint = true;
                AddRibbon(paint, start, start + 4.0, RoadEdge - 0.37, RoadEdge - 0.24, 0.013, 1.0, 1.0);
            }
            else
            {
                AddRibbon(paint, start, start + 4.0, 6.76, 6.86, 0.012);
            }
        }
        foreach (double offset in new double[] { 2.0, 14.0 })
        {
            for (int separator = 1; separator < LaneCount; separator++)
            {
                var x = (separator - LaneCount * 0.5) * LaneWidth;
                AddRibbon(paint, chunkStart + offset, chunkStart + offset + 4.7, x - 0.065, x + 0.065, 0.012);
            }
        }
        CommitRibbon(section, paint);
        if (hasBusPaint)
            CommitRibbon(section, busPaint);
    }

    private double LampX(double distance, int side)
    {
        return SidewalkLateral(distance, side, side > 0 ? 0.82 : 1.72);
    }

    internal void BuildGuardrails(Node3D section, double chunkStart)
    {
        var spacing = SectionLength / RailsPerSection;
        List<Transform3D> spans = [];
        for (int index = 0; index < RailsPerSection; index++)
        {
            var start = chunkStart + index * spacing;
            var end = start + spacing;
            if (OverlapsBusBay(start, end))
            {
                continue;
            }
            var edge = RoadEdge + 0.18;
            spans.Add(RailSpan(Sample(start, edge).Origin, Sample(end, edge).Origin));
            if (!NearBranch((start + end) * 0.5, 4.8 + spacing * 0.5))
            {
                spans.Add(RailSpan(Sample(end, -edge).Origin, Sample(start, -edge).Origin));
            }
        }
        AddGuardrails(section, "Guardrails", spans);
    }

    internal bool OverlapsBusBay(double start, double end)
    {
        foreach (float stop in _busBays)
        {
            if (start < stop + BayAfter && end > stop - BayBefore)
            {
                return true;
            }
        }
        return false;
    }

    private Transform3D RailSpan(Vector3 from, Vector3 to)
    {
        var offset = to - from;
        var along = offset.Normalized();
        var basis = new Basis(offset / (float)_railLength, Vector3.Up, along.Cross(Vector3.Up));
        return new Transform3D(basis, from.Lerp(to, 0.5f) + Vector3.Up * 0.10f) * _railTransform;
    }

    private void AddGuardrails(Node3D section, string batchName, List<Transform3D> spans)
    {
        if (spans.Count == 0)
        {
            return;
        }
        var batch = new MultiMesh();
        batch.TransformFormat = MultiMesh.TransformFormatEnum.Transform3D;
        batch.Mesh = _railMesh;
        batch.InstanceCount = spans.Count;
        for (int index = 0; index < spans.Count; index++)
        {
            batch.SetInstanceTransform(index, spans[index]);
        }
        var rails = new MultiMeshInstance3D();
        rails.Name = batchName;
        rails.Multimesh = batch;
        rails.MaterialOverride = _railMaterial;
        rails.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        section.AddChild(rails);
    }

    internal void BusStencil(Node3D section, double distance)
    {
        var stencil = new Label3D();
        stencil.Font = StreetFont;
        stencil.Text = "А";
        stencil.FontSize = 82;
        stencil.PixelSize = 0.035f;
        stencil.OutlineSize = 0;
        stencil.Modulate = new Color("ffbe13");
        section.AddChild(stencil);
        stencil.Transform = Sample(distance, ParkingX).TranslatedLocal(Vector3.Up * 0.022f);
        stencil.RotateObjectLocal(Vector3.Right, (float)(-Math.PI * 0.5));
    }

    internal void HangingWire(Node3D section, string cableName, Vector3 from, Vector3 to, double sag, double width)
    {
        var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        mesh.SetMaterial(_wire);
        var down = Vector3.Down * (float)width;
        var previous = from;
        var normal = (to - from).Cross(Vector3.Up).Normalized();
        for (int index = 1; index < 13; index++)
        {
            var t = index / 12.0;
            var current = from.Lerp(to, (float)t) + Vector3.Down * (float)(4.0 * sag * t * (1.0 - t));
            foreach (Vector3 point in new Vector3[] { previous, current, previous + down, previous + down, current, current + down })
            {
                mesh.SetNormal(normal);
                mesh.AddVertex(point);
            }
            previous = current;
        }
        var cable = new MeshInstance3D();
        cable.Name = cableName;
        cable.Mesh = mesh.Commit();
        cable.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        section.AddChild(cable, true);
    }

    internal bool NearBranch(double distance, double radius)
    {
        foreach (CourseEvents.Encounter encounter in _events.Encounters)
        {
            if (encounter.Kind == CourseEvents.Kind.Drift && Math.Abs(encounter.Distance - distance) < radius)
            {
                return true;
            }
        }
        return false;
    }

    private List<float> BranchDistances(bool includePossible = false)
    {
        var distances = new List<float>();
        foreach (CourseEvents.Encounter encounter in _events.Encounters)
        {
            if (encounter.Kind == CourseEvents.Kind.Drift || includePossible && encounter.Kind is CourseEvents.Kind.Light or CourseEvents.Kind.TurnLeft or CourseEvents.Kind.TurnRight)
            {
                distances.Add((float)encounter.Distance);
            }
        }
        return distances;
    }

    internal void BuildBranch(Node3D section, double distance)
    {
        Prop(section, "SideStreet", distance, BranchX, -0.057, new Vector3((float)BranchLength, 0.13f, (float)BranchWidth), _asphalt);
        var walkWidth = BranchSidewalkEdge - BranchWidth * 0.5;
        var walkLength = -RoadEdge - (BranchX - BranchLength * 0.5);
        foreach (int side in new int[] { -1, 1 })
        {
            var walkDistance = distance + side * (BranchSidewalkEdge - walkWidth * 0.5);
            Prop(section, "SideWalk", walkDistance, -RoadEdge - walkLength * 0.5, SidewalkY - 0.08, new Vector3((float)walkLength, 0.16f, (float)walkWidth), _sidewalk);
        }
        foreach (double x in new double[] { -79.0, -69.0, -59.0, -49.0, -39.0, -29.0, -19.0 })
        {
            Prop(section, "SideMark", distance, x, 0.017, new Vector3(3.8f, 0.014f, 0.11f), _paint);
        }
        var frame = Sample(distance);
        List<Transform3D> spans = [];
        for (int index = 0; index < 32; index++)
        {
            var from = -10.0 - index * 2.4;
            var to = from - 2.4;
            spans.Add(RailSpan(frame * new Vector3((float)from, 0, 4.98f), frame * new Vector3((float)to, 0, 4.98f)));
            spans.Add(RailSpan(frame * new Vector3((float)to, 0, -4.98f), frame * new Vector3((float)from, 0, -4.98f)));
        }
        AddGuardrails(section, "SideStreetGuardrails", spans);
    }

    internal void Prop(Node3D section, string partName, double distance, double lateral, double height, Vector3 size, Material surface)
    {
        var box = Blocks.Box(section, partName, size, Vector3.Zero, surface);
        box.Transform = Sample(distance, lateral).TranslatedLocal(new Vector3(0, (float)height, 0));
    }

    private void Ribbon(Node3D section, double start, double end, double left, double right, double height, Material surface, double trackLeft = 0.0, double trackRight = 0.0)
    {
        using var mesh = BeginRibbon(surface);
        AddRibbon(mesh, start, end, left, right, height, trackLeft, trackRight);
        CommitRibbon(section, mesh);
    }

    private static SurfaceTool BeginRibbon(Material surface)
    {
        var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        mesh.SetMaterial(surface);
        mesh.SetNormal(Vector3.Up);
        return mesh;
    }

    private void AddRibbon(SurfaceTool mesh, double start, double end, double left, double right, double height, double trackLeft = 0.0, double trackRight = 0.0)
    {
        var count = Mathf.CeilToInt((end - start) / 2.0);
        for (int step = 0; step < count; step++)
        {
            var fromDistance = Mathf.Lerp(start, end, (double)step / count);
            var toDistance = Mathf.Lerp(start, end, (double)(step + 1) / count);
            var from = Sample(fromDistance);
            var to = Sample(toDistance);
            var fromExtra = RightEdge(fromDistance) - RoadEdge;
            var toExtra = RightEdge(toDistance) - RoadEdge;
            var a = from * new Vector3((float)(left + fromExtra * trackLeft), (float)height, 0);
            var b = from * new Vector3((float)(right + fromExtra * trackRight), (float)height, 0);
            var c = to * new Vector3((float)(left + toExtra * trackLeft), (float)height, 0);
            var d = to * new Vector3((float)(right + toExtra * trackRight), (float)height, 0);
            mesh.AddVertex(a);
            mesh.AddVertex(c);
            mesh.AddVertex(b);
            mesh.AddVertex(b);
            mesh.AddVertex(c);
            mesh.AddVertex(d);
        }
    }

    private static void CommitRibbon(Node3D section, SurfaceTool mesh)
    {
        var strip = new MeshInstance3D();
        strip.Mesh = mesh.Commit();
        strip.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        section.AddChild(strip);
    }
}
