using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class BusStop : Node3D
{
    private static readonly PackedScene Platform = GD.Load<PackedScene>("res://new_models/ostanovka_wip (2).fbx");
    private static readonly Font Streetfont = GD.Load<Font>("res://fonts/vcrosdmonorus_vhsicons.ttf");

    private const int MinQueueSize = 5;
    private const int MaxQueueSize = 15;
    private const int IntroMaxQueueSize = 10;
    private const double MinExitShare = 0.80;
    internal const int BoardingPoints = 1;
    internal const double WalkTimeScale = 3.0;
    private const double HornBoostSeconds = 1.0;
    private const double HornBoostRate = 5.0;
    internal const double DriverOffsetZ = -1.15;
    internal static readonly double PlatformX = Road.CurbX + 0.54;
    private static readonly Vector3 CabOffset = new Vector3((float)(Road.ParkingX - PlatformX), 0, (float)-DriverOffsetZ);
    internal const double SidewalkY = 0.10;
    private static readonly Vector3 DoorStep = CabOffset + Cab.DoorStep - Vector3.Up * 0.58f;
    private static readonly Vector3 DoorInside = CabOffset + Cab.DoorInside - Vector3.Up * 0.58f;
    private const double ShelterPassX = -0.15;
    private static readonly Vector3 DoorApproach = new Vector3((float)ShelterPassX, (float)SidewalkY, DoorStep.Z);

    internal bool QueueTakenByRival = false;

    private Label3D _stopName;
    private List<Passenger> _boarding = [];
    private List<Passenger> _leaving = [];
    private int _queueHead = 0;
    internal int _exitTotal = 0;
    private int _boardTotal = 0;
    private bool _boardFromFront = false;
    private double _hornBoostLeft = 0.0;

    public override void _Ready()
    {
        Position = Position with { X = (float)PlatformX };
        BuildPlatform();
        Hide();
    }

    internal void PlacePlatform(string stopName, double distance, bool tutorial = false)
    {
        _stopName.Text = stopName;
        Position = Position with { Z = (float)(DriverOffsetZ - distance) };
        if (_boarding.Count == 0)
        {
            var count = GD.RandRange(MinQueueSize, tutorial ? IntroMaxQueueSize : MaxQueueSize);
            BuildPassengers(count);
        }
        PrepareService(new List<int>(), 0, tutorial);
        Show();
    }

    internal static int RollExitCount(int onBoard)
    {
        return GD.RandRange(Mathf.CeilToInt(onBoard * MinExitShare), onBoard);
    }

    internal int WaitingCount()
    {
        return _boarding.Count - _queueHead;
    }

    internal void PrepareService(List<int> exitingModels, int boardTotal, bool boardFromFront = false)
    {
        _hornBoostLeft = 0.0;
        _exitTotal = exitingModels.Count;
        _boardTotal = boardTotal;
        _boardFromFront = boardFromFront;
        for (int index = 0; index < _exitTotal; index++)
        {
            if (index == _leaving.Count)
            {
                var leaving = new Passenger();
                leaving.Name = $"LeavingPassenger{index}";
                AddChild(leaving);
                _leaving.Add(leaving);
            }
            _leaving[index].SetVariant(exitingModels[index]);
        }
        ShowExchange(0, 0, 0.0, 0.0);
    }

    internal void BoostService()
    {
        _hornBoostLeft = HornBoostSeconds;
    }

    internal double ServiceTime(double delta)
    {
        var boostedSeconds = Math.Min(_hornBoostLeft, delta);
        _hornBoostLeft -= boostedSeconds;
        return (delta + (HornBoostRate - 1.0) * boostedSeconds) / WalkTimeScale;
    }

    internal void CollectForRival(int boarded, int exiting = 0, double unloadSeconds = 0.0)
    {
        QueueTakenByRival = true;
        _queueHead += boarded;
        var models = new List<int>();
        for (int index = 0; index < exiting; index++)
        {
            models.Add(index % Passenger.Models.Count);
        }
        PrepareService(models, 0);
        if (exiting > 0)
        {
            CreateTween().TweenMethod(Callable.From<double>(ShowRivalExits), 0.0, exiting, unloadSeconds);
        }
    }

    private void ShowRivalExits(double progress)
    {
        var exited = Mathf.FloorToInt(progress);
        ShowExchange(exited, 0, progress - exited, 0.0);
    }

    internal int BoardingVariant(int index)
    {
        return _boarding[_queueHead + index].Variant;
    }

    internal void FinishService(int exited, int boarded)
    {
        _queueHead += boarded;
        _exitTotal = exited;
        _boardTotal = 0;
        ShowExchange(exited, 0, 0.0, 0.0);
    }

    internal void ShowExchange(int exited, int boarded, double exitProgress, double boardProgress)
    {
        for (int index = 0; index < _leaving.Count; index++)
        {
            var passenger = _leaving[index];
            passenger.Visible = index < _exitTotal && (index < exited || index == exited && exitProgress > 0.0);
            if (!passenger.Visible)
            {
                continue;
            }
            var exitDestination = new Vector3((float)(0.60 + index % 2 * 0.65), (float)SidewalkY, (float)(-3.50 - index * 0.64));
            Walk(passenger, exitDestination, index == exited ? exitProgress : 1.0, true);
        }
        var firstWaiting = _queueHead + boarded;
        var boarding = boarded < _boardTotal;
        for (int index = 0; index < _boarding.Count; index++)
        {
            var arriving = _boarding[index];
            arriving.Visible = index >= firstWaiting;
            if (!arriving.Visible)
            {
                continue;
            }
            var lineIndex = index - firstWaiting;
            var placeInLine = QueuePoint(lineIndex);
            if (boarding && lineIndex > 0)
            {
                placeInLine = placeInLine.Lerp(QueuePoint(lineIndex - 1), (float)Mathf.SmoothStep(0.45, 1.0, boardProgress));
            }
            Walk(arriving, placeInLine, boarding && lineIndex == 0 ? boardProgress : 0.0, false);
        }
    }

    private Vector3 QueuePoint(int index)
    {
        double z = _boardFromFront ? -3.50 - index * 0.72 : 2.40 + index * 0.72;
        return new Vector3((float)(0.42 + index % 2 * 0.43), (float)SidewalkY, (float)z);
    }

    internal void Walk(Passenger person, Vector3 sidewalk, double progress, bool leaving)
    {
        progress = Math.Clamp(progress, 0.0, 1.0);
        double fraction = leaving ? 1.0 - progress : progress;
        var from = BoardPath(sidewalk, Math.Max(0.0, fraction - 0.035));
        var to = BoardPath(sidewalk, Math.Min(1.0, fraction + 0.035));
        Vector3 direction = leaving ? from - to : to - from;
        var motion = Mathf.SmoothStep(0.0, 0.10, progress) * (1.0 - Mathf.SmoothStep(0.86, 1.0, progress));
        person.Pose(BoardPath(sidewalk, fraction), direction, 2.45 * progress + 0.21 * person.Variant, motion);
    }

    internal Vector3 BoardPath(Vector3 from, double fraction)
    {
        var curbEntry = new Vector3((float)ShelterPassX, (float)SidewalkY, from.Z);
        if (fraction < 0.16)
        {
            return from.Lerp(curbEntry, (float)Mathf.SmoothStep(0.0, 0.16, fraction));
        }
        if (fraction < 0.58)
        {
            return curbEntry.Lerp(DoorApproach, (float)Mathf.SmoothStep(0.16, 0.58, fraction));
        }
        if (fraction < 0.81)
        {
            return DoorApproach.Lerp(DoorStep, (float)Mathf.SmoothStep(0.58, 0.81, fraction));
        }
        return DoorStep.Lerp(DoorInside, (float)Mathf.SmoothStep(0.81, 1.0, fraction));
    }

    private void BuildPlatform()
    {
        var yellow = Blocks.Material(new Color("dfb45e"));
        Blocks.Box(this, "StopMarking", new Vector3(0.18f, 0.015f, 8.6f), new Vector3(-1.18f, 0.02f, 0), yellow);
        var shelter = ModelParts.VehicleModel(this, Platform, 1.0);
        shelter.Name = "Shelter";
        shelter.Position = new Vector3(1.39f, 0.1f, -0.62f);
        foreach (Node child in shelter.FindChildren("*", "MeshInstance3D", true, false))
        {
            ModelParts.Paint(child as MeshInstance3D, 0, new Color("507b70"));
        }
        _stopName = StreetLabel("", new Vector3(0.19f, 2.41f, -0.62f), 0.008);
    }

    internal Label3D StreetLabel(string textValue, Vector3 center, double pixelScale)
    {
        var signText = new Label3D();
        signText.Font = Streetfont;
        signText.Text = textValue;
        signText.FontSize = 28;
        signText.PixelSize = (float)pixelScale;
        signText.OutlineSize = 5;
        signText.Modulate = new Color("59ff66");
        signText.OutlineModulate = new Color("233e40");
        signText.Position = center;
        signText.Rotation = signText.Rotation with { Y = (float)(-Math.PI * 0.5) };
        AddChild(signText);
        return signText;
    }

    private void BuildPassengers(int count)
    {
        for (int index = 0; index < count; index++)
        {
            var waiting = new Passenger();
            waiting.Name = $"BoardingPassenger{index}";
            AddChild(waiting);
            waiting.SetVariant(index % Passenger.Models.Count);
            _boarding.Add(waiting);
        }
    }
}
