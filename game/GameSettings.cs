using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class GameSettings : Node
{
    internal static GameSettings Instance { get; private set; }

    public override void _EnterTree() => Instance = this;

    public override void _ExitTree() => Instance = null;

    private const string ConfigPath = "user://settings.cfg";
    internal const double LookMin = 0.25;
    internal const double LookMax = 2.50;
    private static readonly AudioStreamOggVorbis HoverSound = GD.Load<AudioStreamOggVorbis>("res://audio/new/ui11121.ogg");

    internal double Volume = 1.0;
    internal double LookMultiplier = 1.0;
    private bool _dirty = false;
    private AudioStreamPlayer _buttonHover = new();

    public override void _Ready()
    {
        var config = new ConfigFile();
        if (config.Load(ConfigPath) == Error.Ok)
        {
            Volume = Math.Clamp(ReadNumber(config, "volume"), 0.0, 1.0);
            LookMultiplier = Math.Clamp(ReadNumber(config, "look_multiplier"), LookMin, LookMax);
        }
        ApplyVolume();
        _buttonHover.Name = "ButtonHover";
        _buttonHover.Stream = HoverSound;
        _buttonHover.VolumeDb = -8.0f;
        _buttonHover.ProcessMode = Node.ProcessModeEnum.Always;
        AddChild(_buttonHover);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            Save();
        }
    }

    internal void SetVolume(double value)
    {
        Volume = Math.Clamp(value, 0.0, 1.0);
        ApplyVolume();
        _dirty = true;
    }

    internal void SetLookMultiplier(double value)
    {
        LookMultiplier = Math.Clamp(value, LookMin, LookMax);
        _dirty = true;
    }

    internal void PlayButtonHover()
    {
        if (DisplayServer.GetName() != "headless")
        {
            _buttonHover.Play();
        }
    }

    internal void Save()
    {
        if (!_dirty)
        {
            return;
        }
        var config = new ConfigFile();
        config.SetValue("settings", "volume", Volume);
        config.SetValue("settings", "look_multiplier", LookMultiplier);
        var error = config.Save(ConfigPath);
        if (error == Error.Ok)
        {
            _dirty = false;
        }
        else
        {
            GD.PushWarning($"Could not save game settings: {error}");
        }
    }

    private void ApplyVolume()
    {
        // Master is the first bus in every Godot audio bus layout.
        AudioServer.SetBusVolumeDb(0, (float)Mathf.LinearToDb(Math.Max(Volume, 0.001)));
        AudioServer.SetBusMute(0, Volume == 0.0);
    }

    private double ReadNumber(ConfigFile config, string key)
    {
        Variant value = config.GetValue("settings", key, 1.0);
        if ((value.VariantType == Variant.Type.Float || value.VariantType == Variant.Type.Int) && double.IsFinite((double)value))
        {
            return (double)value;
        }
        return 1.0;
    }
}
