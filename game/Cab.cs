using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class Cab : Node3D
{
    private static readonly PackedScene Bus = GD.Load<PackedScene>("res://new_models/new_march/marshir1.fbx");
    private static readonly PackedScene Door = GD.Load<PackedScene>("res://new_models/gg_marchirutka_dver (2).fbx");
    internal static readonly PackedScene Map = GD.Load<PackedScene>("res://new_models/gg_marchirutka_karta (2).fbx");
    internal static readonly PackedScene Speedometer = GD.Load<PackedScene>("res://new_models/gg_marchirutka_speed (2).fbx");
    private static readonly PackedScene Mirrors = GD.Load<PackedScene>("res://new_models/new_march/marshir_zerkalo.fbx");
    private static readonly PackedScene ManifestPanel = GD.Load<PackedScene>("res://new_models/new_march/marshir_info.fbx");
    private static readonly PackedScene Driver = GD.Load<PackedScene>("res://new_models/derjica_za_rul (2).fbx");
    private static readonly PackedScene DriverHonking = GD.Load<PackedScene>("res://new_models/derjica_za_rul_biiib (2).fbx");

    internal const double ModelScale = 0.9;
    internal const double FrontLength = 3.07;
    internal const double RearLength = 2.37;
    // Collision and scoring use the hull, excluding the mirror housings and glass.
    internal const double HalfWidth = 1.10;
    internal const double DefaultLaneShiftSeconds = 0.68;
    internal const double FinaleLaneShiftSeconds = 0.52;
    private const double MergeBuffer = 1.15;
    private static readonly Vector3 DoorHinge = new Vector3(0.96f, 1.36f, -1.68f);
    internal static readonly Vector3 DoorStep = new Vector3(1.02f, 1.02f, -1.35f);
    internal static readonly Vector3 DoorInside = new Vector3(0.56f, 1.18f, -1.35f);
    private static readonly Vector3 SteeringHintPosition = new Vector3(-0.56f, 1.82f, -2.20f);
    private static readonly Vector3 WindshieldHintPosition = new Vector3(-0.56f, 2.00f, -2.36f);
    private const double BoardingDipSeconds = 0.32;
    internal static readonly double BoardingDipAngle = Mathf.DegToRad(1.9);
    internal const double BoardingDipDrop = 0.025;
    private const double CameraMotionResponse = 8.0;
    private const double ImpactSpringRate = 14.0;
    private const double ImpactImpulse = 26.0;

    [Export(PropertyHint.Range, "0.0,2.0")]
    public double EngineVibration = 1.0;

    private const double MouseSensitivity = 0.0025;
    private static readonly double LookYawLimit = Mathf.DegToRad(110.0);
    internal const double DefaultLookPitch = 0.0;
    private static readonly Vector3 DriverEyePosition = new Vector3(-0.57f, 1.91f, -1.68f);
    private const int SeatRows = 5;
    private const int SeatsPerRow = 4;
    internal const int Capacity = SeatRows * SeatsPerRow;

    private Node3D _head = new();
    internal double LaneShiftSeconds = DefaultLaneShiftSeconds;
    private Node3D _body = new();
    private Node3D _sway = new();
    internal Camera3D _camera = new();
    private List<Passenger> _occupants = [];
    private Node3D _driver;
    private Node3D _driverHonking;
    private CabDisplay _routeDisplay;
    private CabDisplay _speedometer;
    private CabDisplay _manifest;
    internal Marker3D SteeringHint;
    internal Marker3D WindshieldHint;
    internal Marker3D MapHint;
    internal Marker3D SpeedometerHint;
    internal double _laneOffset = 0.0;
    private double _laneStart = 0.0;
    private double _laneTarget = 0.0;
    private double _laneShiftTime = DefaultLaneShiftSeconds;
    private Node3D _door = new();
    private bool _doorOpen = false;
    private double _motionTime = 0.0;
    private double _enginePitch = 0.0;
    private double _boardingDipTime = BoardingDipSeconds;
    private double _shakeTarget = 0.0;
    private double _shakeStrength = 0.0;
    private VisualEffects _cameraEffects = new();
    private double _cameraPreview = -1.0;
    private double _shakeTime = 0.0;
    private double _swayTime = 0.0;
    private double _impactOffset = 0.0;
    private double _impactVelocity = 0.0;
    private bool _hornHeld = false;
    private double _hornReplyRemaining = 0.0;
    internal VehicleLights Headlights = new();

    public override void _Ready()
    {
        _body.Name = "Body";
        AddChild(_body);
        _head.Name = "Head";
        _head.Position = DriverEyePosition * (float)ModelScale;
        _body.AddChild(_head);
        _camera.Name = "DriverView";
        _camera.Fov = 73.0f;
        _camera.Near = 0.035f;
        _camera.Far = 310.0f;
        _camera.Rotation = _camera.Rotation with { X = (float)DefaultLookPitch };
        _sway.Name = "CameraSway";
        _head.AddChild(_sway);
        _sway.AddChild(_camera);
        _camera.MakeCurrent();
    }

    internal void Look(Vector2 motion)
    {
        var scaled = motion * (float)(MouseSensitivity * GameSettings.Instance.LookMultiplier);
        _head.Rotation = _head.Rotation with { Y = (float)(Math.Clamp(_head.Rotation.Y - scaled.X, -LookYawLimit, LookYawLimit)) };
        _camera.Rotation = _camera.Rotation with { X = (float)(Math.Clamp(_camera.Rotation.X - scaled.Y, -1.40, 1.40)) };
    }

    internal void GuideView(double yaw, double pitch, double delta)
    {
        var weight = 1.0 - Math.Exp(-5.0 * delta);
        _head.Rotation = _head.Rotation with { Y = (float)(Mathf.Lerp(_head.Rotation.Y, Math.Clamp(yaw, -LookYawLimit, LookYawLimit), weight)) };
        _camera.Rotation = _camera.Rotation with { X = (float)(Mathf.Lerp(_camera.Rotation.X, pitch, weight)) };
    }

    internal void FocusOnDisplay(bool speedometer, double delta)
    {
        MeshInstance3D face = speedometer ? _speedometer.Surface : _routeDisplay.Surface;
        var target = face.ToGlobal(face.GetAabb().GetCenter());
        var direction = _body.ToLocal(target) - _head.Position;
        GuideView(Math.Atan2(-direction.X, -direction.Z), Math.Atan2(direction.Y, new Vector2(direction.X, direction.Z).Length()), delta);
    }

    private Vector3 DisplayHintPosition(CabDisplay display)
    {
        var face = display.Surface;
        return _body.ToLocal(face.ToGlobal(face.GetAabb().GetCenter())) + Vector3.Up * 0.11f;
    }

    private Marker3D AddHintMarker(string markerName, Vector3 localPosition)
    {
        var marker = new Marker3D();
        marker.Name = markerName;
        marker.Position = localPosition;
        _body.AddChild(marker);
        return marker;
    }

    internal void Impact(double strength)
    {
        var impulse = Math.Clamp(strength, 0.0, 1.0) * ImpactImpulse;
        _impactVelocity = Math.Min(_impactVelocity + impulse, ImpactImpulse);
    }

    internal void ApplyCameraEffects(VisualEffects effects, double previewSpeed)
    {
        _cameraEffects = effects;
        _cameraPreview = previewSpeed;
    }

    internal double NextLateral(int lane, bool parked, double delta)
    {
        double targetX = parked ? Road.ParkingX : Road.LaneCenter(lane);
        double elapsed = targetX == _laneTarget ? _laneShiftTime : 0.0;
        double start = targetX == _laneTarget ? _laneStart : _laneOffset;
        return Mathf.Lerp(start, targetX, Mathf.SmoothStep(0.0, LaneShiftSeconds, elapsed + delta));
    }

    internal void Place(Transform3D frame, int lane, bool parked, double delta)
    {
        double targetX = parked ? Road.ParkingX : Road.LaneCenter(lane);
        if (targetX != _laneTarget)
        {
            _laneStart = _laneOffset;
            _laneShiftTime = 0.0;
            _laneTarget = targetX;
        }
        _laneOffset = NextLateral(lane, parked, delta);
        _laneShiftTime = Math.Min(LaneShiftSeconds, _laneShiftTime + delta);
        Transform = frame.TranslatedLocal(new Vector3((float)_laneOffset, 0, 0));
    }

    internal static bool HasMergeClearance(double gap, double projectedGap, double obstacleHalfLength)
    {
        var frontClearance = FrontLength + obstacleHalfLength + MergeBuffer;
        var rearClearance = RearLength + obstacleHalfLength + MergeBuffer;
        return Math.Min(gap, projectedGap) >= frontClearance || Math.Max(gap, projectedGap) <= -rearClearance;
    }

    internal void UpdatePitch(double acceleration, double delta)
    {
        var target = Mathf.DegToRad(Math.Clamp(acceleration * 0.49, -4.5, 1.5));
        _enginePitch = Mathf.Lerp(_enginePitch, target, 1.0 - Math.Exp(-8.0 * delta));
    }

    internal void SetServiceDoor(bool active)
    {
        _doorOpen = active;
    }

    internal void BoardPassenger(int seatIndex, int variant)
    {
        var occupant = _occupants[seatIndex];
        occupant.SetVariant(variant);
        occupant.Show();
        _boardingDipTime = 0.0;
    }

    internal static double BoardingDip(double phase)
    {
        return Mathf.SmoothStep(0.0, 0.28, phase) * (1.0 - Mathf.SmoothStep(0.28, 1.0, phase));
    }

    internal void DisembarkPassenger()
    {
        Passenger occupant = _occupants.PopFront();
        occupant.Hide();
        _occupants.Add(occupant);
    }

    internal List<int> PassengerVariants(int count)
    {
        var variants = new List<int>();
        for (int index = 0; index < count; index++)
        {
            variants.Add(_occupants[index].Variant);
        }
        return variants;
    }

    internal void SetHornPose(bool active)
    {
        _hornHeld = active;
        UpdateDriverPose();
    }

    internal void PlayHornReply(double duration)
    {
        _hornReplyRemaining = duration;
        UpdateDriverPose();
    }

    public override void _Process(double delta)
    {
        _motionTime += delta;
        _shakeStrength = Mathf.Lerp(_shakeStrength, _shakeTarget, 1.0 - Math.Exp(-CameraMotionResponse * delta));
        var vibration = Mathf.Lerp(0.28, 1.0, _shakeStrength) * EngineVibration;
        _boardingDipTime = Math.Min(BoardingDipSeconds, _boardingDipTime + delta);
        var dip = BoardingDip(_boardingDipTime / BoardingDipSeconds);
        _body.Position = _body.Position with { Y = (float)(Math.Sin(_motionTime * 39.0) * 0.0035 * vibration - BoardingDipDrop * dip) };
        _body.Rotation = _body.Rotation with { X = (float)(_enginePitch + Math.Sin(_motionTime * 35.0) * 0.0015 * vibration) };
        _body.Rotation = _body.Rotation with { Z = (float)(Math.Cos(_motionTime * 31.0) * 0.0018 * vibration - BoardingDipAngle * dip) };
        double speedMotion = _cameraPreview >= 0.0 ? _cameraPreview : _shakeStrength;
        _swayTime += delta * _cameraEffects.SwayFrequency;
        _shakeTime += delta * _cameraEffects.ShakeFrequency;
        var swayAmount = Mathf.Lerp(_cameraEffects.IdleSway, 1.0, speedMotion) * _cameraEffects.CameraSway;
        _sway.Position = _sway.Position with { X = (float)(Math.Sin(_swayTime * 1.85) * 0.012 * swayAmount) };
        _sway.Position = _sway.Position with { Y = (float)(Math.Cos(_swayTime * 2.45) * 0.008 * swayAmount) };
        _sway.Rotation = _sway.Rotation with { Z = (float)(Math.Sin(_swayTime * 1.85 + 0.7) * 0.007 * swayAmount) };
        var shake = speedMotion * _cameraEffects.CameraShake;
        // Integrate the critically damped spring at the render frame rate.
        var spring = _impactVelocity + _impactOffset * ImpactSpringRate;
        var decay = Math.Exp(-ImpactSpringRate * delta);
        _impactOffset = (_impactOffset + spring * delta) * decay;
        _impactVelocity = (_impactVelocity - spring * ImpactSpringRate * delta) * decay;
        var kick = _impactOffset * _cameraEffects.ImpactShake;
        _camera.HOffset = (float)(Math.Sin(_shakeTime * 25.0) * 0.008 * shake + kick * 0.027);
        _camera.VOffset = (float)((Math.Sin(_shakeTime * 34.0) + 0.3 * Math.Cos(_shakeTime * 47.0)) * 0.010 * shake + kick * 0.032);
        _camera.Rotation = _camera.Rotation with { Z = (float)(Math.Sin(_shakeTime * 22.0) * 0.003 * shake + kick * 0.019) };
        _door.Rotation = _door.Rotation with { Y = (float)(Mathf.MoveToward(_door.Rotation.Y, _doorOpen ? 1.58 : 0.0, delta * 8.0)) };
        if (_hornReplyRemaining > 0.0)
        {
            _hornReplyRemaining = Math.Max(0.0, _hornReplyRemaining - delta);
            if (_hornReplyRemaining == 0.0)
            {
                UpdateDriverPose();
            }
        }
    }

    private void UpdateDriverPose()
    {
        var honking = _hornHeld || _hornReplyRemaining > 0.0;
        _driver.Visible = !honking;
        _driverHonking.Visible = honking;
    }

    internal void ConfigureRoute(List<string> stopNames, List<float> stopDistances, double finishDistance, Func<double, Transform3D> roadSample)
    {
        _routeDisplay.ConfigureRoute(stopNames, stopDistances, finishDistance, roadSample);
    }

    internal void PowerDisplay(bool speedometer)
    {
        CabDisplay display = speedometer ? _speedometer : _routeDisplay;
        display.PowerOn();
    }

    internal void UpdateDisplays(double speed, double progress, int stopIndex, string status, bool departing, bool stopWarning, bool warningLit)
    {
        _shakeTarget = Mathf.SmoothStep(0.0, 24.0, speed);
        _speedometer.UpdateSpeed(speed);
        _routeDisplay.UpdatePosition(progress, stopIndex, status, departing, stopWarning, warningLit);
    }

    internal void UpdateManifest(int score, int passengers)
    {
        _manifest.UpdateManifest(score, passengers, Capacity);
    }

    internal IEnumerable PrepareInterior()
    {
        // All cabin pieces share the same origin in the source files.
        var assembly = new Node3D();
        assembly.Name = "ImportedCab";
        _body.AddChild(assembly);
        assembly.Rotation = assembly.Rotation with { Y = (float)(ModelParts.ForwardRotation) };
        assembly.Scale = Vector3.One * (float)ModelScale;
        var bodyMesh = CabinMesh(Mount(assembly, Bus));
        List<Color> palette = [
            new Color("343d40"),
            new Color("d4a669"),
            new Color("a6917a"),
            new Color("596865"),
            new Color("635052"),
        ];
        for (int index = 0; index < bodyMesh.Mesh.GetSurfaceCount(); index++)
        {
            ModelParts.Paint(bodyMesh, index, palette[index % palette.Count]);
            yield return null;
        }
        _body.AddChild(Headlights);
        var bounds = _body.GlobalTransform.AffineInverse() * bodyMesh.GlobalTransform * bodyMesh.GetAabb();
        Headlights.Setup(bounds);
        _door.Name = "ServiceDoor";
        _door.Position = DoorHinge;
        _body.AddChild(_door);
        var doorModel = Mount(_door, Door);
        doorModel.Position = -DoorHinge;
        doorModel.Rotation = doorModel.Rotation with { Y = (float)(ModelParts.ForwardRotation) };
        doorModel.Scale = Vector3.One * (float)ModelScale;
        CabinMesh(doorModel);
        yield return null;
        _driver = Mount(assembly, Driver);
        _driverHonking = Mount(assembly, DriverHonking);
        foreach (Node3D driver in new Node3D[] { _driver, _driverHonking })
        {
            ModelParts.Paint(CabinMesh(driver), 0, new Color("697f6d"));
        }
        SetHornPose(false);
        _routeDisplay = new CabDisplay();
        _routeDisplay.Bind(Mount(assembly, Map), CabDisplay.Kind.Route);
        _speedometer = new CabDisplay();
        _speedometer.Bind(Mount(assembly, Speedometer), CabDisplay.Kind.Speedometer);
        _manifest = new CabDisplay();
        _manifest.Bind(Mount(assembly, ManifestPanel), CabDisplay.Kind.Manifest);
        _manifest.PowerOn();
        SteeringHint = AddHintMarker("SteeringHint", SteeringHintPosition * (float)ModelScale);
        WindshieldHint = AddHintMarker("WindshieldHint", WindshieldHintPosition * (float)ModelScale);
        MapHint = AddHintMarker("MapHint", DisplayHintPosition(_routeDisplay));
        SpeedometerHint = AddHintMarker("SpeedometerHint", DisplayHintPosition(_speedometer));
        BuildPassengers();
        yield return null;
        var mirrors = new CabMirrors();
        mirrors.Name = "RearviewCameras";
        AddChild(mirrors);
        mirrors.Bind(_body, Mount(assembly, Mirrors));
    }

    private Node3D Mount(Node3D parent, PackedScene source)
    {
        var part = source.Instantiate() as Node3D;
        parent.AddChild(part);
        return part;
    }

    private MeshInstance3D CabinMesh(Node3D part)
    {
        var mesh = part.FindChildren("*", "MeshInstance3D", true, false)[0] as MeshInstance3D;
        mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return mesh;
    }

    private void BuildPassengers()
    {
        List<double> seatX = [-0.82, -0.48, 0.48, 0.82];
        for (int row = 0; row < SeatRows; row++)
        {
            for (int column = 0; column < SeatsPerRow; column++)
            {
                var occupant = new Passenger();
                occupant.Name = $"Seat{_occupants.Count}";
                occupant.Position = new Vector3((float)seatX[column], 0.86f, (float)(-0.72 + row * 0.61));
                occupant.Height = 1.10;
                occupant.MaxWidth = 0.32;
                occupant.RenderLayers = CabMirrors.CabLayer;
                _body.AddChild(occupant);
                occupant.Hide();
                _occupants.Add(occupant);
            }
        }
    }
}
