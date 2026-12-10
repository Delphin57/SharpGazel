using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class Rival : Node3D
{
    [Signal]
    public delegate void QueueCollectedEventHandler(int stopIndex, int boarded, int exited);

    private static readonly PackedScene Minibus = GD.Load<PackedScene>("res://new_models/marchirutka_protivnik (2).fbx");
    private static readonly AudioStreamOggVorbis IdleSound = GD.Load<AudioStreamOggVorbis>("res://audio/new/dvigotel_protivnika_stoit.ogg");
    private static readonly AudioStreamOggVorbis DrivingSound = GD.Load<AudioStreamOggVorbis>("res://audio/new/dvig_final_.ogg");
    private static readonly AudioStreamOggVorbis RevSound = GD.Load<AudioStreamOggVorbis>("res://audio/new/gaz_protivnik.ogg");
    private static readonly AudioStreamOggVorbis PassSound = GD.Load<AudioStreamOggVorbis>("res://audio/new/zvuk_pronosa.ogg");
    private const double RevGain = 0.40;
    private const double FinaleRevGain = RevGain / 2.0;
    private const double DrivingGain = 0.25;
    private const double FinaleDrivingGain = 0.50;

    internal const int Lane = 2;
    internal const double CruiseSpeed = 20.0;
    internal const double DefaultAcceleration = 4.0;
    internal const double Braking = 4.8;
    private const double PlatformSeconds = 3.8;
    private const double LaneDriftSpeed = 5.4;

    private sealed class FadeSurface
    {
        internal MeshInstance3D Mesh;
        internal int Index;
        internal Material Original;
        internal StandardMaterial3D Faded;
    }

    [Export(PropertyHint.Range, "0.0,2.0")]
    public double EngineVibration = 1.0;

    internal double Progress = -19.0;
    internal int Checkpoint = 0;
    internal bool AtPlatform = false;
    internal int Score = 0;
    internal int Passengers = 0;
    internal double Time = -1.0;
    internal int TravelLane = Lane;
    internal double Lateral = Road.LaneCenter(Lane);
    internal double CruiseTarget = CruiseSpeed;
    internal double Acceleration = DefaultAcceleration;
    internal double TrafficLimit = double.PositiveInfinity;
    internal double HalfLength = 0.0;
    internal double HalfWidth = 0.0;
    internal double DriftYaw = 0.0;
    private bool InFinale = false;

    private double _speed = 0.0;
    private AudioStreamPlayer3D _horn;
    private AudioStreamPlayer3D _passingSound;
    private AudioStreamPlayer3D _idleSound;
    private AudioStreamPlayer3D _drivingSound;
    private AudioStreamPlayer3D _revSound;
    private double _idleGain = 0.0;
    private double _drivingMix = 0.0;
    private double _revGain = 0.0;
    private double _revSampleGain = RevGain;
    private Node3D _model;
    private RivalRockets _rockets;
    private WheelRig _wheels = new();
    private double _wheelProgress = -19.0;
    private double _motionTime = 0.0;
    private double _revStrength = 0.0;
    private double _platformLeft = 0.0;
    private int _platformBoarded = 0;
    private List<Rival.FadeSurface> _fadeSurfaces = [];
    private bool _fading = false;

    public override void _Ready()
    {
        var model = ModelParts.VehicleModel(this, Minibus, 0.83);
        _model = model;
        model.Name = "Minibus";
        foreach (Node child in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = child as MeshInstance3D;
            var hull = mesh.GetAabb().GetLongestAxisSize() > 0.04;
            ModelParts.Paint(mesh, 0, hull ? new Color("945abb") : new Color("292b30"));
        }
        var bounds = ModelParts.ModelBounds(model);
        HalfLength = bounds.Size.Z * 0.5 - 0.10;
        HalfWidth = bounds.Size.X * 0.5 - 0.08;
        _wheels.Bind(model);
        _horn = AudioEvents.SpatialHorn(this, 0.84, 3.0, AudioEvents.RivalHorn);
        _passingSound = EngineSound("PassingEngine", PassSound, 1.0, 55.0);
        _idleSound = EngineSound("IdleEngine", IdleSound, -80.0, 39.0);
        _drivingSound = EngineSound("DrivingEngine", DrivingSound, -80.0, 55.0);
        _revSound = EngineSound("RevEngine", RevSound, -80.0, 55.0);
        Position = Position with { X = (float)(Road.LaneCenter(Lane)) };
        Position = Position with { Z = (float)(-Progress) };
    }

    internal AudioStreamPlayer3D EngineSound(string playerName, AudioStream sample, double volumeDb, double reach)
    {
        var player = new AudioStreamPlayer3D();
        player.Name = playerName;
        player.Stream = sample;
        player.UnitSize = 16.0f;
        player.MaxDistance = (float)reach;
        player.VolumeDb = (float)volumeDb;
        AudioEvents.AddEffectPlayer(this, player);
        return player;
    }

    public override void _Process(double delta)
    {
        MixEngine(delta);
        _motionTime += delta;
        _revStrength = Mathf.MoveToward(_revStrength, 0.0, delta * 2.0);
        double moving = Visible && !AtPlatform ? Mathf.SmoothStep(2.0, 13.0, _speed) : 0.0;
        var dip = 0.0;
        if (AtPlatform && _platformBoarded > 0)
        {
            var phase = Math.Max(0.0, 1.0 - _platformLeft / PlatformSeconds) * _platformBoarded;
            dip = Cab.BoardingDip(Mathf.PosMod(phase, 1.0));
        }
        _model.Position = _model.Position with { X = (float)((Math.Sin(_motionTime * 4.7) + 0.4 * Math.Sin(_motionTime * 7.3)) * moving * 0.13) };
        _model.Position = _model.Position with { Y = (float)(Math.Sin(_motionTime * 41.0) * (Mathf.Lerp(0.002, 0.008, moving) + 0.021 * _revStrength) * EngineVibration - Cab.BoardingDipDrop * dip) };
        _model.Rotation = _model.Rotation with { X = (float)(Math.Sin(_motionTime * 37.0) * (Mathf.Lerp(0.001, 0.003, moving) + 0.013 * _revStrength) * EngineVibration) };
        _model.Rotation = _model.Rotation with { Y = (float)(Math.Cos(_motionTime * 4.7) * moving * 0.027) };
        _model.Rotation = _model.Rotation with { Z = (float)(Math.Sin(_motionTime * 32.0) * Mathf.Lerp(0.001, 0.003, moving) * EngineVibration - Cab.BoardingDipAngle * dip) };
    }

    private void MixEngine(double delta)
    {
        if (!AudioEvents.EffectsEnabled())
        {
            return;
        }
        var audible = IsVisibleInTree() && !_fading;
        var stopped = audible && _speed < 0.45;
        var revving = stopped && _revSound.Playing;
        _revGain = Mathf.MoveToward(_revGain, revving ? 1.0 : 0.0, delta * 4.0);
        _revSound.VolumeDb = (float)Mathf.LinearToDb(Math.Max(0.0001, _revGain * _revSampleGain));
        if (_revSound.Playing && !revving && _revGain == 0.0)
        {
            _revSound.Stop();
        }
        var idle = stopped && !revving;
        if (idle && !_idleSound.Playing)
        {
            _idleSound.Play();
        }
        _idleGain = Mathf.MoveToward(_idleGain, idle ? 1.1 : 0.0, delta * 4.0);
        _idleSound.VolumeDb = (float)Mathf.LinearToDb(Math.Max(0.0001, _idleGain));
        if (!idle && _idleGain == 0.0)
        {
            _idleSound.Stop();
        }
        var driving = audible && !stopped;
        if (driving && !_drivingSound.Playing)
        {
            _drivingSound.Play();
        }
        double drivingTarget = driving ? Mathf.SmoothStep(0.45, 3.5, _speed) : 0.0;
        _drivingMix = Mathf.MoveToward(_drivingMix, drivingTarget, delta * 4.0);
        double drivingGain = InFinale ? FinaleDrivingGain : DrivingGain;
        _drivingSound.VolumeDb = (float)Mathf.LinearToDb(Math.Max(0.0001, _drivingMix * drivingGain));
        if (_drivingSound.Playing && !driving && _drivingMix == 0.0)
        {
            _drivingSound.Stop();
        }
    }

    internal void Rev(double intensity)
    {
        _revStrength = intensity;
    }

    internal void PlayRev(bool finaleSignal = false)
    {
        _revSampleGain = finaleSignal ? FinaleRevGain : RevGain;
        if (AudioEvents.EffectsEnabled() && !_revSound.Playing)
        {
            _revSound.Play();
            Rev(0.9);
        }
    }

    internal void Launch(double speed)
    {
        _speed = speed;
        _revStrength = 0.0;
    }

    internal void StartFinale()
    {
        InFinale = true;
        PrepareRockets();
    }

    internal void PrepareRockets()
    {
        if (_rockets == null)
        {
            _rockets = new RivalRockets();
            _rockets.Name = "RocketEngines";
            _model.AddChild(_rockets);
        }
    }

    internal void WarmRockets(EventWarmup warmup)
    {
        _rockets?.Warmup(warmup);
    }

    internal void DeployRockets()
    {
        _rockets.Deploy();
    }

    internal void StopRocketExhaust()
    {
        _rockets.StopExhaust();
    }

    internal double CurrentSpeed()
    {
        return _speed;
    }

    internal void Honk()
    {
        AudioEvents.PlayEffect(_horn);
    }

    internal void PlayPass()
    {
        AudioEvents.PlayEffect(_passingSound);
    }

    internal void SetVisualAlpha(double alpha)
    {
        Visible = alpha > 0.0;
        if (alpha >= 1.0)
        {
            if (_fading)
            {
                foreach (Rival.FadeSurface surface in _fadeSurfaces)
                {
                    surface.Mesh.SetSurfaceOverrideMaterial(surface.Index, surface.Original);
                }
            }
            _fading = false;
            return;
        }
        if (_fadeSurfaces.Count == 0)
        {
            foreach (Node node in _model.FindChildren("*", "MeshInstance3D", true, false))
            {
                var mesh = node as MeshInstance3D;
                for (int index = 0; index < mesh.Mesh.GetSurfaceCount(); index++)
                {
                    var source = mesh.GetActiveMaterial(index) as StandardMaterial3D;
                    if (source == null)
                    {
                        continue;
                    }
                    var surface = new Rival.FadeSurface();
                    surface.Mesh = mesh;
                    surface.Index = index;
                    surface.Original = mesh.GetSurfaceOverrideMaterial(index);
                    surface.Faded = source.Duplicate() as StandardMaterial3D;
                    surface.Faded.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                    _fadeSurfaces.Add(surface);
                }
            }
        }
        foreach (Rival.FadeSurface surface in _fadeSurfaces)
        {
            surface.Faded.AlbedoColor = surface.Faded.AlbedoColor with { A = (float)alpha };
            if (!_fading)
            {
                surface.Mesh.SetSurfaceOverrideMaterial(surface.Index, surface.Faded);
            }
        }
        _fading = true;
    }

    internal void SkipPlatform(bool sound = true)
    {
        if (sound)
        {
            Honk();
        }
        Checkpoint += 1;
    }

    internal void Advance(double delta, double clock, List<float> stops, BusStop platform, double finishDistance, int pointsPerPassenger)
    {
        if (Time >= 0.0)
        {
            // Roll out from under the finish marker after the recorded crossing.
            Progress = Math.Min(Progress + CruiseSpeed * delta, Math.Min(finishDistance + 120.0, Math.Max(Progress, TrafficLimit)));
        }
        else if (AtPlatform)
        {
            _platformLeft -= delta;
            if (_platformLeft <= 0.0)
            {
                AtPlatform = false;
                Checkpoint += 1;
                TravelLane = Road.BusLane;
            }
        }
        else
        {
            var wantsPlatform = platform != null;
            double stoppingPoint = wantsPlatform ? stops[Checkpoint] : double.PositiveInfinity;
            Roll(delta, stoppingPoint);
            if (Checkpoint < stops.Count && Progress >= stops[Checkpoint])
            {
                if (wantsPlatform && Math.Abs(Lateral - Road.ParkingX) <= 0.34)
                {
                    CollectAt(stops[Checkpoint], pointsPerPassenger, platform.WaitingCount());
                }
                else if (!wantsPlatform)
                {
                    SkipPlatform();
                }
            }
            if (Progress >= finishDistance)
            {
                Time = clock;
            }
        }
    }

    internal void CollectAt(double distance, int pointsPerPassenger, int waiting)
    {
        Progress = distance;
        AtPlatform = true;
        _platformLeft = PlatformSeconds;
        TravelLane = Road.BusLane;
        _speed = 0.0;
        var exits = BusStop.RollExitCount(Passengers);
        _platformBoarded = waiting;
        Score += exits * pointsPerPassenger + _platformBoarded * BusStop.BoardingPoints;
        Passengers += _platformBoarded - exits;
        EmitSignal(SignalName.QueueCollected, Checkpoint, _platformBoarded, exits);
    }

    internal void WaitForUnloading(double seconds)
    {
        _platformLeft += seconds;
    }

    internal void ApproachSignal(double delta, double distance, int nextLane)
    {
        TravelLane = nextLane;
        Roll(delta, distance);
    }

    internal void Roll(double delta, double stoppingPoint)
    {
        var previousSpeed = _speed;
        _speed = Mathf.MoveToward(_speed, CruiseTarget, Acceleration * delta);
        if (stoppingPoint != double.PositiveInfinity)
        {
            var gap = stoppingPoint - Progress;
            if (gap <= 0.0)
            {
                _speed = 0.0;
                return;
            }
            var projectedStep = (previousSpeed + _speed) * 0.5 * delta;
            var approachSpeed = Math.Sqrt(2.0 * Braking * Math.Max(0.0, gap - projectedStep));
            _speed = Math.Min(_speed, Math.Max(approachSpeed, previousSpeed - Braking * delta));
        }
        var nextProgress = Progress + (previousSpeed + _speed) * 0.5 * delta;
        if (nextProgress > TrafficLimit && TrafficLimit < stoppingPoint)
        {
            var clearStep = Math.Max(0.0, TrafficLimit - Progress);
            Progress += clearStep;
            _speed = Math.Min(_speed, clearStep / delta);
        }
        else if (nextProgress >= stoppingPoint - 0.025)
        {
            Progress = stoppingPoint;
            _speed = 0.0;
        }
        else
        {
            Progress = nextProgress;
        }
    }

    internal double NextLateral(double delta)
    {
        double targetX = AtPlatform ? Road.ParkingX : LaneTarget(TravelLane);
        return Mathf.MoveToward(Lateral, targetX, LaneDriftSpeed * delta);
    }

    internal static double LaneTarget(int lane)
    {
        return Road.LaneCenter(lane);
    }

    internal void PlaceOnRoad(Road road, double delta)
    {
        DriftYaw = 0.0;
        Lateral = NextLateral(delta);
        Transform = road.Sample(Progress, Lateral);
        RollWheels();
    }

    internal Vector2 DriftPosition(double anchor, double fraction)
    {
        var merge = Mathf.SmoothStep(0.18, 0.83, fraction);
        var distance = anchor + Mathf.Lerp(-1.5, 28.0, Mathf.SmoothStep(0.23, 1.0, fraction));
        return new Vector2((float)Mathf.Lerp(-76.0, Road.LaneCenter(0), merge), (float)distance);
    }

    internal double DriftAngle(double fraction)
    {
        var merge = Mathf.SmoothStep(0.18, 0.83, fraction);
        return Mathf.Lerp(-Math.PI * 0.5, 0.0, merge) + 0.45 * Math.Sin(Math.PI * Mathf.SmoothStep(0.53, 1.0, fraction));
    }

    internal void PlaceDrift(Road road, Vector2 offset, double yaw)
    {
        _speed = CruiseSpeed;
        Lateral = offset.X;
        Progress = offset.Y;
        DriftYaw = yaw;
        Transform = road.Sample(Progress, Lateral).RotatedLocal(Vector3.Up, (float)yaw);
        RollWheels();
    }

    private void RollWheels()
    {
        var distance = Progress - _wheelProgress;
        if (Math.Abs(distance) < 4.0)
        {
            _wheels.Roll(distance);
        }
        _wheelProgress = Progress;
    }
}
