using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RouteSequence : Node
{
    private const double RematchHeadStartSeconds = 1.65;
    private const double LeadBeforeOrb = 45.0;

    internal RoadBlocker Blocker = new();
    internal LateRace Late = new();
    internal PlatformPass PlatformPass = new();
    private CourseEvents _events;
    private int _blockerLeg = -1;
    private double _rematchHeadStart = 0.0;

    private Route Game;

    public override void _Ready()
    {
        Game = GetParent<Route>();

        Blocker.Name = "RoadBlocker";
        AddChild(Blocker);
        AddChild(Late);
    }

    internal IEnumerable Configure(CourseEvents events)
    {
        _events = events;
        return Late.Configure(Game, events);
    }

    internal void Advance(double delta)
    {
        AdvanceBlocker(delta);
        Late.Advance(delta);
        _rematchHeadStart = Math.Max(0.0, _rematchHeadStart - delta);
    }

    internal bool RivalAssistanceAllowed()
    {
        var leg = _events.ForLeg(Game.StopIndex);
        return _rematchHeadStart == 0.0 && (leg == null || leg.Kind != CourseEvents.Kind.Blocker);
    }

    internal void RestartAtGreen()
    {
        _rematchHeadStart = RematchHeadStartSeconds;
    }

    internal double RivalLimitBeforeOrb()
    {
        var next = _events.ForLeg(Game.StopIndex + 1);
        if (next != null && next.Kind == CourseEvents.Kind.Orb && Game.StopIndex < Game._stopDistances.Count)
        {
            return Game._stopDistances[Game.StopIndex] + LeadBeforeOrb;
        }
        return double.PositiveInfinity;
    }

    internal void SyncTraffic()
    {
        var encounter = _events.ForLeg(Game.StopIndex);
        var onBlockerLeg = encounter != null && encounter.Kind == CourseEvents.Kind.Blocker;
        if (!onBlockerLeg)
        {
            Blocker.ClearAfterEvent();
        }
        Game.Traffic.SetTrafficSuppressed(onBlockerLeg, Game.Road, Game.Progress);
    }

    private void AdvanceBlocker(double delta)
    {
        var encounter = _events.ForLeg(Game.StopIndex);
        var onBlockerLeg = encounter != null && encounter.Kind == CourseEvents.Kind.Blocker;
        if (Blocker.CurrentMode == RoadBlocker.Mode.Off && onBlockerLeg && _blockerLeg != encounter.Leg && Game.Progress >= encounter.Distance - 105.0)
        {
            _blockerLeg = encounter.Leg;
            Blocker.Stage(Game.Road, Game.Traffic, Game._stopDistances[_blockerLeg], Game.Progress, Game.Cab._laneOffset, Game.Speed);
        }
        if (Blocker.CurrentMode != RoadBlocker.Mode.Off)
        {
            Blocker.Advance(delta, Game, Game._platforms[_blockerLeg].QueueTakenByRival);
            if (Blocker.CurrentMode == RoadBlocker.Mode.Off)
            {
                SyncTraffic();
            }
        }
    }
}
