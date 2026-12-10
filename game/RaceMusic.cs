using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RaceMusic : Node
{
    internal static readonly AudioStreamOggVorbis Start = GD.Load<AudioStreamOggVorbis>("res://audio/new/nachalo.ogg");
    internal static readonly AudioStreamOggVorbis Driving = GD.Load<AudioStreamOggVorbis>("res://audio/new/cikl_musika.ogg");
    private static readonly AudioStreamOggVorbis Radio = GD.Load<AudioStreamOggVorbis>("res://audio/new/cikl_musika_radio.ogg");
    internal static readonly AudioStreamOggVorbis Finale = GD.Load<AudioStreamOggVorbis>("res://audio/new/konechnaia.ogg");
    private static readonly AudioStreamOggVorbis AfterFinale = GD.Load<AudioStreamOggVorbis>("res://audio/new/posle_conechnoi.ogg");
    private static readonly AudioStreamOggVorbis AfterFinaleReply = GD.Load<AudioStreamOggVorbis>("res://audio/new/posle_pisle_conechoi.ogg");
    private static readonly AudioStreamOggVorbis Finish = GD.Load<AudioStreamOggVorbis>("res://audio/new/finish.ogg");
    private const double RoadVolume = 1.6 * 1.15;
    private const double StartGain = 2.0;
    private const double DrivingGain = 1.20 * 1.30;
    private const double RadioGain = 1.20 / 1.15 * 1.30;
    private const double FinaleVolume = 1.4 * 1.30 * 1.15;
    private const double FinishVolume = 1.15 * 1.30 / 2.5;
    private const double FinishFade = 1.2;

    private AudioStreamSynchronized _roadMix = new();
    private AudioStreamPlayer _road;
    private AudioStreamPlayer _finale;
    private AudioStreamPlayer _finish;
    private AudioStreamPlaylist _afterFinale = new();
    private double _drivingMix = 0.0;
    private double _lastFinalePosition = 0.0;
    private bool _finished = false;

    public override void _Ready()
    {
        _roadMix.StreamCount = 2;
        _roadMix.SetSyncStream(0, Driving);
        _roadMix.SetSyncStream(1, Radio);
        UpdateMotion(0.0, 0.0);
        _road = Player("RouteMusic", StartAndLoop(_roadMix), RoadVolume);
        _finale = Player("FinaleMusic", Finale, FinaleVolume);
        _finish = Player("FinishMusic", Finish, 0.0);
        _afterFinale.StreamCount = 2;
        _afterFinale.SetListStream(0, AfterFinale);
        _afterFinale.SetListStream(1, AfterFinaleReply);
        _afterFinale.Loop = true;
        _afterFinale.FadeTime = 0.05f;
        _finale.Finished += PlayAfterFinale;
    }

    private AudioStreamInteractive StartAndLoop(AudioStream loopTrack)
    {
        var countdown = new AudioStreamSynchronized();
        countdown.StreamCount = 1;
        countdown.SetSyncStream(0, Start);
        countdown.SetSyncStreamVolume(0, (float)Mathf.LinearToDb(StartGain));
        var stream = new AudioStreamInteractive();
        stream.ClipCount = 2;
        stream.SetClipName(0, "Countdown");
        stream.SetClipName(1, "Route");
        stream.SetClipStream(0, countdown);
        stream.SetClipStream(1, loopTrack);
        stream.SetClipAutoAdvance(0, AudioStreamInteractive.AutoAdvanceMode.Enabled);
        stream.SetClipAutoAdvanceNextClip(0, 1);
        stream.AddTransition(0, 1, AudioStreamInteractive.TransitionFromTime.End, AudioStreamInteractive.TransitionToTime.Start, AudioStreamInteractive.FadeMode.Disabled, 0.0f);
        return stream;
    }

    internal AudioStreamPlayer Player(string playerName, AudioStream stream, double volume)
    {
        var player = new AudioStreamPlayer();
        player.Name = playerName;
        player.Stream = stream;
        player.VolumeLinear = (float)volume;
        AddChild(player);
        return player;
    }

    internal void StartCountdown()
    {
        _road.Play();
    }

    internal void UpdateMotion(double delta, double speed)
    {
        var driving = Mathf.SmoothStep(0.1, 0.8, speed);
        _drivingMix = Mathf.MoveToward(_drivingMix, driving, delta / 0.65);
        _roadMix.SetSyncStreamVolume(0, (float)Mathf.LinearToDb(Math.Max(0.0001, _drivingMix * DrivingGain)));
        _roadMix.SetSyncStreamVolume(1, (float)Mathf.LinearToDb(Math.Max(0.0001, (1.0 - _drivingMix) * RadioGain)));
    }

    internal void StartFinale()
    {
        _lastFinalePosition = 0.0;
        _finale.Play();
        FadeOut(_road, 0.28);
    }

    internal double FinalePosition(double simulatedTime)
    {
        if (DisplayServer.GetName() == "headless" || AudioServer.GetDriverName() == "Dummy" || !_finale.Playing)
        {
            return simulatedTime;
        }
        var heard = _finale.GetPlaybackPosition() + AudioServer.GetTimeSinceLastMix() - AudioServer.GetOutputLatency();
        _lastFinalePosition = Math.Max(_lastFinalePosition, heard);
        return _lastFinalePosition;
    }

    private void PlayAfterFinale()
    {
        if (_finished || _finale.Stream != Finale)
        {
            return;
        }
        _finale.Stream = _afterFinale;
        _finale.Play();
    }

    internal void PlayFinish()
    {
        _finished = true;
        FadeOut(_road, FinishFade);
        FadeOut(_finale, FinishFade);
        _finish.Play();
        CreateTween().TweenProperty(_finish, "volume_linear", FinishVolume, FinishFade);
    }

    internal void FadeOut(AudioStreamPlayer player, double seconds)
    {
        if (!player.Playing)
        {
            return;
        }
        var fade = CreateTween();
        fade.TweenProperty(player, "volume_linear", 0.0, seconds);
        fade.TweenCallback(Callable.From(player.Stop));
    }
}
