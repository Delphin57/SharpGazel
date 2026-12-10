using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class Route : Node3D
{
    public enum Phase
    {
        Intro,
        Driving,
        Stopped,
        Finished,
    }

    private const double FinishRunout = 80.0;
    private const double FinishFadeSeconds = 0.9;
    private const double StopSeconds = 10.0 * BusStop.WalkTimeScale;
    private const double DeparturePromptSeconds = 2.0;
    private const double LaneHintSeconds = 7.0;
    private const double TrafficHintSeconds = 5.0;
    private const double MaxSpeed = 20.5;
    private const double ThrottleRate = 5.2;
    private const double OrbAcceleration = 8.6;
    private const double FinaleFastGear = 90.0 / 3.6;
    private const double FinaleFastAcceleration = 1.15;
    private const double CoastRate = 1.4;
    private const double BrakeRate = 9.0;
    private const double ApproachBrake = 5.5;
    private const double ImpactCooldown = 0.26;
    private const int TrafficPenalty = 2;
    private const double DepartureRamp = 1.3;
    private const double RivalContactMargin = 0.05;
    private const double ExitStep = 0.9;
    private const double RivalExitSeconds = 0.55;
    private const double BoardStep = 0.62;
    private const double SignalLaneLockDistance = 16.0;
    private const double SignalHonkReply = 0.62;
    private const double SignalWaitSeconds = 5.0;
    private const double SignalYellowAt = SignalWaitSeconds - 1.0;
    private const double FinaleCountdownSeconds = 3.0;
    private const double FinaleSecondCard = 3.25710;
    private const double FinaleThirdCard = 6.5534;
    private const double FinaleDrop = 13.055608;
    private const double SignalRivalTimeout = 4.0;
    private const double SignalQueueDistance = 9.0;
    private const double SignalTrafficDistance = 58.0;
    private const double GreenRunout = 72.0;
    private const double HornReach = 9.0;
    private const double DriftLeadDistance = 29.0;
    private const double DriftClearBefore = 26.0;
    private const double DriftClearAfter = 48.0;
    private const double DriftDuration = 2.15;
    private const double SustainedGasTime = 1.6;
    private const double RivalAssistSpeed = 19.1;
    private const double RivalPassSpeed = 23.2;
    private const double RivalLaneCooldown = 2.5;
    private const double RivalCatchupStart = 100.0;
    private const double RivalCatchupEnd = 50.0;
    private const double RivalCatchupSpeed = 200.0 / 3.6;
    private const double RivalCatchupAcceleration = 25.0;

    [Export(PropertyHint.Range, "500.0,700.0,10.0")]
    public double FirstStopDistance = 650.0;
    [Export(PropertyHint.Range, "500.0,700.0,10.0")]
    public double StopSpacing = 590.0;
    [Export(PropertyHint.Range, "500.0,700.0,10.0")]
    public double RematchLegSpacing = 640.0;
    [Export]
    public Godot.Collections.Array<CourseEvents.Kind> LegEvents = [
        CourseEvents.Kind.None,
        CourseEvents.Kind.Blocker,
        CourseEvents.Kind.Rematch,
        CourseEvents.Kind.Orb,
        CourseEvents.Kind.Split,
        CourseEvents.Kind.None,
        CourseEvents.Kind.Finale,
    ];
    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public double DriftChance = 0.65;
    [Export]
    public long EventsSeed = 5505;
    [Export(PropertyHint.Range, "0,100")]
    public int PointsPerPassenger = 10;
    [Export]
    public string[] StopNames = [
        "Главпочтамт",
        "Библиотека Пушкина",
        "Улица Ленина",
        "Омская крепость",
        "Площадь Победы",
        "Соборная площадь",
    ];

    internal Route.Phase CurrentPhase = Route.Phase.Intro;
    private double PhaseRemaining = 0.0;
    internal double Progress = RaceIntro.StartPosition;
    internal double Elapsed = 0.0;
    internal double FinishTime = -1.0;
    private double _finishFadeElapsed = 0.0;
    internal int StopIndex = 0;
    internal int Lane = Road.RightLane;
    internal double Speed = 0.0;
    private int Score = 0;
    internal int Passengers = 0;
    private int DeliveredPassengers = 0;
    private int CarsHit = 0;
    private int HornPresses = 0;

    private CourseEvents _events = new();
    private Dictionary<int, Node3D> _signals = new();
    private Dictionary<int, bool> _greenSignals = new();
    private double _signalWait = 0.0;
    private double _signalArrivalWait = 0.0;
    private int _signalRevLeg = -1;
    private double _finaleTimeline = 0.0;
    private double _greenRunoutEnd = -double.PositiveInfinity;
    private double _impactLeft = 0.0;
    private double _departureTime = DepartureRamp;
    private int _driftLeg = -1;
    private double _driftTime = 0.0;
    private bool _rivalWasAhead = false;
    private Node3D _finishGate;
    internal List<BusStop> _platforms = [];
    internal List<float> _stopDistances = new();
    internal List<bool> _playerServed = [];
    private int _bayClaim = -1;
    private int _bayRequest = -1;
    internal double _finishDistance = 0.0;
    private double _steadyThrottle = 0.0;
    private double _rivalLaneCooldown = 0.0;
    private double _rivalHornCooldown = 3.0;
    private int _passingStopSounded = -1;
    private bool _departedPlatform = false;
    private double _departureMergeEnd = -double.PositiveInfinity;
    internal bool _rivalCatchingUp = false;
    internal int _exitTotal = 0;
    private int _boardTotal = 0;
    internal int _exited = 0;
    private int _boarded = 0;
    internal double _exitProgress = 0.0;
    private double _boardProgress = 0.0;
    private int _pendingExits = 0;
    private double _departurePromptUntil = -double.PositiveInfinity;

    internal Road Road;
    internal Traffic Traffic;
    internal RaceGates Gates;
    internal Rival Rival;
    internal Cab Cab;
    internal SpeedView SpeedView;
    internal Dashboard Dashboard;
    internal AudioEvents Audio;
    private Menu PauseMenu;
    internal RaceIntro Intro;
    internal RouteSequence Sequence;
    private bool _readyToDrive;

    public override void _Ready()
    {
        Road = GetNode<Road>("Road");
        Traffic = GetNode<Traffic>("Traffic");
        Gates = GetNode<RaceGates>("Gates");
        Rival = GetNode<Rival>("Rival");
        Cab = GetNode<Cab>("Cab");
        SpeedView = GetNode<SpeedView>("SpeedView");
        Dashboard = GetNode<Dashboard>("Dashboard");
        Audio = GetNode<AudioEvents>("AudioEvents");
        PauseMenu = GetNode<Menu>("PauseMenu");
        Intro = GetNode<RaceIntro>("RaceIntro");
        Sequence = GetNode<RouteSequence>("RouteSequence");

        if (!RaceLoading.IsActive(GetTree()))
        {
            foreach (object _ in PrepareRace()) { }
        }
    }

    internal IEnumerable PrepareRace()
    {
        foreach (object step in Cab.PrepareInterior())
            yield return step;
        SpeedView.Prepare();
        yield return null;
        foreach (object step in Traffic.PrepareCars())
            yield return step;
        foreach (object step in BuildCourse())
            yield return step;
        foreach (object step in Sequence.Configure(_events))
            yield return step;
        Rival.QueueCollected += OnRivalQueueCollected;
        Traffic.PlayerInfraction += OnPlayerInfraction;
        Traffic.PlayerCollision += OnPlayerCollision;
        Intro.Begin();
        yield return null;
        foreach (int section in Road.PrepareVisibleSections(Progress))
            yield return section;
        StreamCourse();
        PauseMenu.ResumeRequested += ResumeGame;
        UpdateHud();
        _readyToDrive = true;
        CaptureMouse();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && _readyToDrive && IsInsideTree()
            && !RaceLoading.IsActive(GetTree()) && CurrentPhase != Route.Phase.Finished)
        {
            PauseGame();
        }
    }

    public override void _Process(double delta)
    {
        if (!_readyToDrive)
            return;
        Audio.UpdateMotion(delta, Speed, SpeedLimit());
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!_readyToDrive)
            return;
        if (inputEvent.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            PauseGame();
            return;
        }
        if (CurrentPhase == Route.Phase.Finished)
        {
            if (inputEvent.IsActionPressed("restart"))
            {
                RaceLoading.Start(GetTree(), SceneFilePath);
            }
            return;
        }
        if (CurrentPhase == Route.Phase.Intro)
        {
            Intro.HandleInput(inputEvent);
            return;
        }
        if (inputEvent is InputEventMouseMotion motion)
        {
            Cab.Look(motion.ScreenRelative);
        }
        if (inputEvent.IsActionPressed("honk"))
        {
            Honk();
        }
        else if (inputEvent.IsActionReleased("honk"))
        {
            SetPlayerHorn(false);
        }
        if (CurrentPhase == Route.Phase.Stopped && inputEvent.IsActionPressed("accelerate") && !Input.IsActionPressed("decelerate"))
        {
            Depart();
        }
        if (inputEvent.IsActionPressed("lane_left"))
        {
            ChangeLane(-1);
        }
        else if (inputEvent.IsActionPressed("lane_right"))
        {
            ChangeLane(1);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_readyToDrive)
            return;
        if (CurrentPhase == Route.Phase.Finished)
        {
            AdvanceFinish(delta);
            return;
        }
        if (CurrentPhase == Route.Phase.Intro)
        {
            Intro.Advance(delta);
            return;
        }

        Elapsed += delta;
        _impactLeft = Math.Max(0.0, _impactLeft - delta);
        Sequence.Advance(delta);
        var previousSpeed = Speed;
        if (CurrentPhase == Route.Phase.Driving)
        {
            if (Input.IsActionPressed("accelerate") && !Input.IsActionPressed("decelerate"))
            {
                _steadyThrottle += delta;
            }
            else
            {
                _steadyThrottle = 0.0;
            }
            AdvanceDrive(delta);
        }
        else if (CurrentPhase == Route.Phase.Stopped)
        {
            _steadyThrottle = 0.0;
            PhaseRemaining = Math.Max(0.0, PhaseRemaining - delta);
            AdvanceStop(delta);
            if (PhaseRemaining <= 0.000001)
            {
                Depart();
            }
        }
        if (CurrentPhase == Route.Phase.Driving && _departurePromptUntil == double.PositiveInfinity && Progress > _stopDistances[StopIndex - 1] + 0.05)
        {
            _departurePromptUntil = Elapsed + DeparturePromptSeconds;
        }

        AdvanceRival(delta);
        double trafficRival = !Sequence.PlatformPass.IsFadingOrHidden() ? Rival.Progress : double.PositiveInfinity;
        if (CurrentPhase == Route.Phase.Finished)
        {
            Traffic.Advance(delta, Cab._laneOffset, Speed, false, Road, Progress, trafficRival, Rival.Lateral);
            UpdateHud();
            return;
        }
        var parked = CurrentPhase == Route.Phase.Stopped;
        if (Traffic.Advance(delta, Cab._laneOffset, Speed, parked, Road, Progress, trafficRival, Rival.Lateral))
        {
            VehicleImpact(0.36);
        }
        PlacePlayer(parked, delta);
        Cab.UpdatePitch((Speed - previousSpeed) / delta, delta);
        DetectOvertake();
        StreamCourse();
        SpeedView.SetSpeedFraction(CurrentPhase == Route.Phase.Driving ? Speed / MaxSpeed : 0.0);
        UpdateHud();
    }

    private void AdvanceFinish(double delta)
    {
        if (_finishFadeElapsed >= FinishFadeSeconds && Rival.Time >= 0.0)
        {
            return;
        }
        var rollTime = Math.Min(delta, FinishFadeSeconds - _finishFadeElapsed);
        if (rollTime > 0.0)
        {
            Progress += Speed * rollTime;
            if (Sequence.Late.FinalTime >= 0.0)
            {
                ScatterFromPlayer(Progress, Cab._laneOffset);
            }
            PlacePlayer(false, rollTime);
            Cab.UpdatePitch(0.0, rollTime);
            _finishFadeElapsed += rollTime;
            Dashboard.SetIntroFade(Mathf.SmoothStep(0.0, FinishFadeSeconds, _finishFadeElapsed));
            StreamCourse();
            UpdateHud();
        }
        if (Rival.Time < 0.0 || rollTime > 0.0)
        {
            Elapsed += delta;
            AdvanceRival(delta);
            Traffic.Advance(delta, Cab._laneOffset, Speed, false, Road, Progress, Rival.Progress, Rival.Lateral);
        }
        if (_finishFadeElapsed >= FinishFadeSeconds)
        {
            Dashboard.ShowFinish(Score, FinishTime, Rival.Score, Rival.Time, DeliveredPassengers, CarsHit, HornPresses);
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    private IEnumerable BuildCourse()
    {
        var count = Math.Max(1, StopNames.Length);
        var mapNames = new List<string>();
        var distance = Math.Clamp(FirstStopDistance, 500.0, 700.0);
        var spacingRng = new RandomNumberGenerator();
        spacingRng.Seed = unchecked((ulong)EventsSeed);
        for (int index = 0; index < count; index++)
        {
            if (index > 0)
            {
                var rematch = index < LegEvents.Count && LegEvents[index] == CourseEvents.Kind.Rematch;
                double spacing = rematch ? RematchLegSpacing : StopSpacing;
                distance += Math.Clamp(spacing + spacingRng.RandfRange(-65.0f, 65.0f), 500.0, 700.0);
            }
            var platform = new BusStop();
            platform.Name = $"Stop{index + 1:D2}";
            GetNode<Node3D>("Stops").AddChild(platform);
            string stopName = index < StopNames.Length ? StopNames[index] : "Остановка";
            mapNames.Add(stopName);
            platform.PlacePlatform(stopName, distance);
            _platforms.Add(platform);
            _stopDistances.Add((float)distance);
            _playerServed.Add(false);
            yield return null;
        }
        var hasFinale = count < LegEvents.Count && LegEvents[count] == CourseEvents.Kind.Finale;
        double runout = hasFinale ? 118.0 + LateRace.FinalSprint : FinishRunout;
        _finishDistance = _stopDistances[^1] + runout;
        _events.Build(_stopDistances, EventsSeed, LegEvents, _finishDistance);
        foreach (int step in Road.Configure(_events, _stopDistances, _finishDistance, RaceIntro.StartPosition))
            yield return step;
        _finishGate = Gates.PlaceFinish(Road.Sample(_finishDistance));
        Cab.ConfigureRoute(mapNames, _stopDistances, _finishDistance, distance => Road.Sample(distance));
        PlacePlatforms();
    }

    internal void LaunchRace()
    {
        CurrentPhase = Route.Phase.Driving;
        Speed = 0.0;
        _greenRunoutEnd = Progress + GreenRunout;
        Rival.Launch(8.0);
        Rival.PlaceOnRoad(Road, 0.0);
        Traffic.StartRace(Road, Progress);
        Sequence.SyncTraffic();
    }

    private void AdvanceDrive(double delta)
    {
        var finalLeg = StopIndex >= _stopDistances.Count;
        double marker = finalLeg ? _finishDistance : _stopDistances[StopIndex];
        var signalEvent = RedSignal(StopIndex);
        var finaleApproach = signalEvent != null && signalEvent.Kind == CourseEvents.Kind.Finale;
        var finale = Sequence.Late.FinalTime >= 0.0;
        var signalPullaway = Progress < _greenRunoutEnd;
        var followTraffic = !finale && (signalPullaway || signalEvent != null && signalEvent.Distance - Progress <= SignalTrafficDistance);
        if (finaleApproach)
        {
            Traffic.PrepareFinaleApproach(signalEvent.Distance, Math.Min(Lane, Road.RightLane), MeetingLane());
        }
        var bayEnd = Road.BusBayEnd(Progress);
        var returnAt = Math.Max(18.0, Speed * (Cab.LaneShiftSeconds + 0.25));
        TryEnterBay();
        if (Lane == Road.BusLane && (!double.IsFinite(bayEnd) || bayEnd - Progress <= returnAt))
        {
            Lane = Road.RightLane;
        }
        var stopAtMarker = !finalLeg && Lane == Road.BusLane;
        double brakingPoint = stopAtMarker ? marker : double.PositiveInfinity;
        if (signalEvent != null)
        {
            brakingPoint = signalEvent.Distance;
        }
        var leavingBay = double.IsFinite(bayEnd) && Lane != Road.BusLane && Cab._laneOffset > Road.LaneCenter(Road.RightLane) + 0.38;
        var previousSpeed = Speed;
        if (Input.IsActionPressed("accelerate") && !Input.IsActionPressed("decelerate"))
        {
            _departureTime = Math.Min(DepartureRamp, _departureTime + delta);
        }
        Speed = PedalSpeed(Speed, delta);
        var blocker = Sequence.Blocker;
        var blockerLimit = blocker.PlayerLimit(Progress, Cab._laneOffset, Road);
        if (blocker.CurrentMode is RoadBlocker.Mode.Approach or RoadBlocker.Mode.Blocking)
        {
            // Following the blocker must not feed the reduced speed back into its pace.
            blocker.PlayerFreeSpeed = PedalSpeed(blocker.PlayerFreeSpeed, delta);
        }
        if (blocker.CurrentMode == RoadBlocker.Mode.Blocking && double.IsFinite(blockerLimit))
        {
            var gap = blockerLimit - Progress - blocker.Speed * delta - RoadBlocker.FollowComfort;
            var followSpeed = Math.Max(0.0, blocker.Speed + gap * 0.85);
            Speed = Math.Min(Speed, Math.Max(followSpeed, previousSpeed - ApproachBrake * delta));
        }
        if (brakingPoint != double.PositiveInfinity)
        {
            var projectedStep = (previousSpeed + Speed) * 0.5 * delta;
            var gapAfterStep = Math.Max(0.0, brakingPoint - Progress - projectedStep);
            var approachSpeed = Math.Sqrt(2.0 * ApproachBrake * gapAfterStep);
            Speed = Math.Min(Speed, Math.Max(approachSpeed, previousSpeed - ApproachBrake * delta));
        }
        if (followTraffic || finaleApproach)
        {
            var trafficSpeed = Traffic.FollowSpeed(Progress, Cab._laneOffset);
            Speed = Math.Min(Speed, Math.Max(trafficSpeed, previousSpeed - ApproachBrake * delta));
        }
        var trafficLimit = Sequence.Late.PlayerLimit();
        trafficLimit = Math.Min(trafficLimit, blockerLimit);
        if (leavingBay)
        {
            trafficLimit = Math.Min(trafficLimit, bayEnd);
        }
        if (!Sequence.PlatformPass.IsFadingOrHidden() && Rival.Progress >= Progress && RivalOverlapsLaterally(Cab._laneOffset, Rival.Lateral, Rival.DriftYaw))
        {
            var clearance = RivalLongitudinalClearance(true, Cab._laneOffset, Rival.Lateral, Rival.DriftYaw);
            if (finaleApproach)
            {
                clearance += Traffic.FinaleContactBuffer;
            }
            var room = Rival.Progress - Progress - clearance - 1.5;
            var rivalPace = Math.Max(0.0, Rival.CurrentSpeed() + room * 0.75);
            Speed = Math.Min(Speed, Math.Max(rivalPace, previousSpeed - ApproachBrake * delta));
            trafficLimit = Math.Min(trafficLimit, Rival.Progress - clearance);
        }
        var nextProgress = Progress + (previousSpeed + Speed) * 0.5 * delta;
        if (nextProgress > Progress)
        {
            var contactProgress = Math.Min(nextProgress, Math.Max(Progress, trafficLimit));
            if (finale)
            {
                ScatterFromPlayer(contactProgress, Cab._laneOffset);
            }
            else if (!finaleApproach && !followTraffic)
            {
                var impact = Traffic.PushFromBehind(contactProgress, Cab._laneOffset, Speed);
                if (impact > 0.0)
                {
                    VehicleImpact(impact);
                }
            }
        }
        if (!finale)
        {
            trafficLimit = Math.Min(trafficLimit, Traffic.PlayerLimit(Progress, Cab._laneOffset));
        }
        if (nextProgress > trafficLimit)
        {
            nextProgress = Math.Max(Progress, trafficLimit);
            Speed = Math.Min(Speed, (nextProgress - Progress) / delta);
        }
        if (signalEvent != null)
        {
            if (nextProgress >= signalEvent.Distance - 0.025)
            {
                Progress = signalEvent.Distance;
                Speed = 0.0;
                WaitForGreen(signalEvent, delta);
                return;
            }
            var distance = signalEvent.Distance - nextProgress;
            var queued = distance <= SignalTrafficDistance && nextProgress >= trafficLimit - Traffic.FinaleContactBuffer - 2.0;
            if (!finaleApproach && (_signalWait > 0.0 || Speed < 1.0 && (distance <= SignalQueueDistance || queued)))
            {
                WaitForGreen(signalEvent, delta);
            }
        }
        if (brakingPoint == marker && nextProgress >= marker - 0.025)
        {
            nextProgress = marker;
        }
        var previousProgress = Progress;
        Progress = stopAtMarker ? Math.Min(nextProgress, marker) : nextProgress;
        if (Progress < marker)
        {
            return;
        }
        if (finalLeg)
        {
            PlacePlayer(false, delta);
            var crossing = Math.Clamp((marker - previousProgress) / Math.Max(0.001, nextProgress - previousProgress), 0.0, 1.0);
            FinishTime = Elapsed - delta + crossing * delta;
            CurrentPhase = Route.Phase.Finished;
            SetPlayerHorn(false);
            Audio.FinishRace();
        }
        else if (Lane == Road.BusLane)
        {
            if (Math.Abs(Cab._laneOffset - Road.ParkingX) <= 0.30)
            {
                StartStop();
            }
        }
        else
        {
            MissStop();
        }
    }

    private void ScatterFromPlayer(double at, double lateral, double rearLength = 0.0)
    {
        var hits = Traffic.ScatterInPath(at, lateral, Cab.FrontLength, Cab.HalfWidth, Cab, rearLength);
        if (hits > 0)
        {
            Speed = Math.Max(0.0, Speed - LateRace.FinaleImpactLoss(Speed) * hits);
            VehicleImpact(0.72);
        }
    }

    private void VehicleImpact(double strength)
    {
        if (_impactLeft > 0.0)
        {
            return;
        }
        _impactLeft = ImpactCooldown;
        Cab.Impact(strength);
        Audio.Play(AudioEvents.Event.Collision);
    }

    internal double PedalSpeed(double fromSpeed, double delta)
    {
        if (Input.IsActionPressed("decelerate"))
        {
            return Mathf.MoveToward(fromSpeed, 0.0, BrakeRate * delta);
        }
        if (!Input.IsActionPressed("accelerate"))
        {
            return Mathf.MoveToward(fromSpeed, 0.0, CoastRate * delta);
        }
        var pullaway = Mathf.Lerp(0.18, 1.0, Mathf.SmoothStep(0.0, DepartureRamp, _departureTime));
        var acceleration = ThrottleRate;
        if (Sequence.Late.FinalTime >= 0.0)
        {
            acceleration = fromSpeed < FinaleFastGear ? ThrottleRate : FinaleFastAcceleration;
        }
        else if (Sequence.Late.OrbActive)
        {
            acceleration = OrbAcceleration;
        }
        return Mathf.MoveToward(fromSpeed, SpeedLimit(), acceleration * delta * pullaway);
    }

    private double SpeedLimit()
    {
        if (Sequence.Late.FinalTime >= 0.0)
        {
            return LateRace.FinalSpeed;
        }
        if (Sequence.Late.OrbActive)
        {
            return LateRace.OrbSpeed;
        }
        return MaxSpeed;
    }

    private void AdvanceRival(double delta)
    {
        if (Sequence.PlatformPass.Advance(this, delta))
        {
            return;
        }
        UpdateRivalCatchup();
        if (Sequence.Late.AdvanceRival(delta))
        {
            return;
        }
        var before = Rival.Progress;
        var ramming = _rivalCatchingUp && !Rival.AtPlatform;
        var following = Sequence.PlatformPass.FollowingStop == Rival.Checkpoint;
        var yieldsBay = PlayerHasBayPriority() || following && Rival.Checkpoint == StopIndex;
        var passingPlatform = !following && CurrentPhase == Route.Phase.Stopped && Rival.Checkpoint == StopIndex && !Rival.AtPlatform;
        var hasAssistance = _steadyThrottle >= SustainedGasTime && Sequence.RivalAssistanceAllowed();
        Rival.CruiseTarget = hasAssistance ? RivalAssistSpeed : Rival.CruiseSpeed;
        if (Rival.Progress < Progress - 9.0 && Sequence.RivalAssistanceAllowed())
        {
            Rival.CruiseTarget = RivalPassSpeed;
        }
        if (passingPlatform)
        {
            Rival.CruiseTarget = RivalPassSpeed;
        }
        Rival.Acceleration = ramming ? RivalCatchupAcceleration : Rival.DefaultAcceleration;
        if (ramming)
        {
            Rival.CruiseTarget = RivalCatchupSpeed;
        }
        Rival.TrafficLimit = Traffic.RivalLimit(Rival.Progress, Rival.Lateral, ramming);
        var orbLimit = Sequence.RivalLimitBeforeOrb();
        if (double.IsFinite(orbLimit))
        {
            var room = Math.Max(0.0, orbLimit - Rival.Progress);
            Rival.TrafficLimit = Math.Min(Rival.TrafficLimit, orbLimit);
            Rival.CruiseTarget = Math.Min(Rival.CruiseTarget, Math.Sqrt(2.0 * Rival.Braking * room));
        }
        if (ramming)
        {
            Rival.TrafficLimit = Math.Min(Rival.TrafficLimit, Progress - RivalCatchupEnd);
        }
        if (yieldsBay)
        {
            var clearance = RivalLongitudinalClearance(false, Road.ParkingX, Rival.Lateral, Rival.DriftYaw);
            Rival.TrafficLimit = Math.Min(Rival.TrafficLimit, Progress - clearance - 0.8);
        }
        else if (Rival.Progress < Progress && RivalOverlapsLaterally(Cab._laneOffset, Rival.Lateral, Rival.DriftYaw))
        {
            var clearance = RivalLongitudinalClearance(false, Cab._laneOffset, Rival.Lateral, Rival.DriftYaw);
            Rival.TrafficLimit = Math.Min(Rival.TrafficLimit, Progress - clearance);
        }
        if (UpdateDrift(delta))
        {
            return;
        }
        var signalEvent = RedSignal(Rival.Checkpoint);
        if (signalEvent != null && !Rival.AtPlatform)
        {
            var meetingPoint = Math.Min(signalEvent.Distance, Progress + Road.SightLimit - 14.0);
            Rival.ApproachSignal(delta, meetingPoint, MeetingLane());
            if (_signalRevLeg != signalEvent.Leg && Math.Abs(Rival.Progress - signalEvent.Distance) < 0.4 && Rival.CurrentSpeed() < 0.4)
            {
                _signalRevLeg = signalEvent.Leg;
                Rival.PlayRev(signalEvent.Kind == CourseEvents.Kind.Finale);
            }
        }
        else
        {
            var wantsPlatform = Rival.Checkpoint < _stopDistances.Count && (following || !yieldsBay && !_playerServed[Rival.Checkpoint]);
            double stopAhead = Rival.Checkpoint < _stopDistances.Count ? _stopDistances[Rival.Checkpoint] - Rival.Progress : double.PositiveInfinity;
            _rivalLaneCooldown = Math.Max(0.0, _rivalLaneCooldown - delta);
            var inLane = Math.Abs(Rival.Lateral - Rival.LaneTarget(Rival.TravelLane)) < 0.05;
            var bayEnd = Road.BusBayEnd(Rival.Progress);
            if (yieldsBay && double.IsFinite(bayEnd))
            {
                Rival.TravelLane = Road.BusLane;
            }
            else if (passingPlatform && stopAhead < Road.BayBefore && Rival.TravelLane == Road.BusLane)
            {
                Rival.TravelLane = Traffic.OvertakingLane(Rival.Progress, Road.RightLane, Progress, Road.BusLane);
            }
            else if (wantsPlatform && stopAhead <= Road.BayBefore - Road.BayTaper && !Rival.AtPlatform)
            {
                Rival.TravelLane = Road.BusLane;
            }
            else if (Rival.TravelLane == Road.BusLane && !Rival.AtPlatform && (!double.IsFinite(bayEnd) || bayEnd - Rival.Progress < 21.0 || !wantsPlatform && stopAhead <= Road.BayBefore))
            {
                Rival.TravelLane = Road.RightLane;
            }
            else if (_rivalLaneCooldown == 0.0 && inLane && !Rival.AtPlatform && Rival.TravelLane != Road.BusLane)
            {
                var passingLane = Traffic.OvertakingLane(Rival.Progress, Math.Min(Rival.TravelLane, Road.RightLane), Progress, Lane);
                if (passingLane != Rival.TravelLane)
                {
                    Rival.TravelLane = passingLane;
                    _rivalLaneCooldown = RivalLaneCooldown;
                }
                else
                {
                    _rivalLaneCooldown = 0.4;
                }
            }
            if (double.IsFinite(bayEnd) && Rival.TravelLane != Road.BusLane && Rival.Lateral > Road.LaneCenter(Road.RightLane) + 0.38)
            {
                Rival.TrafficLimit = Math.Min(Rival.TrafficLimit, bayEnd);
            }
            if (!ramming)
            {
                HonkRival(delta);
            }
            BusStop platform = wantsPlatform ? _platforms[Rival.Checkpoint] : null;
            Rival.Advance(delta, Elapsed, _stopDistances, platform, _finishDistance, PointsPerPassenger);
        }
        PlaceRival(delta);
        if (ramming && Rival.Progress > before)
        {
            if (Traffic.ScatterInPath(before, Rival.Lateral, Rival.HalfLength, Rival.HalfWidth, Rival, 0.0, Rival.Progress - before) > 0)
            {
                Audio.Play(AudioEvents.Event.Collision);
            }
            if (Progress - Rival.Progress <= RivalCatchupEnd)
            {
                UpdateRivalCatchup();
            }
        }
        if (passingPlatform && _passingStopSounded != StopIndex && Rival.Progress >= Progress - 16.0 && Rival.Progress < Progress + 9.0)
        {
            if (Rival.CurrentSpeed() >= 4.0 && Rival.Lateral < Road.ParkingX - 2.45)
            {
                _passingStopSounded = StopIndex;
                Rival.PlayPass();
            }
        }
    }

    private void UpdateRivalCatchup()
    {
        var wasCatching = _rivalCatchingUp;
        var gap = Progress - Rival.Progress;
        double threshold = wasCatching ? RivalCatchupEnd : RivalCatchupStart;
        _rivalCatchingUp = _departedPlatform && CurrentPhase == Route.Phase.Driving && Rival.Time < 0.0 && gap > threshold && !Sequence.Late.OrbActive && !Sequence.Late.SplitActive && !Sequence.Late.ClaimsPlatform(StopIndex);
        if (wasCatching && !_rivalCatchingUp)
        {
            double cap = Sequence.Late.FinalTime >= 0.0 ? LateRace.FinalSpeed : Rival.CruiseSpeed;
            if (Rival.CurrentSpeed() > cap)
            {
                Rival.Launch(cap);
            }
        }
    }

    internal void HonkRival(double delta)
    {
        _rivalHornCooldown = Math.Max(0.0, _rivalHornCooldown - delta);
        if (_rivalHornCooldown > 0.0 || Rival.AtPlatform || Rival.CurrentSpeed() < 4.0)
        {
            return;
        }
        if (Math.Abs(Rival.Lateral - Rival.LaneTarget(Rival.TravelLane)) < 0.35)
        {
            if (HonkAtTraffic(Rival.TravelLane, Rival.Progress, Rival.Lateral, Rival.HalfLength))
            {
                Rival.Honk();
                var interval = 5.5 + 1.2 * Math.Sin(Rival.Progress * 0.031);
                double multiplier = Sequence.Late.FinalTime >= 0.0 ? Traffic.FinaleHornIntervalMultiplier : 1.0;
                _rivalHornCooldown = interval * multiplier;
            }
        }
    }

    internal void PlacePlayer(bool parked, double delta)
    {
        var nextLateral = Cab.NextLateral(Lane, parked, delta);
        var departureMerge = !parked && IsDepartureMerge(Lane);
        if (departureMerge)
        {
            Sequence.Blocker.GiveWayOnDeparture(Progress, Road.LaneCenter(Lane));
        }
        var blocked = !Sequence.PlatformPass.IsFadingOrHidden() && RivalContact(nextLateral, Rival.Progress, Rival.Lateral, Rival.DriftYaw);
        if (blocked)
        {
            blocked = Math.Abs(nextLateral - Rival.Lateral) <= Math.Abs(Cab._laneOffset - Rival.Lateral);
        }
        blocked = blocked || Sequence.Blocker.BlocksPlayerMerge(Progress, Cab._laneOffset, nextLateral);
        if (!parked && !blocked && !Mathf.IsEqualApprox(Cab._laneOffset, nextLateral))
        {
            if (departureMerge)
            {
                blocked = !Traffic.ClearDepartureMerge(Progress, Speed, Cab.LaneShiftSeconds, nextLateral);
            }
            else if (Sequence.Late.FinalTime >= 0.0)
            {
                ScatterFromPlayer(Progress, nextLateral, Cab.RearLength);
            }
            else
            {
                var contact = Traffic.PushSide(Progress, Cab._laneOffset, nextLateral);
                blocked = contact != Traffic.SideContact.Clear;
                if (contact == Traffic.SideContact.Push)
                {
                    VehicleImpact(0.38);
                }
                if (!blocked)
                {
                    Traffic.CheckPlayerCutIn(Progress, Cab._laneOffset, nextLateral, Speed);
                }
            }
        }
        Cab.Place(Road.Sample(Progress), Lane, parked, blocked ? 0.0 : delta);
    }

    private bool IsDepartureMerge(int targetLane)
    {
        return targetLane == Road.RightLane && Progress < _departureMergeEnd && Cab._laneOffset > Road.LaneCenter(Road.RightLane) + 0.08;
    }

    internal void PlaceRival(double delta)
    {
        var nextLateral = Rival.NextLateral(delta);
        var freeOfTraffic = Sequence.Late.FinalTime >= 0.0 || Traffic.CanMerge(Rival.Progress, nextLateral, Rival.Lateral);
        freeOfTraffic = freeOfTraffic && !Sequence.Blocker.BlocksRivalMerge(Rival.Progress, Rival.Lateral, nextLateral);
        var clearOfPlayer = !RivalContact(Cab._laneOffset, Rival.Progress, nextLateral, 0.0);
        if (!clearOfPlayer && (Traffic.IsFinaleApproach(Progress) || Sequence.Late.FinalTime >= 0.0))
        {
            clearOfPlayer = Math.Abs(nextLateral - Cab._laneOffset) > Math.Abs(Rival.Lateral - Cab._laneOffset);
        }
        if (clearOfPlayer && Progress < _greenRunoutEnd && Rival.Progress > Progress)
        {
            if (RivalOverlapsLaterally(Cab._laneOffset, nextLateral, 0.0) && !RivalOverlapsLaterally(Cab._laneOffset, Rival.Lateral, 0.0))
            {
                var closingSpeed = Math.Max(0.0, Speed - Rival.CurrentSpeed());
                var clearance = RivalLongitudinalClearance(true, Cab._laneOffset, nextLateral, 0.0);
                clearOfPlayer = Rival.Progress - Progress >= clearance + 1.5 + closingSpeed * closingSpeed / (2.0 * ApproachBrake);
            }
        }
        Rival.PlaceOnRoad(Road, freeOfTraffic && clearOfPlayer ? delta : 0.0);
    }

    internal bool RivalContact(double playerX, double rivalDistance, double rivalX, double yaw)
    {
        if (!RivalOverlapsLaterally(playerX, rivalX, yaw))
        {
            return false;
        }
        var gap = rivalDistance - Progress;
        return Math.Abs(gap) < RivalLongitudinalClearance(gap >= 0.0, playerX, rivalX, yaw);
    }

    internal bool RivalOverlapsLaterally(double playerX, double rivalX, double yaw)
    {
        var rivalWidth = Rival.HalfWidth * Math.Abs(Math.Cos(yaw)) + Rival.HalfLength * Math.Abs(Math.Sin(yaw));
        return Math.Abs(playerX - rivalX) < Cab.HalfWidth + rivalWidth + RivalContactMargin;
    }

    internal double RivalLongitudinalClearance(bool ahead, double playerX, double rivalX, double yaw)
    {
        double playerLength = ahead ? Cab.FrontLength : Cab.RearLength;
        var rivalLength = Rival.HalfLength * Math.Abs(Math.Cos(yaw)) + Rival.HalfWidth * Math.Abs(Math.Sin(yaw));
        var clearance = playerLength + rivalLength + RivalContactMargin;
        // Road progress measures the centerline, which is longer than the inside lanes of a bend.
        var lateral = (playerX + rivalX) * 0.5;
        var other = Progress + (ahead ? clearance : -clearance);
        var distanceScale = Math.Min(1.0, Math.Min(Road.LaneDistanceScale(Progress, lateral), Road.LaneDistanceScale(other, lateral)));
        return clearance / Math.Max(0.5, distanceScale);
    }

    private void OnRivalQueueCollected(int index, int boarded, int exited)
    {
        if (Sequence.PlatformPass.FinishFollowing(index))
        {
            var unloadSeconds = exited * RivalExitSeconds;
            Rival.WaitForUnloading(unloadSeconds);
            _platforms[index].CollectForRival(boarded, exited, unloadSeconds);
        }
        else
        {
            _platforms[index].CollectForRival(boarded);
        }
    }

    private void OnPlayerInfraction()
    {
        if (CurrentPhase != Route.Phase.Finished)
        {
            ChangeScore(-TrafficPenalty);
        }
    }

    private void OnPlayerCollision()
    {
        if (CurrentPhase != Route.Phase.Finished)
        {
            CarsHit += 1;
        }
    }

    private void ChangeScore(int points)
    {
        Score += points;
    }

    internal void BoardPassenger(BusStop platform, int queueIndex)
    {
        Cab.BoardPassenger(Passengers, platform.BoardingVariant(queueIndex));
        Passengers += 1;
        ChangeScore(BusStop.BoardingPoints);
    }

    private bool ExchangeComplete()
    {
        return _exited == _exitTotal && _boarded == _boardTotal;
    }

    private void AdvanceStop(double delta)
    {
        if (ExchangeComplete())
        {
            return;
        }
        var platform = _platforms[StopIndex];
        var serviceTime = platform.ServiceTime(delta);
        if (Math.Abs(Cab._laneOffset - Road.ParkingX) > 0.05)
        {
            return;
        }
        if (_exited < _exitTotal)
        {
            var exitTime = (_exitTotal - _exited) * ExitStep - _exitProgress;
            var availableForExit = Math.Min(serviceTime, exitTime);
            serviceTime -= availableForExit;
            _exitProgress += availableForExit;
            while (_exitProgress + 0.000001 >= ExitStep && _exited < _exitTotal)
            {
                _exitProgress = Math.Max(0.0, _exitProgress - ExitStep);
                _exited += 1;
                DeliveredPassengers += 1;
                Passengers -= 1;
                Cab.DisembarkPassenger();
                ChangeScore(PointsPerPassenger);
                Audio.Play(AudioEvents.Event.PassengerExit);
            }
        }
        if (_boarded < _boardTotal && Passengers < Cab.Capacity)
        {
            _boardProgress += serviceTime;
            while (_boardProgress >= BoardStep && _boarded < _boardTotal && Passengers < Cab.Capacity)
            {
                _boardProgress -= BoardStep;
                BoardPassenger(platform, _boarded);
                _boarded += 1;
                Audio.Play(AudioEvents.Event.PassengerBoard);
            }
        }
        platform.ShowExchange(_exited, _boarded, _exitProgress / ExitStep, _boardProgress / BoardStep);
        if (ExchangeComplete())
        {
            _departurePromptUntil = double.PositiveInfinity;
        }
    }

    private void MissStop()
    {
        Audio.Play(AudioEvents.Event.MissedStop);
        StopIndex += 1;
        Sequence.SyncTraffic();
    }

    private void StartStop()
    {
        CurrentPhase = Route.Phase.Stopped;
        Speed = 0.0;
        _playerServed[StopIndex] = true;
        var platform = _platforms[StopIndex];
        _exitTotal = Math.Max(Math.Min(_pendingExits, Passengers), BusStop.RollExitCount(Passengers));
        _boardTotal = Math.Min(platform.WaitingCount(), Cab.Capacity - Passengers + _exitTotal);
        var exchangeSeconds = (_exitTotal * ExitStep + _boardTotal * BoardStep) * BusStop.WalkTimeScale;
        PhaseRemaining = Math.Max(StopSeconds, exchangeSeconds + 2.0);
        _exited = 0;
        _boarded = 0;
        _exitProgress = 0.0;
        _boardProgress = 0.0;
        platform.PrepareService(Cab.PassengerVariants(_exitTotal), _boardTotal);
        Cab.SetServiceDoor(true);
        var completed = ExchangeComplete();
        _departurePromptUntil = completed ? double.PositiveInfinity : -double.PositiveInfinity;
        Audio.Play(AudioEvents.Event.Arrival);
    }

    private void Depart()
    {
        _pendingExits = _exitTotal - _exited;
        _platforms[StopIndex].FinishService(_exited, _boarded);
        Cab.SetServiceDoor(false);
        _departureTime = 0.0;
        _departedPlatform = true;
        _departureMergeEnd = Road.BusBayEnd(Progress) + 8.0;
        StopIndex += 1;
        Sequence.SyncTraffic();
        CurrentPhase = Route.Phase.Driving;
        Audio.Play(AudioEvents.Event.Departure);
    }

    private void ChangeLane(int direction)
    {
        if (CurrentPhase != Route.Phase.Driving)
        {
            return;
        }
        var signalEvent = RedSignal(StopIndex);
        if (signalEvent != null && signalEvent.Distance - Progress <= SignalLaneLockDistance)
        {
            return;
        }
        if (direction < 0)
        {
            _bayRequest = -1;
        }
        if (Lane == Road.RightLane && direction > 0 && ApproachingPlatform())
        {
            _bayRequest = StopIndex;
            TryEnterBay();
            return;
        }
        var bayEnd = Road.BusBayEnd(Progress);
        var duration = Cab.LaneShiftSeconds;
        int rightmost = bayEnd - Progress > Math.Max(18.0, Speed * (duration + 0.25)) ? Road.BusLane : Road.RightLane;
        var nextLane = Math.Clamp(Lane + direction, 0, rightmost);
        var cancelEntry = Lane == Road.BusLane && direction < 0;
        var finale = Sequence.Late.FinalTime >= 0.0;
        if (nextLane == Lane)
        {
            return;
        }
        if (cancelEntry && Math.Abs(Cab._laneOffset - Road.LaneCenter(Road.RightLane)) < 0.30)
        {
            _bayClaim = -1;
            Lane = nextLane;
            return;
        }
        var targetX = Road.LaneCenter(nextLane);
        var departureMerge = cancelEntry && IsDepartureMerge(nextLane);
        if (!finale && !departureMerge && !Traffic.LaneClearForPlayer(nextLane, Progress, Speed, duration) && !Traffic.CanSideswipe(nextLane, Progress, Speed) && !Traffic.CanCutIn(nextLane, Progress, Speed))
        {
            return;
        }
        double rivalTarget = ApproachingPlatform() ? Rival.Lateral : Rival.NextLateral(duration);
        var rivalLeft = Math.Min(Rival.Lateral, rivalTarget);
        var rivalRight = Math.Max(Rival.Lateral, rivalTarget);
        var clearance = Cab.HalfWidth + Rival.HalfWidth + RivalContactMargin;
        if (!Sequence.PlatformPass.IsFadingOrHidden() && targetX >= rivalLeft - clearance && targetX <= rivalRight + clearance)
        {
            var gap = Rival.Progress - Progress;
            var projectedGap = gap + (Rival.CurrentSpeed() - Speed) * duration;
            if (!Cab.HasMergeClearance(gap, projectedGap, Rival.HalfLength))
            {
                return;
            }
        }
        _bayClaim = -1;
        Lane = nextLane;
        Audio.Play(AudioEvents.Event.LaneChange);
    }

    private bool ApproachingPlatform()
    {
        if (StopIndex >= _stopDistances.Count)
        {
            return false;
        }
        var distance = _stopDistances[StopIndex] - Progress;
        return distance >= 0.0 && distance <= Road.BayBefore;
    }

    private void TryEnterBay()
    {
        if (_bayRequest != StopIndex || Lane != Road.RightLane || !ApproachingPlatform())
        {
            return;
        }
        // Finish the move into the rightmost traffic lane before braking for the bay.
        if (Cab._laneOffset < Road.LaneCenter(Road.RightLane) - 0.08)
        {
            return;
        }
        if (!Road.HasBusLane(Progress))
        {
            return;
        }
        var signalEvent = RedSignal(StopIndex);
        if (signalEvent != null && signalEvent.Distance - Progress <= SignalLaneLockDistance)
        {
            return;
        }
        var claimsBay = CanClaimBayAhead();
        if (!claimsBay && !Sequence.PlatformPass.IsFadingOrHidden() && RivalOverlapsLaterally(Road.ParkingX, Rival.Lateral, Rival.DriftYaw))
        {
            var gap = Rival.Progress - Progress;
            if (!Cab.HasMergeClearance(gap, gap, Rival.HalfLength))
            {
                return;
            }
        }
        _bayRequest = -1;
        _bayClaim = claimsBay ? StopIndex : -1;
        Lane = Road.BusLane;
        Audio.Play(AudioEvents.Event.LaneChange);
    }

    private bool CanClaimBayAhead()
    {
        if (StopIndex >= _stopDistances.Count || Rival.Checkpoint != StopIndex || Rival.AtPlatform || Sequence.Late.ClaimsPlatform(StopIndex) || _platforms[StopIndex].QueueTakenByRival)
        {
            return false;
        }
        if (Rival.TravelLane != Road.BusLane && Rival.Lateral < PlatformPass.BayDivider)
        {
            return false;
        }
        double marker = _stopDistances[StopIndex];
        var clearance = RivalLongitudinalClearance(false, Road.ParkingX, Rival.Lateral, Rival.DriftYaw);
        return Progress >= Rival.Progress + 0.25 && Progress <= marker && marker - Rival.Progress >= clearance + 0.8;
    }

    internal bool PlayerHasBayPriority()
    {
        return _bayClaim == StopIndex && Lane == Road.BusLane && Rival.Checkpoint == StopIndex && !Rival.AtPlatform;
    }

    internal void Honk()
    {
        HornPresses += 1;
        SetPlayerHorn(true);
        if (CurrentPhase == Route.Phase.Driving)
        {
            HonkAtTraffic(Lane, Progress, Cab._laneOffset, Cab.FrontLength);
        }
        else if (CurrentPhase == Route.Phase.Stopped && !ExchangeComplete())
        {
            _platforms[StopIndex].BoostService();
        }
    }

    internal bool HonkAtTraffic(int driverLane, double at, double lateral, double frontLength)
    {
        return Sequence.Blocker.Challenge(at, lateral, frontLength) || Traffic.BoostCarAhead(driverLane, at + frontLength, HornReach, true);
    }

    internal void SetPlayerHorn(bool active)
    {
        Audio.SetHornPressed(active);
        Cab.SetHornPose(active);
        Cab.Headlights.SetHighBeam(active);
    }

    private void PauseGame()
    {
        if (GetTree().Paused)
        {
            return;
        }
        SetPlayerHorn(false);
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        PauseMenu.OpenPause();
    }

    private void ResumeGame()
    {
        PauseMenu.Hide();
        GetTree().Paused = false;
        CaptureMouse();
        if (CurrentPhase != Route.Phase.Finished)
        {
            SetPlayerHorn(Input.IsActionPressed("honk"));
        }
    }

    private void CaptureMouse()
    {
        if (CurrentPhase != Route.Phase.Finished && DisplayServer.GetName() != "headless")
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    internal void UpdateHud()
    {
        Cab.UpdateManifest(Score, Passengers);
        Dashboard.UpdateRace(Elapsed, Rival.Score);
        var finalLeg = StopIndex >= _stopDistances.Count;
        double target = finalLeg ? _finishDistance : _stopDistances[StopIndex];
        var distance = Math.Max(0, Mathf.CeilToInt(target - Math.Max(Progress, 0.0)));
        var status = $"До остановки {distance} м";
        if (CurrentPhase == Route.Phase.Stopped)
        {
            status = $"{Mathf.CeilToInt(PhaseRemaining):D2} с   Выход {_exited}/{_exitTotal}  Вход {_boarded}/{_boardTotal}";
        }
        else if (finalLeg)
        {
            status = $"До конечной {distance} м";
        }
        var stopWarning = CurrentPhase == Route.Phase.Driving && ApproachingPlatform();
        var warningLit = stopWarning && Mathf.PosMod(Elapsed, 0.5) < 0.28;
        Cab.UpdateDisplays(Speed, Progress, StopIndex, status, Elapsed < _departurePromptUntil, stopWarning, warningLit);
        if (CurrentPhase != Route.Phase.Intro)
        {
            if (CurrentPhase == Route.Phase.Stopped && !ExchangeComplete())
            {
                Dashboard.ShowCabinPrompt("Нажимайте ПРОБЕЛ, чтобы ускорить пассажиров!", Cab._camera, Cab.SteeringHint);
            }
            else if (CurrentPhase == Route.Phase.Driving && Elapsed < LaneHintSeconds)
            {
                Dashboard.ShowCabinPrompt("A / D — смена полосы", Cab._camera, Cab.WindshieldHint);
            }
            else if (CurrentPhase == Route.Phase.Driving && Elapsed < LaneHintSeconds + TrafficHintSeconds)
            {
                Dashboard.ShowCabinPrompt("ПРОБЕЛ — гудок машине впереди\nМашина ускорится и попробует перестроиться", Cab._camera, Cab.WindshieldHint);
            }
            else
            {
                Dashboard.ShowCabinPrompt("");
            }
        }
    }

    private void PlacePlatforms()
    {
        for (int index = 0; index < _platforms.Count; index++)
        {
            var offset = new Vector3((float)BusStop.PlatformX, 0, (float)BusStop.DriverOffsetZ);
            _platforms[index].Transform = Road.Sample(_stopDistances[index]).TranslatedLocal(offset);
        }
        _finishGate.Transform = Road.Sample(_finishDistance);
    }

    internal void StreamCourse()
    {
        Road.Follow(Progress);
        for (int index = 0; index < _platforms.Count; index++)
        {
            _platforms[index].Visible = Math.Abs(_stopDistances[index] - Progress) <= Road.BuildAhead;
        }
        _finishGate.Visible = Math.Abs(_finishDistance - Progress) <= Road.BuildAhead;
        foreach (int leg in _signals.Keys.ToArray())
        {
            var encounter = _events.ForLeg(leg);
            if (!encounter.IsSignal() || Math.Abs(encounter.Distance - Progress) > Road.BuildAhead)
            {
                _signals[leg].Hide();
                _signals[leg].QueueFree();
                _signals.Remove(leg);
            }
        }
        foreach (CourseEvents.Encounter encounter in _events.Encounters)
        {
            if (encounter.IsSignal() && Math.Abs(encounter.Distance - Progress) <= Road.BuildAhead)
            {
                var frame = Road.Sample(encounter.Distance);
                if (!_signals.ContainsKey(encounter.Leg))
                {
                    _signals[encounter.Leg] = Gates.CreateSignal(frame);
                    if (_greenSignals.ContainsKey(encounter.Leg))
                    {
                        Gates.SetSignal(_signals[encounter.Leg], RaceGates.Light.Green);
                    }
                }
                else
                {
                    _signals[encounter.Leg].Transform = frame;
                }
            }
        }
    }

    private CourseEvents.Encounter RedSignal(int leg)
    {
        var encounter = _events.ForLeg(leg);
        if (encounter != null && encounter.IsSignal() && !_greenSignals.ContainsKey(leg))
        {
            return encounter;
        }
        return null;
    }

    internal int MeetingLane()
    {
        var mainLane = Math.Min(Lane, Road.RightLane);
        return mainLane > 0 ? mainLane - 1 : 1;
    }

    internal void WaitForGreen(CourseEvents.Encounter encounter, double delta)
    {
        if (encounter.Kind == CourseEvents.Kind.Finale && _signalWait == 0.0)
        {
            _signalArrivalWait += delta;
            var nearby = Math.Abs(Rival.Progress - encounter.Distance) <= 2.0;
            if (!nearby && _signalArrivalWait < SignalRivalTimeout)
            {
                return;
            }
        }
        var before = _signalWait;
        _signalWait += delta;
        if (encounter.Kind is CourseEvents.Kind.Rematch or CourseEvents.Kind.Finale)
        {
            AdvanceRematchCountdown(encounter, before);
            return;
        }
        if (before == 0.0)
        {
            Rival.Honk();
        }
        if (before < SignalHonkReply && _signalWait >= SignalHonkReply && !Input.IsActionPressed("honk"))
        {
            Audio.Play(AudioEvents.Event.Horn);
            if (Audio.Horn != null)
            {
                Cab.PlayHornReply(Audio.Horn.GetLength());
            }
        }
        if (before < SignalYellowAt && _signalWait >= SignalYellowAt)
        {
            Gates.SetSignal(_signals[encounter.Leg], RaceGates.Light.Yellow);
        }
        if (_signalWait >= SignalWaitSeconds - 0.000001)
        {
            _greenSignals[encounter.Leg] = true;
            Gates.SetSignal(_signals[encounter.Leg], RaceGates.Light.Green);
            _greenRunoutEnd = Progress + GreenRunout;
            _signalWait = 0.0;
            _signalArrivalWait = 0.0;
        }
    }

    internal void AdvanceRematchCountdown(CourseEvents.Encounter encounter, double before)
    {
        var finale = encounter.Kind == CourseEvents.Kind.Finale;
        if (before == 0.0)
        {
            Rival.Honk();
            Dashboard.SetRaceClockVisible(false);
            if (finale)
            {
                Audio.Music.StartFinale();
                Dashboard.ShowIntroCard("ФИНАЛЬНЫЙ РЫВОК");
            }
        }
        var now = _signalWait;
        var releaseAt = SignalWaitSeconds;
        if (finale)
        {
            now = Audio.Music.FinalePosition(before);
            before = _finaleTimeline;
            _finaleTimeline = now;
            releaseAt = FinaleDrop;
            var countdownStart = FinaleDrop - FinaleCountdownSeconds;
            if (now < countdownStart)
            {
                if (before < FinaleThirdCard && now >= FinaleThirdCard)
                {
                    Dashboard.ShowIntroCard("ПЕРВЫМ", Colors.Red);
                }
                else if (before < FinaleSecondCard && now >= FinaleSecondCard)
                {
                    Dashboard.ShowIntroCard("БУДЬ");
                }
                return;
            }
            if (before < countdownStart)
            {
                Dashboard.ShowIntroCard("");
            }
        }
        var count = Math.Max(0, Mathf.CeilToInt(releaseAt - now - 0.000001));
        Dashboard.ShowCountdown(count);
        Rival.Rev(0.9);
        if (before < releaseAt - 1.0 && now >= releaseAt - 1.0)
        {
            Gates.SetSignal(_signals[encounter.Leg], RaceGates.Light.Yellow);
        }
        if (count > 0)
        {
            return;
        }
        _greenSignals[encounter.Leg] = true;
        Gates.SetSignal(_signals[encounter.Leg], RaceGates.Light.Green);
        _greenRunoutEnd = Progress + GreenRunout;
        Dashboard.SetRaceClockVisible(true);
        if (finale)
        {
            Traffic.StartFinale(Road);
            Sequence.Late.StartFinale();
            _rivalHornCooldown *= Traffic.FinaleHornIntervalMultiplier;
        }
        else
        {
            Rival.TravelLane = Math.Max(0, Rival.TravelLane);
            Rival.Launch(6.5);
            Sequence.RestartAtGreen();
        }
        _signalWait = 0.0;
        _signalArrivalWait = 0.0;
    }

    private void DetectOvertake()
    {
        if (CurrentPhase != Route.Phase.Driving || _driftLeg >= 0)
        {
            return;
        }
        if (Sequence.PlatformPass.CurrentStage != PlatformPass.Stage.Off)
        {
            return;
        }
        var lead = Rival.Progress - Progress;
        if (lead >= 4.0 && lead < Road.SightLimit && !Rival.AtPlatform)
        {
            _rivalWasAhead = true;
        }
        if (!_rivalWasAhead || lead > -4.0)
        {
            return;
        }
        _rivalWasAhead = false;
        if (Rival.AtPlatform)
        {
            return;
        }
        var next = _events.ForLeg(StopIndex + 1);
        if (next == null || next.Distance - Progress - DriftClearBefore <= Road.SightLimit)
        {
            return;
        }
        if (_events.TryScheduleDrift(next.Leg, DriftChance))
        {
            _driftLeg = next.Leg;
            _driftTime = 0.0;
            Road.RefreshFrom(next, Progress);
            PlacePlatforms();
            Traffic.ReserveLeft(next.Distance - DriftClearBefore, next.Distance + DriftClearAfter, Progress);
        }
    }

    private bool UpdateDrift(double delta)
    {
        if (_driftLeg < 0)
        {
            return false;
        }
        var encounter = _events.ForLeg(_driftLeg);
        if (_driftTime >= DriftDuration)
        {
            if (Progress > encounter.Distance + DriftClearAfter)
            {
                Traffic.ReleaseLeft();
                _driftLeg = -1;
            }
            return false;
        }
        if (StopIndex < _driftLeg)
        {
            if (RedSignal(StopIndex) != null)
            {
                return false;
            }
            var followLimit = Progress - 7.0;
            if (Rival.Progress < followLimit)
            {
                var trafficLimit = Math.Max(Rival.Progress, Rival.TrafficLimit);
                Rival.Progress = Math.Min(followLimit, Math.Min(trafficLimit, Rival.Progress + Rival.CruiseSpeed * delta));
            }
            PlaceRival(delta);
            return true;
        }
        if (Progress < encounter.Distance - DriftLeadDistance)
        {
            return true;
        }
        if (_driftTime == 0.0)
        {
            Rival.Checkpoint = encounter.Leg;
            Rival.AtPlatform = false;
            Rival.TravelLane = 0;
        }
        var nextTime = Math.Min(DriftDuration, _driftTime + delta);
        var fraction = nextTime / DriftDuration;
        var offset = Rival.DriftPosition(encounter.Distance, fraction);
        var yaw = Rival.DriftAngle(fraction);
        if (!RivalContact(Cab._laneOffset, offset.Y, offset.X, yaw))
        {
            _driftTime = nextTime;
            Rival.PlaceDrift(Road, offset, yaw);
        }
        return true;
    }
}
