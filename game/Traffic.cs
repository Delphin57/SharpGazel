using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class Traffic : Node3D
{
    [Signal]
    public delegate void PlayerInfractionEventHandler();
    [Signal]
    public delegate void PlayerCollisionEventHandler();

    private static readonly Texture2D ExplosionSheet = GD.Load<Texture2D>("res://textures/finale_explosion.png");
    private const int ExplosionTile = 80;
    private const string ExplosionAnimation = "burst";
    private static readonly List<PackedScene> CarModels = [
        GD.Load<PackedScene>("res://new_models/carr1 (2).fbx"),
        GD.Load<PackedScene>("res://new_models/carr2 (2).fbx"),
        GD.Load<PackedScene>("res://new_models/carr3 (2).fbx"),
        GD.Load<PackedScene>("res://new_models/carr4 (2).fbx"),
        GD.Load<PackedScene>("res://new_models/carr5 (2).fbx"),
        GD.Load<PackedScene>("res://new_models/carr6 (2).fbx"),
    ];

    private const double TrafficSpeedMin = 40.0 / 3.6;
    private const double TrafficSpeedMax = 70.0 / 3.6;
    private const double HornSpeedBonus = 5.2;
    private const double HornDuration = 3.0;
    internal const double CarSpacing = 8.0;
    internal const double RivalLateralClearance = 2.2;
    private const double SpawnSpacing = 19.0;
    private const double FinaleSpawnSpacing = 14.0;
    private const double SpawnDistance = 84.0;
    private const double RestoreAhead = 52.0;
    private const double RestoreBehind = 36.0;
    private const double FarAhead = 220.0;
    private const double FarBehind = -180.0;
    private const int CarsPerLane = 7;
    private const int RegularCarCount = CarsPerLane * Road.LaneCount;
    private static readonly int FinaleCarCount = Mathf.RoundToInt(RegularCarCount * 2 * 0.70);
    internal const double FinaleHornIntervalMultiplier = 3.0;
    private static readonly List<double> OpeningFinalGaps = [47.0, -12.0, 54.0];
    private const double CarMergeSeconds = 1.35;
    private const double DepartureShoveRate = 4.5;
    private const double FlightSeconds = 1.15;
    private const double FinaleApproachLength = 130.0;
    private const double FinaleClearAhead = 22.0;
    internal const double FinaleContactBuffer = 1.2;
    private const double SideYieldSeconds = 1.2;
    private const double SideYieldSpeed = 5.0;
    private const double ShuntSeconds = 0.52;
    public enum SideContact
    {
        Clear,
        Blocked,
        Push,
    }

    private sealed class Car
    {
        internal Node3D Model;
        internal MeshInstance3D Body;
        internal AudioStreamPlayer3D Horn;
        internal double HornCooldown;
        internal WheelRig Wheels = new();
        internal bool Swallowed = false;
        internal StandardMaterial3D Color;
        internal StandardMaterial3D HornColor;
        internal double HalfLength;
        internal double HalfWidth;
        internal int Lane;
        internal int Slot;
        internal double Gap;
        internal double Speed;
        internal double CurrentSpeed;
        internal double Lateral;
        internal double MergeStart;
        internal double MergeTime = CarMergeSeconds;
        internal double MergeRate = 1.0;
        internal double MergeCooldown;
        internal double BoostLeft = 0.0;
        internal bool HornYieldPending = false;
        internal bool Touching = false;
        internal bool PlayerPenalized = false;
        internal bool CountedForPlayer = false;
        internal double ShuntLeft = 0.0;
        internal double ShuntSpeed = 0.0;
        internal double YieldLeft = 0.0;
        internal double YieldSpeed = 0.0;
        internal double ScatterSide = 0.0;
        internal double ScatterTime = 0.0;

        internal bool InFlow()
        {
            return Model.Visible && !Swallowed && ScatterSide == 0.0;
        }

        internal bool OccupiesLane(int index)
        {
            return Lane == index || Math.Abs(Lateral - Road.LaneCenter(index)) < RivalLateralClearance;
        }
    }

    private List<Traffic.Car> _cars = [];
    private List<Traffic.Car> _openingCars = [];
    private List<Traffic.Car> _finaleReserve = [];
    private double _referenceProgress = 0.0;
    private bool _trafficSuppressed = false;
    private double _rivalProgress = double.PositiveInfinity;
    private double _rivalLateral = double.PositiveInfinity;
    private double _blockerProgress = double.PositiveInfinity;
    private double _blockerLateral = double.PositiveInfinity;
    private double _clearLeftFrom = double.PositiveInfinity;
    private double _clearLeftUntil = -double.PositiveInfinity;
    private int _clearPassLane = -1;
    private Vector2 _clearPassRange = new Vector2((float)double.PositiveInfinity, (float)-double.PositiveInfinity);
    private bool _finale = false;
    private double _finaleLine = double.PositiveInfinity;
    private int _finaleStartLanes = 0;
    private double _nextScatterSide = -1.0;
    private SpriteFrames _explosionFrames = new();
    private RandomNumberGenerator _rng = new();
    private List<Color> _paint = [
        new Color("d66e54"),
        new Color("d8ab56"),
        new Color("64a3b2"),
        new Color("77a789"),
        new Color("bac9ce"),
    ];

    internal IEnumerable PrepareCars()
    {
        _explosionFrames.AddAnimation(ExplosionAnimation);
        _explosionFrames.SetAnimationLoopMode(ExplosionAnimation, SpriteFrames.LoopMode.None);
        _explosionFrames.SetAnimationSpeed(ExplosionAnimation, 16.0);
        for (int index = 0; index < 6; index++)
        {
            var tile = new AtlasTexture();
            tile.Atlas = ExplosionSheet;
            tile.Region = new Rect2(index % 3 * ExplosionTile, Mathf.FloorToInt(index / 3.0) * ExplosionTile, ExplosionTile, ExplosionTile);
            tile.FilterClip = true;
            _explosionFrames.AddFrame(ExplosionAnimation, tile);
        }
        _rng.Seed = (ulong)5520;
        for (int lane = 0; lane < Road.LaneCount; lane++)
        {
            for (int slot = 0; slot < CarsPerLane; slot++)
            {
                var car = BuildCar(lane, slot);
                car.MergeCooldown = _rng.RandfRange(12.0f, 30.0f);
                car.Gap = 20.0 + lane * 6.0 + slot * 51.0;
                car.Speed = _rng.RandfRange((float)TrafficSpeedMin, (float)TrafficSpeedMax);
                car.CurrentSpeed = car.Speed;
                _cars.Add(car);
                if (lane != Road.RightLane - 1 && slot == 0)
                {
                    _openingCars.Add(car);
                }
                yield return null;
            }
        }
        for (int index = 0; index < FinaleCarCount - RegularCarCount; index++)
        {
            var lane = index % Road.LaneCount;
            var slot = CarsPerLane + Mathf.FloorToInt(index / Road.LaneCount);
            var car = BuildCar(lane, slot);
            car.Model.Hide();
            _finaleReserve.Add(car);
            yield return null;
        }
    }

    private Traffic.Car BuildCar(int lane, int slot)
    {
        var car = new Traffic.Car();
        car.Lane = lane;
        car.Slot = slot;
        car.Lateral = Road.LaneCenter(lane);
        car.MergeStart = car.Lateral;
        var variant = (lane * CarsPerLane + slot) % CarModels.Count;
        car.Model = ModelParts.VehicleModel(this, CarModels[variant], 0.86);
        car.Model.Name = $"Car_{lane}_{slot}";
        car.Horn = AudioEvents.SpatialHorn(car.Model, 1.02 + variant * 0.045, -2.0);
        car.HornCooldown = 1.4 + Mathf.PosMod(slot * 2.7 + lane * 1.3, 10.0);
        var bounds = ModelParts.ModelBounds(car.Model);
        car.HalfLength = bounds.Size.Z * 0.5 - 0.10;
        car.HalfWidth = bounds.Size.X * 0.5 - 0.08;
        foreach (Node child in car.Model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = child as MeshInstance3D;
            if (mesh.Mesh.GetSurfaceCount() > 1)
            {
                car.Body = mesh;
                car.Color = ModelParts.Paint(mesh, 0, _paint[(lane + slot * 3) % _paint.Count]);
                car.HornColor = car.Color.Duplicate() as StandardMaterial3D;
                car.HornColor.EmissionEnabled = true;
                car.HornColor.Emission = new Color("fce073");
                car.HornColor.EmissionEnergyMultiplier = 0.38f;
                ModelParts.Paint(mesh, 1, new Color("e3dfcc"));
            }
            else
            {
                ModelParts.Paint(mesh, 0, new Color("25292d"));
            }
        }
        car.Wheels.Bind(car.Model);
        return car;
    }

    internal void StageOpening(Road road, double progress, double approach)
    {
        foreach (Traffic.Car car in _cars)
        {
            car.Model.Visible = _openingCars.Contains(car);
        }
        for (int index = 0; index < _openingCars.Count; index++)
        {
            var car = _openingCars[index];
            car.Gap = Mathf.Lerp(-20.0 + index * 6.0, OpeningFinalGaps[index], approach) - progress;
        }
        PlaceCars(road, progress);
    }

    internal void StartRace(Road road, double progress)
    {
        foreach (Traffic.Car car in _cars)
        {
            if (!car.Model.Visible)
            {
                double side = car.Slot < 4 ? 1.0 : -1.0;
                car.Gap = side * (SpawnDistance + car.Slot % 4 * 32.0 + car.Lane * 2.0);
                if (car.Lane == Road.RightLane - 2 && car.Slot is 1 or 2 or 3)
                {
                    car.Gap += 22.0;
                }
                if (car.Slot == 0)
                {
                    car.Gap = Road.SightLimit;
                    car.Speed = TrafficSpeedMin;
                    car.CurrentSpeed = car.Speed;
                }
            }
            car.Model.Show();
        }
        PlaceCars(road, progress);
    }

    internal int OvertakingLane(double rivalProgress, int lane, double playerProgress, int playerLane)
    {
        var room = Math.Min(55.0, SpaceAhead(rivalProgress, lane));
        if (lane == playerLane && playerProgress > rivalProgress)
        {
            room = Math.Min(room, playerProgress - rivalProgress);
        }
        var best = lane;
        var bestSpace = room;
        var openLane = lane;
        var openSpace = 38.0;
        foreach (int candidate in new int[] { lane - 1, lane + 1 })
        {
            if (candidate < 0 || candidate >= Road.LaneCount)
            {
                continue;
            }
            if (candidate == playerLane && Math.Abs(rivalProgress - playerProgress) < 24.0)
            {
                continue;
            }
            if (!CanMerge(rivalProgress, Road.LaneCenter(candidate)))
            {
                continue;
            }
            var space = SpaceAhead(rivalProgress, candidate);
            if (candidate == playerLane && playerProgress > rivalProgress)
            {
                space = Math.Min(space, playerProgress - rivalProgress);
            }
            if (space > Math.Max(room + 7.0, bestSpace))
            {
                best = candidate;
                bestSpace = space;
            }
            if (space > openSpace)
            {
                openLane = candidate;
                openSpace = space;
            }
        }
        return best == lane ? openLane : best;
    }

    private double SpaceAhead(double rivalProgress, int lane, Traffic.Car ignored = null)
    {
        var space = double.PositiveInfinity;
        if (Math.Abs(Road.LaneCenter(lane) - _blockerLateral) < RivalLateralClearance && _blockerProgress > rivalProgress)
        {
            space = _blockerProgress - rivalProgress;
        }
        foreach (Traffic.Car car in _cars)
        {
            if (car == ignored || !car.InFlow() || !car.OccupiesLane(lane))
            {
                continue;
            }
            var offset = _referenceProgress + car.Gap - rivalProgress;
            if (offset > 0.0)
            {
                space = Math.Min(space, offset);
            }
        }
        return space;
    }

    internal bool CanMerge(double progress, double lateral, double previousLateral = double.PositiveInfinity)
    {
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow())
            {
                continue;
            }
            var laneX = car.Lateral;
            if (Math.Abs(laneX - lateral) < RivalLateralClearance && Math.Abs(laneX - previousLateral) >= RivalLateralClearance)
            {
                if (Math.Abs(_referenceProgress + car.Gap - progress) < CarSpacing + 1.5)
                {
                    return false;
                }
            }
        }
        return true;
    }

    internal double FrontLimit(double progress, double lateral)
    {
        var limit = double.PositiveInfinity;
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow())
            {
                continue;
            }
            if (Math.Abs(car.Lateral - lateral) < RivalLateralClearance)
            {
                var carProgress = _referenceProgress + car.Gap;
                if (carProgress > progress)
                {
                    limit = Math.Min(limit, carProgress - CarSpacing);
                }
            }
        }
        return limit;
    }

    internal double RivalLimit(double progress, double lateral, bool ignoreCars = false)
    {
        double limit = ignoreCars ? double.PositiveInfinity : FrontLimit(progress, lateral);
        if (Math.Abs(lateral - _blockerLateral) < RivalLateralClearance && _blockerProgress > progress)
        {
            limit = Math.Min(limit, _blockerProgress - CarSpacing);
        }
        return limit;
    }

    internal void TrackBlocker(double progress, double lateral)
    {
        _blockerProgress = progress;
        _blockerLateral = lateral;
    }

    internal bool LaneClearForPlayer(int lane, double progress, double speed, double duration)
    {
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow() || !car.OccupiesLane(lane))
            {
                continue;
            }
            var gap = _referenceProgress + car.Gap - progress;
            var boostDistance = HornSpeedBonus * Math.Min(car.BoostLeft, duration);
            double forecastSpeed = gap > 0.0 ? car.CurrentSpeed : car.Speed;
            var projectedGap = gap + (forecastSpeed - speed) * duration + (gap > 0.0 ? 0.0 : boostDistance);
            if (!Cab.HasMergeClearance(gap, projectedGap, car.HalfLength))
            {
                return false;
            }
        }
        return true;
    }

    internal double PlayerLimit(double progress, double lateral)
    {
        var limit = double.PositiveInfinity;
        double buffer = IsFinaleApproach(progress) ? FinaleContactBuffer : 0.12;
        foreach (Traffic.Car car in _cars)
        {
            var carProgress = _referenceProgress + car.Gap;
            if (car.InFlow() && Math.Abs(car.Lateral - lateral) < Cab.HalfWidth + car.HalfWidth && carProgress >= progress)
            {
                limit = Math.Min(limit, carProgress - Cab.FrontLength - car.HalfLength - buffer);
            }
        }
        return Math.Max(progress, limit);
    }

    internal double FollowSpeed(double progress, double lateral)
    {
        var pace = double.PositiveInfinity;
        foreach (Traffic.Car car in _cars)
        {
            var gap = _referenceProgress + car.Gap - progress;
            if (car.InFlow() && gap >= 0.0 && Math.Abs(car.Lateral - lateral) < Cab.HalfWidth + car.HalfWidth)
            {
                var room = gap - Cab.FrontLength - car.HalfLength - FinaleContactBuffer - 2.0;
                pace = Math.Min(pace, Math.Max(0.0, car.CurrentSpeed + room * 0.65));
            }
        }
        return pace;
    }

    internal bool CanSideswipe(int lane, double progress, double speed)
    {
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow() || !car.OccupiesLane(lane))
            {
                continue;
            }
            var gap = _referenceProgress + car.Gap - progress;
            if (Math.Abs(gap) <= 3.8 && Math.Abs(speed - car.CurrentSpeed) < 10.0)
            {
                return true;
            }
        }
        return false;
    }

    internal bool CanCutIn(int lane, double progress, double speed)
    {
        var followingClose = false;
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow() || !car.OccupiesLane(lane))
            {
                continue;
            }
            var gap = _referenceProgress + car.Gap - progress;
            if (!Cab.HasMergeClearance(gap, gap, car.HalfLength))
            {
                return false;
            }
            followingClose = followingClose || gap < 0.0 && gap > -13.0 && car.CurrentSpeed - speed > 1.8;
        }
        return followingClose;
    }

    internal void CheckPlayerCutIn(double progress, double from, double to, double speed)
    {
        if (Mathf.IsEqualApprox(from, to))
        {
            return;
        }
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow() || car.CurrentSpeed - speed <= 1.8)
            {
                continue;
            }
            var width = Cab.HalfWidth + car.HalfWidth;
            var gap = progress - (_referenceProgress + car.Gap);
            if (gap > 0.0 && gap < 13.0 && Math.Abs(car.Lateral - from) >= width && Math.Abs(car.Lateral - to) < width)
            {
                ReportPlayerContact(car);
            }
        }
    }

    private void ReportPlayerContact(Traffic.Car car)
    {
        if (!car.PlayerPenalized)
        {
            car.PlayerPenalized = true;
            EmitSignal(SignalName.PlayerInfraction);
        }
    }

    private void ReportPlayerCollision(Traffic.Car car)
    {
        if (!car.CountedForPlayer)
        {
            car.CountedForPlayer = true;
            EmitSignal(SignalName.PlayerCollision);
        }
    }

    internal Traffic.SideContact PushSide(double progress, double from, double to)
    {
        if (Mathf.IsEqualApprox(from, to))
        {
            return Traffic.SideContact.Clear;
        }
        var direction = Math.Sign(to - from);
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow())
            {
                continue;
            }
            var width = Cab.HalfWidth + car.HalfWidth;
            if ((car.Lateral - from) * direction <= 0.0 || Math.Abs(car.Lateral - to) >= width)
            {
                continue;
            }
            var gap = _referenceProgress + car.Gap - progress;
            if (Cab.HasMergeClearance(gap, gap, car.HalfLength))
            {
                continue;
            }
            var touched = gap <= Cab.FrontLength + car.HalfLength + 0.24 && gap >= -Cab.RearLength - car.HalfLength - 0.24;
            if (touched)
            {
                if (IsFinaleApproach(progress))
                {
                    return Traffic.SideContact.Blocked;
                }
                ReportPlayerContact(car);
                ReportPlayerCollision(car);
                if (car.YieldLeft <= 0.0)
                {
                    car.YieldLeft = SideYieldSeconds;
                    car.YieldSpeed = Math.Clamp(car.CurrentSpeed * 0.25, 0.0, SideYieldSpeed);
                    car.BoostLeft = 0.0;
                    if (car.Body != null)
                    {
                        car.Body.SetSurfaceOverrideMaterial(0, car.Color);
                    }
                    car.HornYieldPending = false;
                    car.ShuntLeft = 0.0;
                }
                return Traffic.SideContact.Push;
            }
            return Traffic.SideContact.Blocked;
        }
        return Traffic.SideContact.Clear;
    }

    internal bool ClearDepartureMerge(double progress, double speed, double duration, double nextLateral)
    {
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow() || car.Lane != Road.RightLane)
            {
                continue;
            }
            var gap = _referenceProgress + car.Gap - progress;
            var projected = gap + (car.CurrentSpeed - speed) * duration;
            if (!Cab.HasMergeClearance(gap, projected, car.HalfLength))
            {
                ShoveLeft(car);
            }
        }
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow() || Math.Abs(car.Lateral - nextLateral) >= Cab.HalfWidth + car.HalfWidth)
            {
                continue;
            }
            var gap = _referenceProgress + car.Gap - progress;
            if (gap > -Cab.RearLength - car.HalfLength && gap < Cab.FrontLength + car.HalfLength)
            {
                return false;
            }
        }
        return true;
    }

    private void ShoveLeft(Traffic.Car car)
    {
        var target = car.Lane - 1;
        if (target > 0)
        {
            foreach (Traffic.Car other in _cars)
            {
                if (other.InFlow() && other.Lane == target && Math.Abs(other.Gap - car.Gap) < CarSpacing)
                {
                    ShoveLeft(other);
                }
            }
        }
        else
        {
            // The outermost lane has no lane to its left. Use the first gap ahead.
            var adjustedGap = car.Gap;
            while (true)
            {
                var nextGap = adjustedGap;
                foreach (Traffic.Car other in _cars)
                {
                    if (other.InFlow() && other.Lane == target && Math.Abs(other.Gap - adjustedGap) < CarSpacing)
                    {
                        nextGap = Math.Max(nextGap, other.Gap + CarSpacing);
                    }
                }
                if (nextGap == adjustedGap)
                {
                    break;
                }
                adjustedGap = nextGap;
            }
            car.Gap = adjustedGap;
        }
        BeginMerge(car, target);
        car.MergeRate = DepartureShoveRate;
        car.MergeCooldown = 4.0;
    }

    internal double PushFromBehind(double driverProgress, double lateral, double speed)
    {
        if (_finale)
        {
            return 0.0;
        }
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow() || car.ShuntLeft > 0.0 || Math.Abs(car.Lateral - lateral) >= Cab.HalfWidth + car.HalfWidth)
            {
                continue;
            }
            var gap = _referenceProgress + car.Gap - driverProgress;
            var closing = speed - car.CurrentSpeed;
            if (gap >= 0.0 && gap <= Cab.FrontLength + car.HalfLength + 0.24 && closing > 0.85)
            {
                ReportPlayerContact(car);
                ReportPlayerCollision(car);
                if (car.MergeTime >= CarMergeSeconds)
                {
                    TryYieldLane(car, driverProgress, lateral, speed);
                }
                car.ShuntSpeed = Math.Clamp(closing * 0.75, 2.1, 7.0);
                car.ShuntLeft = ShuntSeconds;
                return Math.Clamp(0.45 + closing * 0.06, 0.45, 1.0);
            }
        }
        return 0.0;
    }

    internal bool BoostCarAhead(int lane, double driverProgress, double reach = double.PositiveInfinity, bool reply = false)
    {
        Traffic.Car closest = default;
        foreach (Traffic.Car car in _cars)
        {
            var gap = _referenceProgress + car.Gap - car.HalfLength - driverProgress;
            if (car.InFlow() && car.OccupiesLane(lane) && gap >= -0.5 && gap <= reach && (closest == null || car.Gap < closest.Gap))
            {
                closest = car;
            }
        }
        if (closest == null)
        {
            return false;
        }
        closest.BoostLeft = HornDuration;
        closest.HornYieldPending = true;
        if (reply && closest.HornCooldown <= 0.0)
        {
            Honk(closest);
        }
        if (closest.Body != null)
        {
            closest.Body.SetSurfaceOverrideMaterial(0, closest.HornColor);
        }
        return true;
    }

    internal bool Advance(double delta, double playerLateral, double playerSpeed, bool parked, Road road, double progress, double rivalProgress, double rivalLateral)
    {
        _rivalProgress = rivalProgress;
        _rivalLateral = rivalLateral;
        if (_trafficSuppressed)
        {
            _referenceProgress = progress;
            return false;
        }
        _cars.Sort((a, b) => b.Gap.CompareTo(a.Gap));
        foreach (Traffic.Car car in _cars)
        {
            if (car.InFlow())
            {
                if (car.HornYieldPending && car.BoostLeft > 0.0 && car.MergeTime >= CarMergeSeconds)
                {
                    car.HornYieldPending = !TryYieldLane(car, progress, playerLateral, playerSpeed);
                }
                AdvanceMerge(car, delta, progress, playerLateral, playerSpeed);
            }
        }
        List<Traffic.Car> leaders = [];
        var collided = false;
        var finaleApproach = IsFinaleApproach(progress);
        foreach (Traffic.Car car in _cars)
        {
            if (car.Swallowed)
            {
                car.Gap += _referenceProgress - progress;
                continue;
            }
            var boostedSeconds = Math.Min(car.BoostLeft, delta);
            var previousPosition = _referenceProgress + car.Gap;
            if (car.ScatterSide != 0.0)
            {
                AdvanceScattered(car, delta, previousPosition - progress);
                continue;
            }
            var yielding = car.YieldLeft > 0.0;
            double requestedSpeed = yielding ? Math.Min(car.Speed, car.YieldSpeed) : car.Speed;
            var shunt = car.ShuntSpeed * (car.ShuntLeft / ShuntSeconds);
            var desiredGap = previousPosition - progress + (requestedSpeed + shunt) * delta + HornSpeedBonus * boostedSeconds;
            car.ShuntLeft = Math.Max(0.0, car.ShuntLeft - delta);
            car.YieldLeft = Math.Max(0.0, car.YieldLeft - delta);
            if (previousPosition <= rivalProgress && Math.Abs(car.Lateral - rivalLateral) < RivalLateralClearance)
            {
                desiredGap = Math.Min(desiredGap, rivalProgress - progress - CarSpacing);
            }
            if (previousPosition <= _blockerProgress && Math.Abs(car.Lateral - _blockerLateral) < RivalLateralClearance)
            {
                desiredGap = Math.Min(desiredGap, _blockerProgress - progress - CarSpacing);
            }
            var ahead = previousPosition >= _referenceProgress;
            var contactGap = (ahead ? Cab.FrontLength : Cab.RearLength) + car.HalfLength + 0.12;
            var alongsidePlayer = !parked && Math.Abs(car.Lateral - playerLateral) < Cab.HalfWidth + car.HalfWidth;
            if (finaleApproach && alongsidePlayer && !ahead)
            {
                desiredGap = Math.Min(desiredGap, -contactGap - FinaleContactBuffer);
            }
            var closed = ReservedRange(car.Lane);
            if (previousPosition < closed.X)
            {
                desiredGap = Math.Min(desiredGap, closed.X - progress - CarSpacing);
            }
            foreach (Traffic.Car leader in leaders)
            {
                if (Math.Abs(leader.Lateral - car.Lateral) < leader.HalfWidth + car.HalfWidth + 0.18)
                {
                    desiredGap = Math.Min(desiredGap, leader.Gap - CarSpacing);
                }
            }
            var trafficGap = Math.Max(previousPosition - progress, desiredGap);
            if (alongsidePlayer && !finaleApproach)
            {
                if (ahead && trafficGap < contactGap + 0.55 || !ahead && trafficGap > -contactGap)
                {
                    if (!car.Touching)
                    {
                        collided = true;
                        ReportPlayerCollision(car);
                    }
                    car.Touching = true;
                }
                else if (Math.Abs(trafficGap) > contactGap + 0.7)
                {
                    car.Touching = false;
                }
                if (!ahead)
                {
                    trafficGap = Math.Min(trafficGap, -contactGap);
                }
            }
            else
            {
                car.Touching = false;
            }
            car.Gap = trafficGap;
            var distance = progress + car.Gap - previousPosition;
            car.CurrentSpeed = distance / delta;
            car.HornCooldown = Math.Max(0.0, car.HornCooldown - delta);
            if (car.HornCooldown == 0.0 && Math.Abs(trafficGap) < 33.0)
            {
                if (car.CurrentSpeed + 2.0 < car.Speed || Math.Abs(car.Lateral - playerLateral) < 4.0 && Math.Abs(trafficGap) < 14.0)
                {
                    Honk(car);
                }
            }
            car.Wheels.Roll(distance);
            leaders.Add(car);
            car.BoostLeft -= boostedSeconds;
            if (car.Body != null && boostedSeconds > 0.0 && car.BoostLeft <= 0.0)
            {
                car.Body.SetSurfaceOverrideMaterial(0, car.Color);
            }
        }
        foreach (Traffic.Car car in _cars)
        {
            var behind = car.Gap < (car.ScatterSide == 0.0 ? FarBehind : -Road.SightLimit - 12.0);
            if (!car.Swallowed && (behind || !_finale && car.Gap > FarAhead))
            {
                Recycle(car, car.Gap > FarAhead ? -1.0 : 1.0, progress);
            }
        }
        PlaceCars(road, progress);
        return collided;
    }

    private void Honk(Traffic.Car car)
    {
        var interval = 7.0 + Mathf.PosMod(car.Slot * 1.9 + car.Lane * 2.7, 7.0);
        car.HornCooldown = interval * (_finale ? FinaleHornIntervalMultiplier : 1.0);
        AudioEvents.PlayEffect(car.Horn);
    }

    private void AdvanceMerge(Traffic.Car car, double delta, double progress, double playerLateral, double playerSpeed)
    {
        if (car.MergeTime < CarMergeSeconds)
        {
            car.MergeTime = Math.Min(CarMergeSeconds, car.MergeTime + delta * car.MergeRate);
            car.Lateral = Mathf.Lerp(car.MergeStart, Road.LaneCenter(car.Lane), Mathf.SmoothStep(0.0, CarMergeSeconds, car.MergeTime));
            return;
        }
        if (car.YieldLeft > 0.0)
        {
            return;
        }
        var origin = _referenceProgress + car.Gap;
        if (YieldsAtFinale(car.Lane, origin))
        {
            var nextLane = FinaleYieldLane(car.Lane);
            if (CarLaneIsClear(car, nextLane, progress, playerLateral, playerSpeed, true))
            {
                BeginMerge(car, nextLane);
            }
            return;
        }
        car.MergeCooldown -= delta;
        if (car.MergeCooldown > 0.0)
        {
            return;
        }
        car.MergeCooldown = _rng.RandfRange(14.0f, 32.0f);
        if (Math.Abs(car.Gap) > Road.SightLimit + 28.0)
        {
            return;
        }
        int first = _rng.Randf() < 0.5 ? -1 : 1;
        foreach (int direction in new int[] { first, -first })
        {
            int target = car.Lane + direction;
            if (target < 0 || target >= Road.LaneCount || !CarLaneIsClear(car, target, progress, playerLateral, playerSpeed))
            {
                continue;
            }
            var room = SpaceAhead(origin, target, car);
            var currentRoom = SpaceAhead(origin, car.Lane, car);
            if (room < Math.Min(26.0, currentRoom + 5.0))
            {
                continue;
            }
            BeginMerge(car, target);
            return;
        }
    }

    private void BeginMerge(Traffic.Car car, int lane)
    {
        car.MergeStart = car.Lateral;
        car.MergeTime = 0.0;
        car.MergeRate = 1.0;
        car.Lane = lane;
        car.YieldLeft = 0.0;
    }

    private bool TryYieldLane(Traffic.Car car, double progress, double playerLateral, double playerSpeed)
    {
        foreach (int direction in new int[] { -1, 1 })
        {
            var target = car.Lane + direction;
            if (target >= 0 && target < Road.LaneCount && CarLaneIsClear(car, target, progress, playerLateral, playerSpeed))
            {
                BeginMerge(car, target);
                return true;
            }
        }
        return false;
    }

    private bool CarLaneIsClear(Traffic.Car car, int lane, double playerProgress, double playerLateral, double playerSpeed, bool finaleYield = false)
    {
        var center = Road.LaneCenter(lane);
        var at = _referenceProgress + car.Gap;
        if (!finaleYield && YieldsAtFinale(lane, at))
        {
            return false;
        }
        // A car slowing behind the starter can merge at its present pace.
        double mergeSpeed = finaleYield ? Math.Min(car.Speed, car.CurrentSpeed + 2.0) : car.Speed;
        var after = at + mergeSpeed * CarMergeSeconds;
        var closed = ReservedRange(lane);
        if (at < closed.Y + CarSpacing && after > closed.X - CarSpacing)
        {
            return false;
        }
        if (Math.Abs(center - _blockerLateral) < RivalLateralClearance && Math.Abs(at - _blockerProgress) < 34.0)
        {
            return false;
        }
        if (Math.Abs(center - _rivalLateral) < RivalLateralClearance && Math.Abs(at - _rivalProgress) < 36.0)
        {
            return false;
        }
        if (Math.Abs(center - playerLateral) < RivalLateralClearance)
        {
            var gap = playerProgress - at;
            var futureGap = gap + (playerSpeed - mergeSpeed) * CarMergeSeconds;
            if (!Cab.HasMergeClearance(-gap, -futureGap, car.HalfLength))
            {
                return false;
            }
        }
        foreach (Traffic.Car other in _cars)
        {
            if (other == car || !other.InFlow() || !other.OccupiesLane(lane))
            {
                continue;
            }
            var gap = other.Gap - car.Gap;
            var futureGap = gap + (other.CurrentSpeed - mergeSpeed) * CarMergeSeconds;
            var spacing = CarSpacing + 2.0;
            if (Math.Min(gap, futureGap) < spacing && Math.Max(gap, futureGap) > -spacing)
            {
                return false;
            }
        }
        return true;
    }

    internal void PlaceCars(Road road, double progress)
    {
        _referenceProgress = progress;
        foreach (Traffic.Car car in _cars)
        {
            if (car.Swallowed)
            {
                continue;
            }
            car.Model.Transform = road.Sample(progress + car.Gap, car.Lateral);
            if (car.ScatterSide != 0.0)
            {
                var flight = car.ScatterTime / FlightSeconds;
                var lift = Math.Sin(Math.PI * flight);
                car.Model.TranslateObjectLocal(new Vector3((float)(car.ScatterSide * 13.0 * flight), (float)(3.8 * lift), 0.0f));
                car.Model.RotateObjectLocal(Vector3.Up, (float)(car.ScatterSide * flight * 2.6));
                car.Model.RotateObjectLocal(Vector3.Forward, (float)(car.ScatterSide * (lift * 3.5 + flight * 1.1)));
            }
        }
    }

    internal void PrepareFinaleApproach(double stopLine, int playerLane, int rivalLane)
    {
        _finaleLine = stopLine;
        _finaleStartLanes = 1 << playerLane | 1 << rivalLane;
    }

    internal bool IsFinaleApproach(double progress)
    {
        return double.IsFinite(_finaleLine) && progress >= _finaleLine - FinaleApproachLength && progress <= _finaleLine + FinaleClearAhead;
    }

    internal bool YieldsAtFinale(int lane, double progress)
    {
        return IsFinaleApproach(progress) && (_finaleStartLanes & 1 << lane) != 0;
    }

    private int FinaleYieldLane(int lane)
    {
        var closest = -1;
        for (int candidate = 0; candidate < Road.LaneCount; candidate++)
        {
            if ((_finaleStartLanes & 1 << candidate) == 0 && (closest < 0 || Math.Abs(candidate - lane) < Math.Abs(closest - lane)))
            {
                closest = candidate;
            }
        }
        return lane + Math.Sign(closest - lane);
    }

    internal void StartFinale(Road road)
    {
        if (_finale)
        {
            return;
        }
        _finale = true;
        _finaleLine = double.PositiveInfinity;
        foreach (Traffic.Car car in _cars)
        {
            car.Speed = Math.Min(car.Speed, _rng.RandfRange(7.5f, 11.0f));
        }
        foreach (Traffic.Car car in _finaleReserve)
        {
            Recycle(car, 1.0, _referenceProgress);
            _cars.Add(car);
        }
        _finaleReserve.Clear();
        foreach (Traffic.Car car in _cars)
        {
            car.HornCooldown *= FinaleHornIntervalMultiplier;
        }
        PlaceCars(road, _referenceProgress);
    }

    internal int ScatterInPath(double driverProgress, double lateral, double frontLength, double halfWidth, Node3D rammer, double rearLength = 0.0, double forwardTravel = 0.0)
    {
        var hits = 0;
        foreach (Traffic.Car car in _cars)
        {
            if (!car.InFlow() || Math.Abs(car.Lateral - lateral) >= halfWidth + car.HalfWidth)
            {
                continue;
            }
            var gap = _referenceProgress + car.Gap - driverProgress;
            if (gap >= -rearLength - car.HalfLength && gap <= forwardTravel + frontLength + car.HalfLength + 0.65)
            {
                ShowExplosion(rammer, car.Model.GlobalPosition, frontLength);
                if (rammer is Cab)
                {
                    ReportPlayerCollision(car);
                }
                car.ScatterSide = _nextScatterSide;
                car.ScatterTime = 0.0;
                car.Touching = false;
                _nextScatterSide = -_nextScatterSide;
                hits += 1;
            }
        }
        return hits;
    }

    internal void ShowExplosion(Node3D rammer, Vector3 impactPoint, double frontLength)
    {
        var sprite = CreateExplosion();
        sprite.AnimationFinished += sprite.QueueFree;
        rammer.AddChild(sprite);
        double side = rammer.ToLocal(impactPoint).X;
        sprite.Position = new Vector3((float)Math.Clamp(side, -1.6, 1.6), 1.6f, (float)(-frontLength - 2.5));
        sprite.Play(ExplosionAnimation);
    }

    internal AnimatedSprite3D CreateExplosion()
    {
        var sprite = new AnimatedSprite3D();
        sprite.Name = "FinaleExplosion";
        sprite.SpriteFrames = _explosionFrames;
        sprite.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        sprite.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        sprite.PixelSize = 0.070f;
        sprite.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        sprite.Animation = ExplosionAnimation;
        return sprite;
    }

    private void AdvanceScattered(Traffic.Car car, double delta, double gap)
    {
        var step = Math.Min(delta, FlightSeconds - car.ScatterTime);
        car.ScatterTime += step;
        car.Gap = gap + step * Mathf.Lerp(19.0, 0.0, car.ScatterTime / FlightSeconds);
    }

    internal void ReserveLeft(double fromProgress, double untilProgress, double playerProgress)
    {
        _clearLeftFrom = fromProgress;
        _clearLeftUntil = untilProgress;
        foreach (Traffic.Car car in _cars)
        {
            if (car.InFlow() && car.OccupiesLane(0) && InLeftReservation(playerProgress + car.Gap))
            {
                Recycle(car, 1.0, playerProgress);
            }
        }
    }

    internal void ReleaseLeft()
    {
        _clearLeftFrom = double.PositiveInfinity;
        _clearLeftUntil = -double.PositiveInfinity;
    }

    internal void ReservePassingLane(int lane, double fromProgress, double untilProgress, double playerProgress)
    {
        _clearPassLane = lane;
        _clearPassRange = new Vector2((float)fromProgress, (float)untilProgress);
        foreach (Traffic.Car car in _cars)
        {
            if (car.InFlow() && car.OccupiesLane(lane) && InReservation(lane, playerProgress + car.Gap))
            {
                Recycle(car, 1.0, playerProgress);
            }
        }
    }

    internal void ReleasePassingLane()
    {
        _clearPassLane = -1;
        _clearPassRange = new Vector2((float)double.PositiveInfinity, (float)-double.PositiveInfinity);
    }

    private Vector2 ReservedRange(int lane)
    {
        if (lane == _clearPassLane)
        {
            return _clearPassRange;
        }
        if (lane == 0)
        {
            return new Vector2((float)_clearLeftFrom, (float)_clearLeftUntil);
        }
        return new Vector2((float)double.PositiveInfinity, (float)-double.PositiveInfinity);
    }

    internal bool InReservation(int lane, double progress)
    {
        var closed = ReservedRange(lane);
        return progress >= closed.X && progress <= closed.Y;
    }

    private bool InLeftReservation(double progress)
    {
        return progress >= _clearLeftFrom && progress <= _clearLeftUntil;
    }

    private void Recycle(Traffic.Car car, double direction, double playerProgress, double spawnDistance = SpawnDistance)
    {
        var gap = direction * (spawnDistance + _rng.RandfRange(0, 8));
        double spacing = _finale ? FinaleSpawnSpacing : SpawnSpacing;
        while (!SpawnClear(car, gap, playerProgress))
        {
            gap += direction * spacing;
        }
        double speed = _finale ? _rng.RandfRange(7.5f, 12.0f) : _rng.RandfRange((float)TrafficSpeedMin, (float)TrafficSpeedMax);
        ResetCar(car, gap, speed);
    }

    private void ResetCar(Traffic.Car car, double gap, double speed)
    {
        car.Gap = gap;
        car.Speed = speed;
        car.CurrentSpeed = speed;
        car.Lateral = Road.LaneCenter(car.Lane);
        car.MergeStart = car.Lateral;
        car.MergeTime = CarMergeSeconds;
        car.MergeRate = 1.0;
        car.MergeCooldown = _rng.RandfRange(14.0f, 32.0f);
        car.Horn.Stop();
        car.Touching = false;
        car.PlayerPenalized = false;
        car.CountedForPlayer = false;
        car.BoostLeft = 0.0;
        car.HornYieldPending = false;
        car.ShuntLeft = 0.0;
        car.YieldLeft = 0.0;
        car.Swallowed = false;
        car.ScatterSide = 0.0;
        car.ScatterTime = 0.0;
        car.Model.Show();
        if (car.Body != null)
        {
            car.Body.SetSurfaceOverrideMaterial(0, car.Color);
        }
    }

    internal void SetTrafficSuppressed(bool active, Road road, double progress)
    {
        if (active == _trafficSuppressed)
        {
            return;
        }
        _trafficSuppressed = active;
        for (int index = 0; index < _cars.Count; index++)
        {
            var car = _cars[index];
            if (active)
            {
                car.Model.Hide();
                car.Horn.Stop();
            }
            else
            {
                car.Lane = index % Road.LaneCount;
                var ahead = index % (Road.LaneCount * 2) < Road.LaneCount;
                Recycle(car, ahead ? 1.0 : -1.0, progress, ahead ? RestoreAhead : RestoreBehind);
            }
        }
        if (!active)
        {
            PlaceCars(road, progress);
        }
    }

    private bool SpawnClear(Traffic.Car car, double gap, double playerProgress)
    {
        var position = playerProgress + gap;
        if (InReservation(car.Lane, position) || YieldsAtFinale(car.Lane, position))
        {
            return false;
        }
        if (Math.Abs(Road.LaneCenter(car.Lane) - _rivalLateral) < RivalLateralClearance)
        {
            if (Math.Abs(position - _rivalProgress) < SpawnSpacing)
            {
                return false;
            }
        }
        if (Math.Abs(Road.LaneCenter(car.Lane) - _blockerLateral) < RivalLateralClearance)
        {
            if (Math.Abs(position - _blockerProgress) < SpawnSpacing)
            {
                return false;
            }
        }
        double spacing = _finale ? FinaleSpawnSpacing : SpawnSpacing;
        foreach (Traffic.Car other in _cars)
        {
            if (other != car && other.InFlow() && other.OccupiesLane(car.Lane) && Math.Abs(gap - other.Gap) < spacing)
            {
                return false;
            }
        }
        return true;
    }

    internal int AbsorbInBeam(double delta, Vector3 footprint, double radius, Vector3 target, Road road, double progress)
    {
        if (_trafficSuppressed)
        {
            return 0;
        }
        var absorbed = 0;
        foreach (Traffic.Car car in _cars)
        {
            if (radius > 0.0 && car.InFlow())
            {
                var offset = car.Model.GlobalPosition - footprint;
                offset.Y = 0.0f;
                if (offset.LengthSquared() <= radius * radius)
                {
                    car.Swallowed = true;
                    car.Horn.Stop();
                    absorbed += 1;
                }
            }
            if (!car.Swallowed)
            {
                continue;
            }
            car.Model.GlobalPosition = car.Model.GlobalPosition.Lerp(target, (float)(1.0 - Math.Exp(-delta * 4.8)));
            car.Model.Scale *= (float)Math.Exp(-delta * 3.2);
            if (car.Model.Scale.X < 0.14)
            {
                Recycle(car, -1.0, progress);
                car.Model.Transform = road.Sample(progress + car.Gap, car.Lateral);
            }
        }
        return absorbed;
    }

    internal void ClearCorridor(double from, double to, double progress, Road road)
    {
        foreach (Traffic.Car car in _cars)
        {
            if (car.InFlow() && progress + car.Gap >= from && progress + car.Gap <= to)
            {
                Recycle(car, -1.0, progress);
                car.Model.Transform = road.Sample(progress + car.Gap, car.Lateral);
            }
        }
    }
}
