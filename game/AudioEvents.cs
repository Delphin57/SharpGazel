using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class AudioEvents : Node
{
    private static readonly List<AudioStream> TrafficHorns = [
        GD.Load<AudioStreamOggVorbis>("res://audio/new/bib1.ogg"),
        GD.Load<AudioStreamOggVorbis>("res://audio/new/bib2.ogg"),
        GD.Load<AudioStreamOggVorbis>("res://audio/new/bib3.ogg"),
        GD.Load<AudioStreamOggVorbis>("res://audio/new/bib4.ogg"),
    ];
    private static readonly AudioStreamOggVorbis PlayerHorn = GD.Load<AudioStreamOggVorbis>("res://audio/new/bib_our.ogg");
    internal static readonly AudioStreamOggVorbis RivalHorn = GD.Load<AudioStreamOggVorbis>("res://audio/new/bib_prot.ogg");
    private const double OtherHornGain = 0.16;
    private const double RivalHornGain = OtherHornGain * 0.5;
    private const double EventVolumeDb = -5.0;
    private const double OrbVolumeDb = 8.0;
    private const string EffectsBus = "RaceEffects";
    private const string EffectPlayers = "RaceEffectPlayers";

    public enum Event
    {
        Horn,
        LaneChange,
        Collision,
        Arrival,
        MissedStop,
        Departure,
        PassengerExit,
        PassengerBoard,
        IntroChallenge,
        IntroRev,
        IntroWordBe,
        IntroWordFirst,
        IntroCountdown,
        IntroTick,
        IntroGo,
        OrbAppear,
    }

    [Export]
    public AudioStream Horn = PlayerHorn;
    [Export]
    public AudioStream HeldHorn = PlayerHorn;
    [Export]
    public AudioStream LaneChange;
    [Export]
    public AudioStream Collision = GD.Load<AudioStream>("res://audio/collision_sounds.tres");
    [Export]
    public AudioStream Arrival;
    [Export]
    public AudioStream MissedStop;
    [Export]
    public AudioStream Departure;
    [Export]
    public AudioStream PassengerExit;
    [Export]
    public AudioStream PassengerBoard;
    [Export]
    public AudioStream OrbAppear = GD.Load<AudioStreamOggVorbis>("res://audio/new/ufo1.ogg");
    [ExportGroup("Race introduction")]
    [Export]
    public AudioStream IntroChallenge;
    [Export]
    public AudioStream IntroRev;
    [Export]
    public AudioStream IntroWordBe;
    [Export]
    public AudioStream IntroWordFirst;
    [Export]
    public AudioStream IntroCountdown;
    [Export]
    public AudioStream IntroTick;
    [Export]
    public AudioStream IntroGo;

    private Dictionary<AudioEvents.Event, AudioStreamPlayer> _players = new();
    private AudioStreamPlayer _heldHornPlayer = new();
    internal RaceMusic Music = new();
    private PlayerEngine _engine = new();

    private static RandomNumberGenerator _hornRng = new();

    internal static void AddEffectPlayer(Node parent, Node player)
    {
        player.Set("bus", EffectsBus);
        player.AddToGroup(EffectPlayers);
        parent.AddChild(player);
    }

    internal static bool EffectsEnabled()
    {
        return !AudioServer.IsBusMute(AudioServer.GetBusIndex(EffectsBus));
    }

    internal static void PlayEffect(Node player)
    {
        if (DisplayServer.GetName() != "headless" && EffectsEnabled())
        {
            player.Call("play");
        }
    }

    internal static AudioStreamPlayer3D SpatialHorn(Node3D parent, double pitch, double volumeDb, AudioStream recording = null)
    {
        var player = new AudioStreamPlayer3D();
        player.Name = "Horn";
        player.Stream = recording != null ? recording : TrafficHorns[_hornRng.RandiRange(0, TrafficHorns.Count - 1)];
        player.PitchScale = (float)pitch;
        double gain = recording == RivalHorn ? RivalHornGain : OtherHornGain;
        player.VolumeDb = (float)(volumeDb + Mathf.LinearToDb(gain));
        player.UnitSize = 23.0f;
        player.MaxDistance = 66.0f;
        player.AttenuationFilterCutoffHz = 12000.0f;
        player.AttenuationFilterDb = -4.0f;
        AddEffectPlayer(parent, player);
        return player;
    }

    public override void _Ready()
    {
        AudioServer.SetBusMute(AudioServer.GetBusIndex(EffectsBus), false);
        Music.Name = "RaceMusic";
        AddChild(Music);
        _engine.Name = "PlayerEngine";
        AddEffectPlayer(this, _engine);
        _heldHornPlayer.Name = "HeldHorn";
        _heldHornPlayer.Stream = HeldHorn;
        if (HeldHorn is AudioStreamOggVorbis)
        {
            var loopedHorn = HeldHorn.Duplicate() as AudioStreamOggVorbis;
            loopedHorn.Loop = true;
            _heldHornPlayer.Stream = loopedHorn;
        }
        _heldHornPlayer.VolumeDb = (float)EventVolumeDb;
        AddEffectPlayer(this, _heldHornPlayer);
        Dictionary<AudioEvents.Event, AudioStream> streams = new()
        {
            [AudioEvents.Event.Horn] = Horn,
            [AudioEvents.Event.LaneChange] = LaneChange,
            [AudioEvents.Event.Collision] = Collision,
            [AudioEvents.Event.Arrival] = Arrival,
            [AudioEvents.Event.MissedStop] = MissedStop,
            [AudioEvents.Event.Departure] = Departure,
            [AudioEvents.Event.PassengerExit] = PassengerExit,
            [AudioEvents.Event.PassengerBoard] = PassengerBoard,
            [AudioEvents.Event.OrbAppear] = OrbAppear,
            [AudioEvents.Event.IntroChallenge] = IntroChallenge,
            [AudioEvents.Event.IntroRev] = IntroRev,
            [AudioEvents.Event.IntroWordBe] = IntroWordBe,
            [AudioEvents.Event.IntroWordFirst] = IntroWordFirst,
            [AudioEvents.Event.IntroCountdown] = IntroCountdown,
            [AudioEvents.Event.IntroTick] = IntroTick,
            [AudioEvents.Event.IntroGo] = IntroGo,
        };
        foreach (AudioEvents.Event inputEvent in streams.Keys)
        {
            AudioStream stream = streams[inputEvent];
            if (stream == null)
            {
                continue;
            }
            var player = new AudioStreamPlayer();
            player.Stream = stream;
            player.VolumeDb = (float)EventVolumeDb;
            if (inputEvent == AudioEvents.Event.IntroChallenge)
            {
                player.VolumeDb += (float)Mathf.LinearToDb(RivalHornGain);
            }
            else if (inputEvent == AudioEvents.Event.OrbAppear)
            {
                player.VolumeDb = (float)OrbVolumeDb;
            }
            AddEffectPlayer(this, player);
            _players[inputEvent] = player;
        }
    }

    internal void UpdateMotion(double delta, double speed, double speedLimit)
    {
        if (!EffectsEnabled())
        {
            return;
        }
        Music.UpdateMotion(delta, speed);
        _engine.UpdateMotion(delta, speed, speedLimit);
    }

    internal void FinishRace()
    {
        AudioServer.SetBusMute(AudioServer.GetBusIndex(EffectsBus), true);
        GetTree().CallGroup(EffectPlayers, "stop");
        Music.PlayFinish();
    }

    internal void Play(AudioEvents.Event inputEvent)
    {
        if (_players.ContainsKey(inputEvent))
        {
            PlayEffect(_players[inputEvent]);
        }
    }

    internal void SetHornPressed(bool pressed)
    {
        if (pressed && HeldHorn != null)
        {
            if (!_heldHornPlayer.Playing)
            {
                PlayEffect(_heldHornPlayer);
            }
        }
        else
        {
            _heldHornPlayer.Stop();
        }
    }
}
