using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class SidewalkWalkers : Node3D
{
    private const double Spacing = 40.0;
    private const double PathOffset = 2.95;
    internal const double TurnRadius = 0.55;
    private const double TurnArc = Math.PI * TurnRadius;
    private const double StopClearance = 18.0;
    private const double BranchClearance = 10.0;

    internal sealed class Walker
    {
        internal double Phase;
        internal int Variant;
        internal double Height;
        internal Passenger Person;
    }

    internal sealed class Path
    {
        internal double Start;
        internal double End;
        internal int Side;
        internal double Speed;
        internal double Length;
        internal double LoopLength;
        internal List<Walker> Walkers = [];
    }

    private Road _road;
    private List<SidewalkWalkers.Path> _paths = [];
    private double _elapsed = 0.0;
    private double _progress = 0.0;

    public override void _Ready()
    {
        _road = GetParent<Road>();
    }

    internal void Configure(double start, double end, List<float> stops, List<float> branches)
    {
        foreach (Node child in GetChildren())
        {
            child.QueueFree();
        }
        _paths.Clear();
        _elapsed = 0.0;
        BuildPaths(start, end, -1, branches, BranchClearance);
        BuildPaths(start, end, 1, stops, StopClearance);
    }

    internal void Follow(double progress)
    {
        _progress = progress;
    }

    internal void BuildPaths(double start, double end, int side, List<float> gaps, double clearance)
    {
        var cursor = start;
        foreach (float gap in gaps)
        {
            AddPath(cursor, Math.Min(end, gap - clearance), side);
            cursor = Math.Max(cursor, gap + clearance);
        }
        AddPath(cursor, end, side);
    }

    private void AddPath(double start, double end, int side)
    {
        var length = end - start;
        if (length < 25.0)
        {
            return;
        }
        var path = new SidewalkWalkers.Path();
        path.Start = start;
        path.End = end;
        path.Side = side;
        path.Length = length;
        path.LoopLength = 2.0 * (path.Length + TurnArc);
        var rng = new RandomNumberGenerator();
        var seedValue = Mathf.RoundToInt(start * 10.0) * 137 + side * 251;
        rng.Seed = (ulong)Mathf.PosMod(seedValue, 2147483647);
        path.Speed = rng.RandfRange(1.13f, 1.42f);
        var count = Math.Max(2, Mathf.RoundToInt(path.LoopLength / Spacing));
        var interval = path.LoopLength / count;
        double phaseShift = rng.RandfRange(0.0f, (float)interval);
        for (int index = 0; index < count; index++)
        {
            var walker = new SidewalkWalkers.Walker();
            walker.Phase = phaseShift + (index + rng.RandfRange(-0.2f, 0.2f)) * interval;
            walker.Variant = rng.RandiRange(0, Passenger.Models.Count - 1);
            walker.Height = rng.RandfRange(1.60f, 1.78f);
            path.Walkers.Add(walker);
        }
        _paths.Add(path);
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        double spawnDistance = Road.BuildAhead;
        foreach (SidewalkWalkers.Path path in _paths)
        {
            foreach (Walker walker in path.Walkers)
            {
                var travel = walker.Phase + _elapsed * path.Speed;
                var location = PathPoint(path, travel);
                var distance = Math.Abs(location.X - _progress);
                if (distance > spawnDistance + 10.0)
                {
                    if (walker.Person != null)
                    {
                        walker.Person.QueueFree();
                        walker.Person = null;
                    }
                    continue;
                }
                if (walker.Person == null)
                {
                    if (distance > spawnDistance)
                    {
                        continue;
                    }
                    walker.Person = new Passenger();
                    walker.Person.Name = "Pedestrian";
                    walker.Person.Height = walker.Height;
                    AddChild(walker.Person, true);
                    walker.Person.SetVariant(walker.Variant);
                }
                var at = WorldPoint(location, path.Side);
                var ahead = WorldPoint(PathPoint(path, travel + 0.10), path.Side);
                walker.Person.Pose(at, ahead - at, travel * 1.23, 0.55);
            }
        }
    }

    internal Vector2 PathPoint(SidewalkWalkers.Path path, double travel)
    {
        var phase = Mathf.PosMod(travel, path.LoopLength);
        if (phase < path.Length)
        {
            return new Vector2((float)(path.Start + phase), (float)(PathOffset - TurnRadius));
        }
        phase -= path.Length;
        if (phase < TurnArc)
        {
            var turnAngle = phase / TurnRadius;
            return new Vector2((float)(path.End + Math.Sin(turnAngle) * TurnRadius), (float)(PathOffset - Math.Cos(turnAngle) * TurnRadius));
        }
        phase -= TurnArc;
        if (phase < path.Length)
        {
            return new Vector2((float)(path.End - phase), (float)(PathOffset + TurnRadius));
        }
        var angle = (phase - path.Length) / TurnRadius;
        return new Vector2((float)(path.Start - Math.Sin(angle) * TurnRadius), (float)(PathOffset + Math.Cos(angle) * TurnRadius));
    }

    private Vector3 WorldPoint(Vector2 point, int side)
    {
        double lateral = _road.SidewalkLateral(point.X, side, point.Y);
        Transform3D frame = _road.Sample(point.X, lateral);
        return frame.Origin + Vector3.Up * (float)Road.SidewalkY;
    }
}
