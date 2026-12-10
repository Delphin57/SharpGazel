using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RoadsideBuildings : RefCounted
{
    private static readonly List<PackedScene> HouseSources = [
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/doma/dom1.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/doma/dom2.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/doma/dom3.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/doma/dom4.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/doma/dom5.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/doma/dom6.fbx"),
    ];
    private static readonly List<PackedScene> LandmarkSources = [
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/dostoprem/bibl_push.fbx"),
        GD.Load<PackedScene>("res://game/cercov.tscn"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/dostoprem/dram_teatr.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/dostoprem/mayakovsk.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/dostoprem/mus_kino.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/dostoprem/pojar_kolonhc.fbx"),
        GD.Load<PackedScene>("res://new_models/doma_i_dostoprem/dostoprem/tars_vorot.fbx"),
    ];
    private static readonly List<double> LandmarkScales = [
        0.36,
        0.43,
        0.66,
        0.65,
        0.34,
        0.65,
        0.93,
    ];
    private static readonly List<string> ReversedLandmarks = ["bibl_push", "mayakovsk", "mus_kino"];
    private const double LandmarkShare = 0.30;
    private const double LotMargin = 0.85;
    private const double GridSize = 32.0;
    private const double RoadStep = 4.0;
    private const double GroundY = -0.12;
    private const double RearSetback = 20.0;
    private const double RearLotMargin = 0.35;
    private static readonly double HouseYaw = Mathf.DegToRad(9.0);
    private const double MaxNeighbourWireGap = 29.0;

    private sealed class Asset
    {
        internal PackedScene Source;
        internal Vector3 Size;
        internal Vector3 Offset;
        internal double ModelScale;
        internal bool Landmark;
        internal double YawOffset;
        internal int Placements = 0;
        internal List<Material> Materials = [];
    }

    private sealed class Footprint
    {
        internal Vector2[] Points;
        internal Rect2 Bounds;
        internal bool Building = false;

        internal Footprint(Vector2[] polygon)
        {
            Points = polygon;
            Bounds = new Rect2(Points[0], Vector2.Zero);
            foreach (Vector2 point in Points)
            {
                Bounds = Bounds.Expand(point);
            }
        }
    }

    private sealed class Lot
    {
        internal Asset Asset;
        internal Transform3D Frame;
        internal Footprint Footprint;
        internal double Distance;
        internal int Side;
        internal double Frontage;
    }

    private Road _road;
    private List<RoadsideBuildings.Asset> _houses = [];
    private List<RoadsideBuildings.Asset> _landmarks = [];
    private Dictionary<int, List<RoadsideBuildings.Lot>> _lotsBySection = new();
    private Dictionary<int, List<RoadsideBuildings.Lot>> _rearLotsBySection = new();
    private Dictionary<int, List<(Vector3 From, Vector3 To)>> _wiresBySection = new();
    private Dictionary<Vector2I, List<RoadsideBuildings.Footprint>> _occupied = new();
    private RoadsideBuildings.Asset _lastLandmark;
    private Vector2 _frontage = Vector2.Zero;
    private Vector2 _landmarkFrontage = Vector2.Zero;

    internal RoadsideBuildings(Road road)
    {
        _road = road;
    }

    internal IEnumerable<int> MeasureAssets()
    {
        foreach (PackedScene source in HouseSources)
        {
            _houses.Add(Measure(source, 0.52, false));
            yield return _houses.Count;
        }
        for (int index = 0; index < LandmarkSources.Count; index++)
        {
            _landmarks.Add(Measure(LandmarkSources[index], LandmarkScales[index], true));
            yield return _landmarks.Count;
        }
    }

    internal RoadsideBuildings CopyLayout()
    {
        return new RoadsideBuildings(_road)
        {
            _houses = _houses,
            _landmarks = _landmarks,
            _lotsBySection = new(_lotsBySection),
            _rearLotsBySection = new(_rearLotsBySection),
            _wiresBySection = new(_wiresBySection),
        };
    }

    internal IEnumerable<int> RebuildSections(int first, int last, int replaceFrom, List<float> branches)
    {
        _occupied.Clear();
        _lastLandmark = null;
        _frontage = Vector2.Zero;
        _landmarkFrontage = Vector2.Zero;
        foreach (RoadsideBuildings.Asset asset in _landmarks)
        {
            asset.Placements = 0;
        }
        foreach (int _ in ReserveStreets(first, last, branches))
            yield return replaceFrom;

        var firstChanged = replaceFrom;
        double sectionLength = Road.SectionLength;
        for (int index = first; index < last + 1; index++)
        {
            List<RoadsideBuildings.Lot> lots = [];
            if (index < replaceFrom)
            {
                foreach (RoadsideBuildings.Lot lot in (_lotsBySection.GetValueOrDefault(index) ?? []))
                {
                    if (lot.Asset == _lastLandmark || !IsClear(lot.Footprint))
                    {
                        firstChanged = Math.Min(firstChanged, index);
                        continue;
                    }
                    lots.Add(lot);
                    Record(lot);
                }
            }
            else
            {
                var rng = new RandomNumberGenerator();
                rng.Seed = (ulong)(70243 + index * 137);
                for (int row = 0; row < 2; row++)
                {
                    var distance = (index + (row * 2.0 + 1.0) / 4.0) * sectionLength;
                    PlaceRow(lots, distance + rng.RandfRange(-1.6f, 1.6f), rng);
                }
            }
            _lotsBySection[index] = lots;
            yield return firstChanged;
        }
        foreach (int changed in RebuildRear(first, last, replaceFrom))
        {
            firstChanged = Math.Min(firstChanged, changed);
            yield return firstChanged;
        }
        foreach (int changed in RebuildWires(first, last, replaceFrom))
        {
            firstChanged = Math.Min(firstChanged, changed);
            yield return firstChanged;
        }
        _occupied.Clear();
        yield return firstChanged;
    }

    internal List<(Vector3 From, Vector3 To)> Populate(Node3D section, int index)
    {
        AddModels(section, (_lotsBySection.GetValueOrDefault(index) ?? []), "");
        AddModels(section, (_rearLotsBySection.GetValueOrDefault(index) ?? []), "Rear_");
        if (_wiresBySection.ContainsKey(index))
        {
            return _wiresBySection[index];
        }
        return [];
    }

    private void AddModels(Node3D section, List<RoadsideBuildings.Lot> lots, string prefix)
    {
        foreach (RoadsideBuildings.Lot lot in lots)
        {
            var asset = lot.Asset;
            var pivot = new Node3D();
            pivot.Name = $"{prefix}{System.IO.Path.GetFileNameWithoutExtension(asset.Source.ResourcePath.GetFile())}_{(lot.Side < 0 ? "Left" : "Right")}_{Mathf.RoundToInt(lot.Distance)}";
            pivot.Transform = lot.Frame;
            section.AddChild(pivot, true);
            var model = asset.Source.Instantiate() as Node3D;
            pivot.AddChild(model);
            model.Scale = Vector3.One * (float)asset.ModelScale;
            model.Position = asset.Offset;
            ApplyMaterials(model, asset);
        }
    }

    private IEnumerable<int> RebuildRear(int first, int last, int replaceFrom)
    {
        var firstChanged = replaceFrom;
        double sectionLength = Road.SectionLength;
        for (int index = first; index < last + 1; index++)
        {
            List<RoadsideBuildings.Lot> lots = [];
            if (index < replaceFrom)
            {
                foreach (RoadsideBuildings.Lot lot in (_rearLotsBySection.GetValueOrDefault(index) ?? []))
                {
                    if (!IsClear(lot.Footprint))
                    {
                        firstChanged = Math.Min(firstChanged, index);
                        continue;
                    }
                    lots.Add(lot);
                    Reserve(lot.Footprint);
                }
            }
            else
            {
                var rng = new RandomNumberGenerator();
                rng.Seed = (ulong)(88297 + index * 149);
                for (int row = 0; row < 2; row++)
                {
                    foreach (int side in new int[] { -1, 1 })
                    {
                        var distance = (index + (row * 2.0 + 1.0) / 4.0) * sectionLength + rng.RandfRange(-2.2f, 2.2f);
                        var lot = FindLot(_houses, side, distance, rng, RearSetback);
                        if (lot != null)
                        {
                            lots.Add(lot);
                            Reserve(lot.Footprint);
                        }
                    }
                }
            }
            _rearLotsBySection[index] = lots;
            yield return firstChanged;
        }
    }

    private RoadsideBuildings.Asset Measure(PackedScene source, double modelScale, bool landmark)
    {
        var model = source.Instantiate() as Node3D;
        _road.AddChild(model);
        var bounds = ModelParts.ModelBounds(model);
        model.Free();
        var center = bounds.GetCenter();
        var asset = new RoadsideBuildings.Asset();
        asset.Source = source;
        asset.Size = bounds.Size * (float)modelScale;
        asset.Offset = -new Vector3(center.X, bounds.Position.Y, center.Z) * (float)modelScale;
        asset.ModelScale = modelScale;
        asset.Landmark = landmark;
        var name = System.IO.Path.GetFileNameWithoutExtension(System.IO.Path.GetFileName(source.ResourcePath));
        asset.YawOffset = !landmark || ReversedLandmarks.Contains(name) ? Math.PI : 0.0;
        return asset;
    }

    private void ApplyMaterials(Node3D model, RoadsideBuildings.Asset asset)
    {
        var surfaceIndex = 0;
        var cached = !(asset.Materials.Count == 0);
        foreach (Node node in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var part = node as MeshInstance3D;
            for (int surface = 0; surface < part.Mesh.GetSurfaceCount(); surface++)
            {
                if (cached)
                {
                    part.SetSurfaceOverrideMaterial(surface, asset.Materials[surfaceIndex]);
                }
                else
                {
                    var material = ModelParts.Paint(part, surface, new Color("a39c91"));
                    material.TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps;
                    asset.Materials.Add(material);
                }
                surfaceIndex += 1;
            }
        }
    }

    private void PlaceRow(List<RoadsideBuildings.Lot> lots, double distance, RandomNumberGenerator rng)
    {
        int firstSide = rng.RandiRange(0, 1) == 0 ? -1 : 1;
        var landmarkInRow = false;
        foreach (int side in new int[] { firstSide, -firstSide })
        {
            var sideIndex = side + 1 >> 1;
            var deficit = _frontage[sideIndex] * LandmarkShare - _landmarkFrontage[sideIndex];
            RoadsideBuildings.Lot lot = default;
            if (deficit > rng.RandfRange(0.0f, 5.0f) && !landmarkInRow)
            {
                // Leave room for a large building when a smaller neighbour would fill its next slot.
                List<RoadsideBuildings.Asset> candidates = [ChooseLandmark(rng)];
                lot = FindLot(candidates, side, distance, rng);
            }
            else
            {
                lot = FindLot(_houses, side, distance, rng);
            }
            if (lot != null)
            {
                landmarkInRow = landmarkInRow || lot.Asset.Landmark;
                Record(lot);
                lots.Add(lot);
            }
        }
    }

    private RoadsideBuildings.Asset ChooseLandmark(RandomNumberGenerator rng)
    {
        var start = rng.RandiRange(0, _landmarks.Count - 1);
        RoadsideBuildings.Asset chosen = default;
        for (int index = 0; index < _landmarks.Count; index++)
        {
            var asset = _landmarks[(start + index) % _landmarks.Count];
            if (asset != _lastLandmark && (chosen == null || asset.Placements < chosen.Placements))
            {
                chosen = asset;
            }
        }
        return chosen;
    }

    private RoadsideBuildings.Lot FindLot(List<RoadsideBuildings.Asset> assets, int side, double distance, RandomNumberGenerator rng, double extraSetback = 0.0)
    {
        var start = rng.RandiRange(0, assets.Count - 1);
        double front = Road.BayEdge + Road.SidewalkWidth + LotMargin + 0.35 + extraSetback;
        double margin = extraSetback > 0.0 ? RearLotMargin : LotMargin;
        Transform3D streetFrame = _road.Sample(distance);
        double houseYaw = !assets[0].Landmark ? rng.RandfRange((float)-HouseYaw, (float)HouseYaw) : 0.0;
        foreach (double setback in new double[] { 0.0, 3.8, 7.6 })
        {
            var lateral = side * (front + setback);
            for (int index = 0; index < assets.Count; index++)
            {
                var asset = assets[(start + index) % assets.Count];
                if (asset == _lastLandmark)
                {
                    continue;
                }
                var halfDepth = (asset.Size.Z * Math.Cos(houseYaw) + asset.Size.X * Math.Abs(Math.Sin(houseYaw))) * 0.5;
                var center = lateral + side * halfDepth;
                if (_road.LaneDistanceScale(distance, center) <= 0.08)
                {
                    continue;
                }
                var origin = streetFrame * new Vector3((float)center, (float)GroundY, 0.0f);
                var basis = streetFrame.Basis.Rotated(Vector3.Up, (float)(side * Math.PI * 0.5 + asset.YawOffset + houseYaw));
                var frame = new Transform3D(basis, origin);
                var footprint = Rectangle(frame, new Vector2(asset.Size.X, asset.Size.Z) * 0.5f + Vector2.One * (float)margin);
                if (IsClear(footprint))
                {
                    var lot = new RoadsideBuildings.Lot();
                    lot.Asset = asset;
                    lot.Frame = frame;
                    lot.Footprint = footprint;
                    footprint.Building = true;
                    lot.Distance = distance;
                    lot.Side = side;
                    lot.Frontage = asset.Size.X * Math.Cos(houseYaw) / Math.Max(0.45, _road.LaneDistanceScale(distance, lateral));
                    return lot;
                }
            }
        }
        return null;
    }

    private void Record(RoadsideBuildings.Lot lot)
    {
        Reserve(lot.Footprint);
        var sideIndex = lot.Side + 1 >> 1;
        _frontage[sideIndex] += (float)lot.Frontage;
        if (lot.Asset.Landmark)
        {
            lot.Asset.Placements += 1;
            _lastLandmark = lot.Asset;
            _landmarkFrontage[sideIndex] += (float)lot.Frontage;
        }
    }

    private IEnumerable<int> RebuildWires(int first, int last, int replaceFrom)
    {
        var firstChanged = replaceFrom;
        RoadsideBuildings.Lot previous = default;
        List<RoadsideBuildings.Lot> neighbour = [null, null];
        List<RoadsideBuildings.Lot> rearNeighbour = [null, null];
        for (int index = first; index < last + 1; index++)
        {
            List<(Vector3 From, Vector3 To)> wires = [];
            foreach (RoadsideBuildings.Lot lot in _lotsBySection[index])
            {
                LinkNeighbour(wires, neighbour, lot, MaxNeighbourWireGap);
                if (previous != null && previous.Distance == lot.Distance && !previous.Asset.Landmark && !lot.Asset.Landmark)
                {
                    AddWire(wires, previous, lot);
                }
                previous = lot;
            }
            foreach (RoadsideBuildings.Lot lot in _rearLotsBySection[index])
            {
                LinkNeighbour(wires, rearNeighbour, lot, 40.0);
            }
            if (index < firstChanged && !wires.SequenceEqual((_wiresBySection.GetValueOrDefault(index) ?? [])))
            {
                firstChanged = index;
            }
            _wiresBySection[index] = wires;
            yield return firstChanged;
        }
    }

    private void LinkNeighbour(List<(Vector3 From, Vector3 To)> wires, List<RoadsideBuildings.Lot> neighbours, RoadsideBuildings.Lot lot, double maxGap)
    {
        var sideIndex = lot.Side + 1 >> 1;
        var neighbour = neighbours[sideIndex];
        if (!lot.Asset.Landmark && neighbour != null && lot.Distance - neighbour.Distance <= maxGap)
        {
            AddWire(wires, neighbour, lot);
        }
        neighbours[sideIndex] = lot.Asset.Landmark ? null : lot;
    }

    private void AddWire(List<(Vector3 From, Vector3 To)> wires, RoadsideBuildings.Lot first, RoadsideBuildings.Lot second)
    {
        var from = WireAnchor(first, second.Frame.Origin);
        var to = WireAnchor(second, first.Frame.Origin);
        var start = Flat(from);
        var end = Flat(to);
        var bounds = new Rect2(start, Vector2.Zero).Expand(end);
        foreach (Vector2I key in Cells(bounds))
        {
            foreach (RoadsideBuildings.Footprint other in (_occupied.GetValueOrDefault(key) ?? []))
            {
                if (!other.Building || other == first.Footprint || other == second.Footprint || !bounds.Intersects(other.Bounds, true))
                {
                    continue;
                }
                for (int edge = 0; edge < other.Points.Length; edge++)
                {
                    var next = (edge + 1) % other.Points.Length;
                    if (Geometry2D.SegmentIntersectsSegment(start, end, other.Points[edge], other.Points[next]).VariantType != Variant.Type.Nil)
                    {
                        return;
                    }
                }
            }
        }
        wires.Add((from, to));
    }

    private Vector3 WireAnchor(RoadsideBuildings.Lot lot, Vector3 toward)
    {
        var direction = lot.Frame.Basis.Transposed() * (toward - lot.Frame.Origin);
        var edge = Math.Min(lot.Asset.Size.X / Math.Max(Math.Abs(direction.X), 0.0001), lot.Asset.Size.Z / Math.Max(Math.Abs(direction.Z), 0.0001)) * 0.5;
        var height = Math.Min(10.0, lot.Asset.Size.Y - 0.40);
        return lot.Frame * new Vector3((float)(direction.X * edge), (float)height, (float)(direction.Z * edge));
    }

    private IEnumerable<int> ReserveStreets(int first, int last, List<float> branches)
    {
        double clearance = Road.BayEdge + Road.SidewalkWidth + 0.15;
        double start = (first - 2) * Road.SectionLength;
        double end = (last + 3) * Road.SectionLength;
        Transform3D previous = _road.Sample(start);
        int steps = Mathf.CeilToInt((end - start) / RoadStep);
        for (int index = 0; index < steps; index++)
        {
            Transform3D current = _road.Sample(start + (index + 1) * RoadStep);
            Reserve(new RoadsideBuildings.Footprint([
                Flat(previous * new Vector3((float)-clearance, 0.0f, 0.0f)),
                Flat(previous * new Vector3((float)clearance, 0.0f, 0.0f)),
                Flat(current * new Vector3((float)clearance, 0.0f, 0.0f)),
                Flat(current * new Vector3((float)-clearance, 0.0f, 0.0f)),
            ]));
            previous = current;
            yield return index;
        }
        foreach (float distance in branches)
        {
            Transform3D frame = _road.Sample(distance, Road.BranchX);
            Reserve(Rectangle(frame, new Vector2((float)(Road.BranchLength * 0.5 + 2.0), (float)(Road.BranchSidewalkEdge + 0.5))));
        }
    }

    private RoadsideBuildings.Footprint Rectangle(Transform3D frame, Vector2 halfSize)
    {
        return new RoadsideBuildings.Footprint([
            Flat(frame * new Vector3(-halfSize.X, 0, -halfSize.Y)),
            Flat(frame * new Vector3(halfSize.X, 0, -halfSize.Y)),
            Flat(frame * new Vector3(halfSize.X, 0, halfSize.Y)),
            Flat(frame * new Vector3(-halfSize.X, 0, halfSize.Y)),
        ]);
    }

    private void Reserve(RoadsideBuildings.Footprint footprint)
    {
        foreach (Vector2I key in Cells(footprint.Bounds))
        {
            if (!_occupied.ContainsKey(key))
            {
                _occupied[key] = [];
            }
            _occupied[key].Add(footprint);
        }
    }

    private bool IsClear(RoadsideBuildings.Footprint footprint)
    {
        foreach (Vector2I key in Cells(footprint.Bounds))
        {
            foreach (RoadsideBuildings.Footprint other in (_occupied.GetValueOrDefault(key) ?? []))
            {
                if (footprint.Bounds.Intersects(other.Bounds, true)
                    && !HasSeparatingEdge(footprint.Points, other.Points)
                    && !HasSeparatingEdge(other.Points, footprint.Points)
                    && Geometry2D.IntersectPolygons(footprint.Points, other.Points).Count > 0)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static bool HasSeparatingEdge(Vector2[] polygon, Vector2[] other)
    {
        // All footprints are convex. Leave near contacts to Godot's polygon intersection.
        for (int edge = 0; edge < polygon.Length; edge++)
        {
            Vector2 origin = polygon[edge];
            Vector2 axis = (polygon[(edge + 1) % polygon.Length] - origin).Orthogonal();
            float margin = (Math.Abs(axis.X) + Math.Abs(axis.Y)) * 0.001f;
            float min = 0.0f;
            float max = 0.0f;
            foreach (Vector2 point in polygon)
            {
                float projection = (point - origin).Dot(axis);
                min = Math.Min(min, projection);
                max = Math.Max(max, projection);
            }
            bool below = true;
            bool above = true;
            foreach (Vector2 point in other)
            {
                float projection = (point - origin).Dot(axis);
                below &= projection < min - margin;
                above &= projection > max + margin;
                if (!below && !above)
                    break;
            }
            if (below || above)
                return true;
        }
        return false;
    }

    private List<Vector2I> Cells(Rect2 bounds)
    {
        var first = (Vector2I)(bounds.Position / (float)GridSize).Floor();
        var last = (Vector2I)(bounds.End / (float)GridSize).Floor();
        List<Vector2I> keys = [];
        for (int x = first.X; x < last.X + 1; x++)
        {
            for (int y = first.Y; y < last.Y + 1; y++)
            {
                keys.Add(new Vector2I(x, y));
            }
        }
        return keys;
    }

    private Vector2 Flat(Vector3 point)
    {
        return new Vector2(point.X, point.Z);
    }
}
