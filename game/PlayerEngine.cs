using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class PlayerEngine : AudioStreamPlayer
{
    private static readonly AudioStreamOggVorbis Idle = GD.Load<AudioStreamOggVorbis>("res://audio/new/idle-dvig.ogg");
    private static readonly AudioStreamOggVorbis Low = GD.Load<AudioStreamOggVorbis>("res://audio/new/dvig1.ogg");
    private static readonly AudioStreamOggVorbis Medium = GD.Load<AudioStreamOggVorbis>("res://audio/new/dvig2.ogg");
    private static readonly AudioStreamOggVorbis High = GD.Load<AudioStreamOggVorbis>("res://audio/new/dvig3.ogg");
    private const double EngineVolume = 1.15;
    private const double IdleGain = 1.10 / 1.2;
    private const double DrivingGain = 2.34 / 1.25;
    private const double MixSeconds = 0.35;

    private AudioStreamSynchronized _loops = new();
    private List<float> _gears = [1.0f, 0.0f, 0.0f, 0.0f];

    public override void _Ready()
    {
        _loops.StreamCount = 4;
        _loops.SetSyncStream(0, Idle);
        _loops.SetSyncStream(1, Low);
        _loops.SetSyncStream(2, Medium);
        _loops.SetSyncStream(3, High);
        Stream = _loops;
        VolumeLinear = (float)EngineVolume;
        UpdateMotion(0.0, 0.0, 1.0);
        if (DisplayServer.GetName() != "headless" && AudioServer.GetDriverName() != "Dummy")
        {
            Play();
        }
    }

    internal void UpdateMotion(double delta, double speed, double speedLimit)
    {
        var fraction = Math.Clamp(speed / speedLimit, 0.0, 1.0);
        var moving = Mathf.SmoothStep(0.1, 1.4, speed);
        var middle = Mathf.SmoothStep(0.24, 0.57, fraction);
        var high = Mathf.SmoothStep(0.68, 0.97, fraction);
        var target = new Vector4((float)(1.0 - moving), (float)(moving * (1.0 - middle)), (float)(moving * middle * (1.0 - high)), (float)(moving * high));
        for (int index = 0; index < _gears.Count; index++)
        {
            _gears[index] = (float)Mathf.MoveToward(_gears[index], target[index], delta / MixSeconds);
            double gain = index == 0 ? IdleGain : DrivingGain;
            _loops.SetSyncStreamVolume(index, (float)Mathf.LinearToDb(Math.Max(0.0001, _gears[index] * gain)));
        }
    }
}
