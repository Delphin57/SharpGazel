using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class CourseEvents : RefCounted
{
    public enum Kind
    {
        Light,
        TurnLeft,
        TurnRight,
        Drift,
        None,
        Blocker,
        Rematch,
        Orb,
        Split,
        Finale,
    }
    private const double AnchorFraction = 0.58;
    private const double BlockerAnchorFraction = 0.30;
    private const double RematchAnchorFraction = 0.28;

    internal sealed class Encounter
    {
        internal CourseEvents.Kind Kind;
        internal int Leg;
        internal double Distance;
        internal bool DriftRolled = false;

        internal Encounter(CourseEvents.Kind type, int legIndex, double anchor)
        {
            Kind = type;
            Leg = legIndex;
            Distance = anchor;
        }

        internal bool IsSignal()
        {
            return Kind is CourseEvents.Kind.Light or CourseEvents.Kind.Rematch or CourseEvents.Kind.Finale;
        }
    }

    internal List<CourseEvents.Encounter> Encounters = [];
    private RandomNumberGenerator _rng = new();

    internal void Build(List<float> stopDistances, long seedValue, Godot.Collections.Array<CourseEvents.Kind> sequence = null, double finishDistance = 0.0)
    {
        sequence ??= [];
        _rng.Seed = unchecked((ulong)seedValue);
        Encounters.Clear();
        var from = 0.0;
        for (int index = 0; index < stopDistances.Count; index++)
        {
            double to = stopDistances[index];
            CourseEvents.Kind kind = index < sequence.Count ? sequence[index] : CourseEvents.Kind.None;
            var fraction = AnchorFraction;
            switch (kind)
            {
                case CourseEvents.Kind.Blocker:
                {
                    fraction = BlockerAnchorFraction;
                    break;
                }
                case CourseEvents.Kind.Rematch:
                {
                    fraction = RematchAnchorFraction;
                    break;
                }
            }
            Encounters.Add(new CourseEvents.Encounter(kind, index, Mathf.Lerp(from, to, fraction)));
            from = to;
        }
        if (finishDistance > from && sequence.Count > stopDistances.Count && sequence[stopDistances.Count] == CourseEvents.Kind.Finale)
        {
            Encounters.Add(new CourseEvents.Encounter(CourseEvents.Kind.Finale, stopDistances.Count, from + 118.0));
        }
    }

    internal CourseEvents.Encounter ForLeg(int index)
    {
        if (index < 0 || index >= Encounters.Count)
        {
            return null;
        }
        return Encounters[index];
    }

    internal bool TryScheduleDrift(int index, double chance)
    {
        var encounter = ForLeg(index);
        if (encounter == null || encounter.DriftRolled || encounter.Kind is not (CourseEvents.Kind.Light or CourseEvents.Kind.TurnLeft or CourseEvents.Kind.TurnRight))
        {
            return false;
        }
        encounter.DriftRolled = true;
        if (chance <= 0.0 || chance < 1.0 && _rng.Randf() >= chance)
        {
            return false;
        }
        encounter.Kind = CourseEvents.Kind.Drift;
        return true;
    }
}
