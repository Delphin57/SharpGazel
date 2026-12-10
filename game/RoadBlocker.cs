using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RoadBlocker : Node3D
{
    private static readonly PackedScene CarModel = GD.Load<PackedScene>("res://new_models/carr4 (2).fbx");

    public enum Mode
    {
        Off,
        Approach,
        Blocking,
        Clearing,
    }

    private const double SlowSpeed = 65.0 / 3.6;
    private const double FastSpeed = 86.0 / 3.6;
    private const double PacePeriod = 11.0;
    private const double FreeCruiseSpeed = 74.0 / 3.6;
    private const double ClearSpeed = 34.0;
    private const double FollowDelay = 0.48;
    private const double EngageGap = 31.0;
    private const double MinEngagement = 2.4;
    private const double ReactionSeconds = 0.75;
    private const double FollowBuffer = 0.32;
    internal const double FollowComfort = 0.20;
    private const double MinDistanceScale = 1.0 - Road.RoadEdge / Road.TurnRadius;
    private const double ClearMergeSeconds = 1.0;
    private const double RivalMergeGap = 13.0;
    private const double RivalLookahead = 1.35;
    private const double LateralTrackRate = 1.5 * Road.LaneWidth / Cab.DefaultLaneShiftSeconds;

    internal RoadBlocker.Mode CurrentMode = RoadBlocker.Mode.Off;
    internal double Progress = 0.0;
    internal double Lateral = 0.0;
    internal double Speed = 0.0;
    internal double PlayerFreeSpeed = 0.0;
    internal double HalfLength = 0.0;
    private int ReactionCount = 0;
    private double _end = 0.0;
    private double _engagementTime = 0.0;
    private double _exitFrom = 0.0;
    private double _exitTime = 0.0;
    private double _reactionLeft = 0.0;
    private List<Vector2> _deferredMotion = [];
    private double _followSpeed = 0.0;
    private double _followLateral = 0.0;
    private AudioStreamPlayer3D _horn;
    private WheelRig _wheels = new();

    public override void _Ready()
    {
        var model = ModelParts.VehicleModel(this, CarModel, 0.76);
        _horn = AudioEvents.SpatialHorn(model, 1.0, -2.0);
        var bounds = ModelParts.ModelBounds(model);
        HalfLength = bounds.Size.Z * 0.5;
        foreach (Node child in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = child as MeshInstance3D;
            if (mesh.Mesh.GetSurfaceCount() > 1)
            {
                ModelParts.Paint(mesh, 0, new Color("d8a139"));
                ModelParts.Paint(mesh, 1, new Color("e9debd"));
            }
            else
            {
                ModelParts.Paint(mesh, 0, new Color("36332b"));
            }
        }
        _wheels.Bind(model);
        Hide();
    }

    internal void Stage(Road road, Traffic traffic, double end, double playerProgress, double playerLateral, double playerSpeed)
    {
        _end = end;
        Progress = playerProgress + Road.SightLimit + 8.0;
        Lateral = RoadLateral(playerLateral);
        Speed = 5.0;
        PlayerFreeSpeed = playerSpeed;
        CurrentMode = RoadBlocker.Mode.Approach;
        ReactionCount = 0;
        _reactionLeft = 0.0;
        _engagementTime = 0.0;
        _deferredMotion.Clear();
        _followLateral = Lateral;
        _followSpeed = playerSpeed;
        Place(road, traffic);
        Show();
    }

    internal void Advance(double delta, Route game, bool queueTaken)
    {
        if (CurrentMode == RoadBlocker.Mode.Off)
        {
            return;
        }
        _deferredMotion.Add(new Vector2((float)RoadLateral(game.Cab._laneOffset), (float)PlayerFreeSpeed));
        if (_deferredMotion.Count > Math.Max(1, Mathf.RoundToInt(FollowDelay / delta)))
        {
            Vector2 delayed = _deferredMotion.PopFront();
            _followLateral = delayed.X;
            _followSpeed = delayed.Y;
        }
        double gap = Progress - game.Progress;
        var rival = game.Rival;
        double rivalGap = Progress - rival.Progress;
        bool rivalVisible = rival.Visible && !game.Sequence.PlatformPass.IsFadingOrHidden();
        if (rivalVisible && CurrentMode != RoadBlocker.Mode.Clearing)
        {
            double closingSpeed = Math.Max(0.0, rival.CurrentSpeed() - Speed);
            var reach = RivalMergeGap + closingSpeed * RivalLookahead;
            double separation = Math.Min(Math.Abs(Lateral - rival.Lateral), Math.Abs(_followLateral - rival.Lateral));
            if (rivalGap >= -RivalMergeGap && rivalGap < reach && separation < Traffic.RivalLateralClearance)
            {
                ClearAfterEvent();
            }
        }
        if (CurrentMode == RoadBlocker.Mode.Approach && gap <= EngageGap)
        {
            CurrentMode = RoadBlocker.Mode.Blocking;
        }
        if (CurrentMode == RoadBlocker.Mode.Blocking)
        {
            _engagementTime += delta;
            if (_engagementTime >= MinEngagement && (queueTaken || game.Progress >= _end - 15.0))
            {
                ClearAfterEvent();
            }
        }
        _reactionLeft = Math.Max(0.0, _reactionLeft - delta);
        var nextX = _followLateral;
        var requestedSpeed = 7.0;
        if (CurrentMode == RoadBlocker.Mode.Blocking)
        {
            var phase = Mathf.PosMod(_engagementTime, PacePeriod);
            var surge = Mathf.SmoothStep(2.6, 4.0, phase) * (1.0 - Mathf.SmoothStep(5.8, 7.2, phase));
            var pace = Mathf.Lerp(SlowSpeed, FastSpeed, surge);
            var paceAtPedals = pace + Math.Min(0.0, _followSpeed - FreeCruiseSpeed);
            var pullAhead = 2.4 * _reactionLeft / ReactionSeconds;
            var leashSpeed = _followSpeed + (EngageGap + 3.0 - gap) * 0.65;
            requestedSpeed = Math.Max(0.0, Math.Min(paceAtPedals + pullAhead, leashSpeed));
        }
        else if (CurrentMode == RoadBlocker.Mode.Clearing)
        {
            var leftEdge = Road.LaneCenter(0);
            requestedSpeed = Math.Abs(Lateral - leftEdge) < 0.08 ? ClearSpeed : Math.Max(Speed, FreeCruiseSpeed);
            _exitTime = Math.Min(ClearMergeSeconds, _exitTime + delta);
            nextX = Mathf.Lerp(_exitFrom, leftEdge, Mathf.SmoothStep(0.0, ClearMergeSeconds, _exitTime));
        }
        var nextLateral = Mathf.MoveToward(Lateral, nextX, LateralTrackRate * delta);
        double beforeSeparation = Math.Abs(Lateral - rival.Lateral);
        double afterSeparation = Math.Abs(nextLateral - rival.Lateral);
        var entersRivalLane = afterSeparation < Math.Min(beforeSeparation, Traffic.RivalLateralClearance);
        if (rivalVisible && entersRivalLane && Math.Abs(rivalGap) < RivalMergeGap)
        {
            nextLateral = Lateral;
        }
        double limit = game.Traffic.FrontLimit(Progress, Lateral);
        if (rivalVisible && rival.Progress > Progress && Math.Min(beforeSeparation, afterSeparation) < Traffic.RivalLateralClearance)
        {
            double room = rival.Progress - Progress - Traffic.CarSpacing;
            requestedSpeed = Math.Min(requestedSpeed, rival.CurrentSpeed() + Math.Max(0.0, room) * 0.85);
            limit = Math.Min(limit, rival.Progress - HalfLength - rival.HalfLength - 0.4);
        }
        double acceleration = CurrentMode == RoadBlocker.Mode.Clearing || requestedSpeed < Speed ? 6.0 : 3.4;
        Speed = Mathf.MoveToward(Speed, requestedSpeed, acceleration * delta);
        var step = Math.Max(0.0, Math.Min(Speed * delta, limit - Progress));
        Progress += step;
        _wheels.Roll(step);
        Speed = step / delta;
        if (game.Traffic.CanMerge(Progress, nextLateral, Lateral))
        {
            Lateral = nextLateral;
        }
        if (CurrentMode == RoadBlocker.Mode.Clearing && Math.Abs(game.Progress - Progress) > Road.BuildAhead)
        {
            CurrentMode = RoadBlocker.Mode.Off;
            Hide();
            game.Traffic.TrackBlocker(double.PositiveInfinity, double.PositiveInfinity);
            return;
        }
        Place(game.Road, game.Traffic);
    }

    internal bool Challenge(double driverProgress, double driverLateral, double frontLength)
    {
        var gap = Progress - driverProgress;
        if (CurrentMode != RoadBlocker.Mode.Blocking || gap < 0.0 || gap > frontLength + HalfLength + 9.0 || Math.Abs(Lateral - RoadLateral(driverLateral)) >= Traffic.RivalLateralClearance)
        {
            return false;
        }
        ReactionCount += 1;
        if (_reactionLeft == 0.0 && !_horn.Playing)
        {
            AudioEvents.PlayEffect(_horn);
        }
        _reactionLeft = ReactionSeconds;
        return true;
    }

    internal double PlayerLimit(double playerProgress, double playerLateral, Road road)
    {
        if (CurrentMode == RoadBlocker.Mode.Off || Progress < playerProgress)
        {
            return double.PositiveInfinity;
        }
        if (CurrentMode == RoadBlocker.Mode.Blocking || Math.Abs(Lateral - playerLateral) < Traffic.RivalLateralClearance)
        {
            var clearance = Cab.FrontLength + HalfLength + FollowBuffer;
            var pathX = RoadLateral((playerLateral + Lateral) * 0.5);
            var front = road.Sample(Progress, pathX).Origin;
            var near = clearance;
            if (front.DistanceTo(road.Sample(Progress - near, pathX).Origin) >= clearance - 0.001)
            {
                return Progress - near;
            }
            // Measure across the bend so the safe gap grows smoothly as the leader enters it.
            var far = clearance / MinDistanceScale;
            for (int sample = 0; sample < 9; sample++)
            {
                var middle = (near + far) * 0.5;
                if (front.DistanceTo(road.Sample(Progress - middle, pathX).Origin) < clearance)
                {
                    near = middle;
                }
                else
                {
                    far = middle;
                }
            }
            return Progress - far;
        }
        return double.PositiveInfinity;
    }

    private double RoadLateral(double at)
    {
        return Math.Clamp(at, Road.LaneCenter(0), Road.LaneCenter(Road.RightLane));
    }

    internal bool BlocksPlayerMerge(double playerProgress, double fromX, double toX)
    {
        if (!EntersLane(fromX, toX))
        {
            return false;
        }
        var gap = Progress - playerProgress;
        return !Cab.HasMergeClearance(gap, gap, HalfLength);
    }

    internal void ClearAfterEvent()
    {
        if (CurrentMode == RoadBlocker.Mode.Approach || CurrentMode == RoadBlocker.Mode.Blocking)
        {
            CurrentMode = RoadBlocker.Mode.Clearing;
            _exitFrom = Lateral;
            _exitTime = 0.0;
        }
    }

    internal void GiveWayOnDeparture(double playerProgress, double laneX)
    {
        var gap = Progress - playerProgress;
        if (Math.Abs(Lateral - laneX) < Traffic.RivalLateralClearance && !Cab.HasMergeClearance(gap, gap, HalfLength))
        {
            ClearAfterEvent();
        }
    }

    internal bool BlocksRivalMerge(double rivalProgress, double fromX, double toX)
    {
        return EntersLane(fromX, toX) && Math.Abs(Progress - rivalProgress) < RivalMergeGap;
    }

    internal bool EntersLane(double fromX, double toX)
    {
        return CurrentMode != RoadBlocker.Mode.Off && Math.Abs(toX - Lateral) < Traffic.RivalLateralClearance && Math.Abs(fromX - Lateral) >= Traffic.RivalLateralClearance;
    }

    internal void Place(Road road, Traffic traffic)
    {
        Transform = road.Sample(Progress, Lateral);
        traffic.TrackBlocker(Progress, Lateral);
    }
}
