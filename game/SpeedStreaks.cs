using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class SpeedStreaks : Control
{
    private const int ParticleCount = 42;

    private sealed class Streak
    {
        internal Vector2 Ray;
        internal double Phase;
        internal double Rate;
        internal double Length;
        internal double Width;
        internal double Opacity;
    }

    private List<SpeedStreaks.Streak> _particles = [];
    private double _intensity = 0.0;
    private Vector2 _center = new Vector2(0.5f, 0.46f);
    private int _lineCount = ParticleCount;
    private Color _lineColor = Colors.White;

    public override void _Ready()
    {
        MouseFilter = Control.MouseFilterEnum.Ignore;
        var rng = new RandomNumberGenerator();
        rng.Seed = (ulong)61122;
        for (int index = 0; index < ParticleCount; index++)
        {
            var line = new SpeedStreaks.Streak();
            var angle = Math.Tau * (index + rng.RandfRange(-0.4f, 0.4f)) / ParticleCount;
            line.Ray = Vector2.FromAngle((float)angle);
            line.Phase = rng.Randf();
            line.Rate = rng.RandfRange(0.7f, 1.45f);
            line.Length = rng.RandfRange(0.12f, 0.35f);
            line.Width = rng.RandfRange(0.9f, 2.45f);
            line.Opacity = rng.RandfRange(0.35f, 0.95f);
            _particles.Add(line);
        }
        Hide();
    }

    internal void Advance(double delta, double intensity, Vector2 center, VisualEffects effects)
    {
        Visible = intensity > 0.01;
        if (!Visible)
        {
            return;
        }
        _intensity = intensity;
        _center = center;
        _lineCount = Math.Clamp(effects.LineCount, 1, ParticleCount);
        _lineColor = effects.LineColor;
        foreach (SpeedStreaks.Streak line in _particles)
        {
            line.Phase = Mathf.PosMod(line.Phase + delta * line.Rate * effects.LineSpeed * Mathf.Lerp(0.55, 1.9, intensity), 1.0);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        var halfScreen = Size * 0.5f;
        var origin = Size * _center;
        for (int index = 0; index < _lineCount; index++)
        {
            var line = _particles[Mathf.FloorToInt(index * ParticleCount / _lineCount)];
            var travel = Math.Pow(line.Phase, 1.8);
            var distance = Mathf.Lerp(0.39, 1.5, travel);
            var tailDistance = Math.Max(0.36, distance - line.Length * Mathf.Lerp(0.55, 1.25, _intensity) * (0.35 + travel));
            var ray = line.Ray * halfScreen;
            var across = ray.Normalized().Orthogonal() * (float)line.Width * (float)(0.35 + travel * 0.8);
            var head = origin + ray * (float)distance;
            var tail = origin + ray * (float)tailDistance;
            var opacity = Mathf.SmoothStep(0.02, 0.30, line.Phase) * (1.0 - Mathf.SmoothStep(0.82, 1.0, line.Phase));
            var tint = _lineColor;
            tint.A *= (float)(opacity * line.Opacity * _intensity * 0.83);
            DrawColoredPolygon([tail, head - across, head + across], tint);
        }
    }
}
