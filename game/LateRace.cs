using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class LateRace : Node3D
{
    private static readonly PackedScene OrbModel = GD.Load<PackedScene>("res://new_models/models1/nlo.fbx");
    private static readonly Shader OrbBeam = GD.Load<Shader>("res://game/orb_beam.gdshader");

    internal const double OrbSpeed = 32.0;
    private const double OrbAhead = 18.0;
    private const double OrbHeight = 8.6;
    private const double OrbRadius = 3.65;
    private const double OrbAscent = 12.0;
    private const double OrbTransitionSeconds = 1.15;
    private const double OrbExitDistance = 92.0;
    private const double BeamRadius = 9.0;
    private const double BeamHeight = 6.4;
    private const double SplitSpeed = 18.0;
    private const double SplitSeconds = 1.15;
    private const double SplitMergeDistance = 82.0;
    private const double SplitEntryDistance = 24.0;
    private const double SplitViewGap = 41.0;
    internal const double FinalSprint = 1120.0;
    private const double FinalStretch = 200.0;
    private const double FinalMargin = 4.0;
    private const double FinalMinPace = 70.0 / 3.6;
    internal const double FinalSpeed = 150.0 / 3.6;
    private const double RocketDeployGap = 7.0;
    private const double RocketPassSpeed = 195.0 / 3.6;
    private const double RocketAcceleration = 16.0;
    private const double RocketLead = 16.0;
    private const double RocketExhaustCutoffDistance = 120.0;
    private const double ThrottleGrace = 2.0;

    private Route Game;
    internal CourseEvents Events;
    internal bool OrbActive = false;
    internal bool SplitActive = false;
    internal double FinalTime = -1.0;
    private Node3D _orb;
    private MeshInstance3D _beam;
    private Node3D _orbVisual;
    private MeshInstance3D _orbMesh;
    private StandardMaterial3D _orbMaterial;
    private StandardMaterial3D _orbFadeMaterial;
    private bool _orbOpaque = true;
    private double _orbTransition = 0.0;
    private ShaderMaterial _beamMaterial;
    private OmniLight3D _beamLight;
    private List<Rival> _clones = [];
    private int _splitLeg = -1;
    private double _splitOrigin = 0.0;
    private double _splitTime = 0.0;
    private bool _splitPlayed = false;
    private bool _splitRepositioned = false;
    private int _finalLaneDirection = -1;
    private double _finalLaneWait = 0.0;
    private bool _rocketsDeployed = false;
    private bool _rocketPassing = false;
    private double _throttleReleased = 0.0;

    internal IEnumerable Configure(Route route, CourseEvents schedule)
    {
        Game = route;
        Events = schedule;
        foreach (CourseEvents.Encounter encounter in Events.Encounters)
        {
            if (encounter.Kind == CourseEvents.Kind.Split)
            {
                _splitLeg = encounter.Leg;
            }
        }
        BuildOrb();
        yield return null;
        if (_splitLeg >= 0)
        {
            for (int index = 0; index < Road.LaneCount - 1; index++)
            {
                var clone = new Rival();
                clone.Hide();
                AddChild(clone);
                clone.SetProcess(false);
                _clones.Add(clone);
                yield return null;
            }
        }
        if (Events.Encounters.Any(encounter => encounter.Kind == CourseEvents.Kind.Finale))
        {
            Game.Rival.PrepareRockets();
            yield return null;
        }
    }

    internal void PreviewOrb(Vector3 position, bool opaque)
    {
        _orb.GlobalPosition = position;
        ApplyOrbVisuals(opaque ? 1.0 : 0.8, opaque);
        _orb.Show();
    }

    internal void EndOrbPreview()
    {
        _orb.Hide();
        _orb.Position = Vector3.Zero;
        ApplyOrbVisuals(1.0, true);
    }

    internal static double FinaleImpactLoss(double speed)
    {
        var kmh = speed * 3.6;
        var below120 = Math.Clamp(Mathf.InverseLerp(100.0, 120.0, kmh), 0.0, 1.0);
        var above120 = Math.Clamp(Mathf.InverseLerp(120.0, 150.0, kmh), 0.0, 1.0);
        return (5.0 * below120 + 10.0 * above120) / 3.6;
    }

    internal void Advance(double delta)
    {
        int leg = Game.StopIndex;
        var current = Events.ForLeg(leg);
        double legStart = leg > 0 ? Game._stopDistances[leg - 1] : 0.0;
        OrbActive = current != null && current.Kind == CourseEvents.Kind.Orb && leg < Game._stopDistances.Count;
        OrbActive = OrbActive && Game.Progress >= legStart + 30.0 && Game.Progress < Game._stopDistances[leg] - OrbExitDistance;
        _orbTransition = Mathf.MoveToward(_orbTransition, OrbActive ? 1.0 : 0.0, delta / OrbTransitionSeconds);
        var wasVisible = _orb.Visible;
        _orb.Visible = _orbTransition > 0.0;
        if (_orb.Visible)
        {
            if (!wasVisible)
            {
                Game.Audio.Play(AudioEvents.Event.OrbAppear);
            }
            var opacity = Mathf.SmoothStep(0.0, 1.0, _orbTransition);
            _orb.GlobalPosition = Game.Road.Sample(Game.Progress + OrbAhead).Origin;
            _orbVisual.RotateY((float)(delta * 2.4));
            ApplyOrbVisuals(opacity, _orbTransition == 1.0);
        }
        var beamActive = OrbActive && _orbTransition >= 0.92;
        Game.Traffic.AbsorbInBeam(delta, _orb.GlobalPosition, beamActive ? BeamRadius : 0.0, _orbVisual.GlobalPosition, Game.Road, Game.Progress);

        if (FinalTime >= 0.0)
        {
            FinalTime += delta;
        }
    }

    internal double PlayerLimit()
    {
        if (!SplitActive)
        {
            return double.PositiveInfinity;
        }
        double marker = Game._stopDistances[_splitLeg];
        if (Game.Rival.Progress < marker - SplitMergeDistance)
        {
            return Game.Rival.Progress - 15.0;
        }
        // Once the formation starts merging, only copies still occupying the player's lane affect it.
        double playerX = Game.Cab._laneOffset;
        var limit = double.PositiveInfinity;
        foreach (Rival clone in _clones)
        {
            if (clone.Visible && clone.Progress >= Game.Progress && Game.RivalOverlapsLaterally(playerX, clone.Lateral, 0.0))
            {
                double clearance = Game.RivalLongitudinalClearance(true, playerX, clone.Lateral, 0.0);
                limit = Math.Min(limit, clone.Progress - clearance);
            }
        }
        return limit;
    }

    internal bool ClaimsPlatform(int stop)
    {
        return stop == _splitLeg && (!_splitPlayed || SplitActive);
    }

    internal bool AdvanceRival(double delta)
    {
        if (SplitActive)
        {
            AdvanceSplit(delta);
            return true;
        }
        if (Game.StopIndex == _splitLeg && !_splitPlayed)
        {
            return ApproachSplit(delta);
        }
        if (FinalTime < 0.0)
        {
            return false;
        }
        TrackFinaleThrottle(delta);
        if (Game._rivalCatchingUp && !_rocketsDeployed)
        {
            return false;
        }
        double gap = Game.Progress - Game.Rival.Progress;
        if (!_rocketsDeployed && Game.CurrentPhase == Route.Phase.Driving && Game.Rival.Time < 0.0 && gap >= RocketDeployGap)
        {
            _rocketsDeployed = true;
            _rocketPassing = true;
            Game.Rival.DeployRockets();
        }
        PaceFinale(delta);
        return true;
    }

    private void TrackFinaleThrottle(double delta)
    {
        if (FinalTime == 0.0 || _throttleReleased >= ThrottleGrace)
        {
            return;
        }
        var drivingTime = delta;
        if (Game.FinishTime >= 0.0)
        {
            drivingTime = Math.Clamp(Game.FinishTime - (Game.Elapsed - delta), 0.0, delta);
        }
        if (drivingTime == 0.0)
        {
            return;
        }
        if (Input.IsActionPressed("accelerate") && !Input.IsActionPressed("decelerate"))
        {
            _throttleReleased = 0.0;
        }
        else
        {
            _throttleReleased += drivingTime;
            if (_throttleReleased >= ThrottleGrace - 0.000001)
            {
                _throttleReleased = ThrottleGrace;
            }
        }
    }

    private bool ApproachSplit(double delta)
    {
        Rival rival = Game.Rival;
        double start = _splitLeg > 0 ? Game._stopDistances[_splitLeg - 1] : 0.0;
        double marker = Game._stopDistances[_splitLeg];
        double gap = rival.Progress - Game.Progress;
        bool ready = Game.Progress >= start + SplitEntryDistance;
        if (ready && gap >= 12.0 && gap <= SplitViewGap && !rival.AtPlatform)
        {
            StartSplit();
            return true;
        }
        if (!_splitRepositioned && (gap < -36.0 || gap > Road.SightLimit + 18.0))
        {
            var lane = SplitPassingLane();
            double startAhead = Game.Progress + Road.SightLimit + 10.0;
            while (startAhead < marker - 100.0 && Game.Road.Sample(startAhead).Origin.DistanceTo(Game.Cab.GlobalPosition) < Road.SightLimit)
            {
                startAhead += 12.0;
            }
            rival.Progress = Math.Min(startAhead, marker - SplitMergeDistance - 24.0);
            rival.AtPlatform = false;
            rival.TravelLane = lane;
            rival.Lateral = Road.LaneCenter(lane);
            rival.Launch(7.0);
            rival.PlaceOnRoad(Game.Road, 0.0);
            _splitRepositioned = true;
            return true;
        }
        if (gap > SplitViewGap)
        {
            double entryPace = Math.Min(7.0, Game.Speed * 0.42);
            rival.Progress += entryPace * delta;
            rival.Launch(entryPace);
            rival.PlaceOnRoad(Game.Road, delta);
            return true;
        }
        if (!ready || rival.AtPlatform)
        {
            return false;
        }
        rival.TravelLane = SplitPassingLane();
        double pace = Math.Max(Rival.CruiseSpeed + 8.0, Game.Speed + 9.0);
        double next = rival.Progress + pace * delta;
        var nextX = rival.NextLateral(delta);
        if (Game.RivalContact(Game.Cab._laneOffset, next, nextX, 0.0))
        {
            next = rival.Progress;
        }
        double room = Game.Traffic.RivalLimit(rival.Progress, rival.Lateral);
        var before = rival.Progress;
        rival.Progress = Math.Max(before, Math.Min(next, room));
        rival.Launch((rival.Progress - before) / delta);
        Game.PlaceRival(delta);
        return true;
    }

    private int SplitPassingLane()
    {
        return Game.Lane <= 1 ? Road.RightLane : 0;
    }

    internal void StartFinale()
    {
        FinalTime = 0.0;
        Game.Rival.StartFinale();
        Game.Rival.AtPlatform = false;
        Game.Rival.TravelLane = Game.MeetingLane();
        Game.Rival.Launch(FinalMinPace);
        _finalLaneWait = 1.8;
        Game.Cab.LaneShiftSeconds = Cab.FinaleLaneShiftSeconds;
    }

    private void StartSplit()
    {
        SplitActive = true;
        _splitPlayed = true;
        _splitTime = 0.0;
        _splitOrigin = Game.Rival.Lateral;
        var rivalLane = Math.Clamp(Game.Rival.TravelLane, 0, Road.RightLane);
        Game.Rival.Checkpoint = _splitLeg;
        Game.Rival.AtPlatform = false;
        Game.Rival.TravelLane = rivalLane;
        var cloneIndex = 0;
        for (int lane = 0; lane < Road.LaneCount; lane++)
        {
            if (lane == rivalLane)
            {
                continue;
            }
            var clone = _clones[cloneIndex++];
            clone.TravelLane = lane;
            clone.Lateral = _splitOrigin;
            clone.Progress = Game.Rival.Progress;
            clone.PlaceOnRoad(Game.Road, 0.0);
            clone.Show();
            clone.SetProcess(true);
        }
    }

    private void AdvanceSplit(double delta)
    {
        _splitTime += delta;
        double marker = Game._stopDistances[_splitLeg];
        var speed = Math.Min(SplitSpeed, Math.Max(4.0, Math.Sqrt(8.0 * Math.Max(0.0, marker - Game.Rival.Progress))));
        Game.Rival.Progress = Math.Min(marker, Game.Rival.Progress + speed * delta);
        var spread = Mathf.SmoothStep(0.0, SplitSeconds, _splitTime);
        var join = Mathf.SmoothStep(marker - SplitMergeDistance, marker - 13.0, Game.Rival.Progress);
        Game.Traffic.ClearCorridor(Game.Rival.Progress - 9.0, Game.Rival.Progress + 12.0, Game.Progress, Game.Road);
        PoseSplitVehicle(Game.Rival, spread, join, speed);
        foreach (Rival clone in _clones)
        {
            clone.Progress = Game.Rival.Progress - 2.2 * Math.Sin(Math.PI * spread * (1.0 - join));
            PoseSplitVehicle(clone, spread, join, speed);
            clone.Scale = Vector3.One * (float)Mathf.Lerp(1.0, 0.52, join);
            clone.Visible = join < 0.98;
        }
        if (Game.Rival.Progress >= marker)
        {
            int waiting = Game._platforms[_splitLeg].WaitingCount();
            Game.Rival.CollectAt(marker, Game.PointsPerPassenger, waiting);
            SplitActive = false;
            foreach (Rival clone in _clones)
            {
                clone.QueueFree();
            }
            _clones.Clear();
        }
    }

    internal void PoseSplitVehicle(Rival vehicle, double spread, double join, double speed)
    {
        var laneX = Mathf.Lerp(_splitOrigin, Road.LaneCenter(vehicle.TravelLane), spread);
        vehicle.Lateral = Mathf.Lerp(laneX, Road.ParkingX, join);
        vehicle.Launch(speed);
        vehicle.PlaceOnRoad(Game.Road, 0.0);
    }

    private void PaceFinale(double delta)
    {
        Rival rival = Game.Rival;
        var previous = rival.Progress;
        double remaining = Game._finishDistance - Game.Progress;
        double gap = rival.Progress - Game.Progress;
        var finalStretch = remaining <= FinalStretch;
        var lostThrottle = _throttleReleased >= ThrottleGrace;
        if (rival.Time >= 0.0)
        {
            var rolloutSpeed = Mathf.MoveToward(rival.CurrentSpeed(), Rival.CruiseSpeed, Rival.DefaultAcceleration * delta);
            rival.Progress = Math.Min(rival.Progress + rolloutSpeed * delta, Game._finishDistance + 85.0);
        }
        else
        {
            _rocketPassing = _rocketPassing && gap < RocketLead;
            if (remaining <= RocketExhaustCutoffDistance && _rocketsDeployed && !_rocketPassing && !lostThrottle)
            {
                rival.StopRocketExhaust();
            }
            double targetGap = _rocketsDeployed ? RocketLead : Math.Sin(FinalTime * 0.62) * 8.5;
            targetGap = Mathf.Lerp(-FinalMargin, targetGap, Mathf.SmoothStep(25.0, FinalStretch, remaining));
            var release = Mathf.SmoothStep(0.0, ThrottleGrace, _throttleReleased);
            targetGap = Mathf.Lerp(targetGap, RocketLead, release);
            var powered = _rocketsDeployed || lostThrottle;
            double speedLimit = powered ? RocketPassSpeed : FinalSpeed;
            var pace = Math.Clamp(Game.Speed + (targetGap - gap) * 1.8, FinalMinPace, speedLimit);
            if (_rocketPassing)
            {
                pace = RocketPassSpeed;
            }
            if (_throttleReleased > 0.0 && !lostThrottle)
            {
                // Ease toward the gate while the player can still get back on the gas.
                var decisionTime = ThrottleGrace - _throttleReleased + delta;
                double distanceToGate = Game._finishDistance - rival.Progress;
                pace = Math.Min(pace, distanceToGate / decisionTime);
            }
            var speed = Math.Min(pace, rival.CurrentSpeed() + Rival.DefaultAcceleration * delta);
            if (powered)
            {
                speed = Mathf.MoveToward(rival.CurrentSpeed(), pace, RocketAcceleration * delta);
            }
            rival.Progress += speed * delta;
        }
        if (previous < Game.Progress && Game.RivalOverlapsLaterally(Game.Cab._laneOffset, rival.Lateral, 0.0))
        {
            double clearance = Game.RivalLongitudinalClearance(false, Game.Cab._laneOffset, rival.Lateral, 0.0);
            rival.Progress = Math.Min(rival.Progress, Math.Max(previous, Game.Progress - clearance));
        }
        rival.Launch(Math.Max(0.0, rival.Progress - previous) / delta);
        // A short lift can bring the rival level at the gate while the two-second window is still open.
        bool playerAlreadyFinished = Game.FinishTime >= 0.0 && Game.FinishTime <= Game.Elapsed - delta;
        if (rival.Time < 0.0 && !lostThrottle && !playerAlreadyFinished)
        {
            rival.Progress = Math.Min(rival.Progress, Game._finishDistance - 0.02);
        }
        if (rival.Time < 0.0 && rival.Progress >= Game._finishDistance)
        {
            var crossing = Math.Clamp((Game._finishDistance - previous) / Math.Max(0.001, rival.Progress - previous), 0.0, 1.0);
            rival.Time = Game.Elapsed - delta + crossing * delta;
        }
        _finalLaneWait = Math.Max(0.0, _finalLaneWait - delta);
        if (_rocketsDeployed)
        {
            if (Math.Abs(rival.TravelLane - Math.Min(Game.Lane, Road.RightLane)) != 1)
            {
                rival.TravelLane = Game.MeetingLane();
            }
        }
        else if (rival.TravelLane == Game.Lane && (finalStretch || Math.Abs(gap) < 16.0))
        {
            rival.TravelLane = Game.MeetingLane();
        }
        else if (!finalStretch && _finalLaneWait == 0.0 && Math.Abs(rival.Lateral - Road.LaneCenter(rival.TravelLane)) < 0.05)
        {
            foreach (int direction in new int[] { _finalLaneDirection, -_finalLaneDirection })
            {
                int target = rival.TravelLane + direction;
                if (target < 0 || target >= Road.LaneCount)
                {
                    continue;
                }
                if (target == Game.Lane && Math.Abs(Game.Progress - rival.Progress) < 15.0)
                {
                    continue;
                }
                rival.TravelLane = target;
                _finalLaneDirection = direction;
                _finalLaneWait = 2.4;
                break;
            }
        }
        Game.PlaceRival(delta);
        Game.HonkRival(delta);
        int hits = Game.Traffic.ScatterInPath(rival.Progress, rival.Lateral, rival.HalfLength, rival.HalfWidth, rival, rival.HalfLength);
        if (hits > 0)
        {
            var impactSpeed = rival.CurrentSpeed();
            rival.Launch(Math.Max(0.0, impactSpeed - FinaleImpactLoss(impactSpeed) * hits));
            Game.Audio.Play(AudioEvents.Event.Collision);
        }
    }

    private void BuildOrb()
    {
        _orb = new Node3D();
        _orb.Name = "TrafficOrb";
        AddChild(_orb);
        _orbVisual = new Node3D();
        _orbVisual.Position = _orbVisual.Position with { Y = (float)OrbHeight };
        _orb.AddChild(_orbVisual);
        var model = OrbModel.Instantiate() as Node3D;
        _orbVisual.AddChild(model);
        _orbMesh = model.GetNode<MeshInstance3D>("Icosphere");
        var bounds = ModelParts.ModelBounds(model);
        model.Scale = Vector3.One * (float)(2.0 * OrbRadius / bounds.Size.Y);
        _orbMaterial = ModelParts.Paint(_orbMesh, 0, new Color("322353"));
        _orbFadeMaterial = (StandardMaterial3D)_orbMaterial.Duplicate();
        _orbFadeMaterial.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        _beam = new MeshInstance3D();
        _beam.Name = "TractorBeam";
        _beam.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        var cone = new CylinderMesh();
        cone.Height = 1.0f;
        cone.BottomRadius = (float)BeamRadius;
        cone.TopRadius = 0.7f;
        cone.RadialSegments = 24;
        cone.CapBottom = false;
        cone.CapTop = false;
        _beam.Mesh = cone;
        _beamMaterial = new ShaderMaterial();
        _beamMaterial.Shader = OrbBeam;
        _beam.MaterialOverride = _beamMaterial;
        _orb.AddChild(_beam);
        _beamLight = new OmniLight3D();
        _beamLight.Position = _beamLight.Position with { Y = 3.0f };
        _beamLight.LightColor = new Color("a98bff");
        _beamLight.LightEnergy = 1.3f;
        _beamLight.OmniRange = (float)(BeamRadius * 1.5);
        _orb.AddChild(_beamLight);
        _orb.Hide();
    }

    private void ApplyOrbVisuals(double opacity, bool opaque)
    {
        if (_orbOpaque != opaque)
        {
            _orbMesh.SetSurfaceOverrideMaterial(0, opaque ? _orbMaterial : _orbFadeMaterial);
            _orbOpaque = opaque;
        }
        if (!opaque)
            _orbFadeMaterial.AlbedoColor = _orbFadeMaterial.AlbedoColor with { A = (float)opacity };

        double lift = (1.0 - opacity) * OrbAscent;
        _orbVisual.Position = _orbVisual.Position with { Y = (float)(OrbHeight + lift) };
        _beamMaterial.SetShaderParameter("strength", opacity);
        _beam.Scale = _beam.Scale with { Y = (float)(BeamHeight + lift) };
        _beam.Position = _beam.Position with { Y = _beam.Scale.Y * 0.5f + 0.05f };
        _beamLight.LightEnergy = (float)(1.3 * opacity);
    }
}
