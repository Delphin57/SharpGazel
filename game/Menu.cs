using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class Menu : CanvasLayer
{
    [Signal]
    public delegate void ResumeRequestedEventHandler();

    private static readonly Font OsdFont = GD.Load<Font>("res://fonts/vcrosdmonorus_vhsicons.ttf");
    private const string MenuScene = "res://game/menu.tscn";

    private static readonly Color Paper = Colors.White;

    [Export]
    public bool ForPause = false;
    [Export]
    public Texture2D BackgroundImage;
    [Export]
    public AudioStreamOggVorbis BackgroundMusic;

    private VBoxContainer _actions;
    private VBoxContainer _settings;
    private Button _primary;
    private Button _settingsButton;
    private HSlider _volume;
    private HSlider _look;
    private Label _volumeValue;
    private Label _lookValue;

    public override void _Ready()
    {
        var backdrop = new ColorRect();
        backdrop.Name = "Backdrop";
        backdrop.Color = ForPause ? new Color(0.0f, 0.0f, 0.0f, 0.67f) : Colors.Black;
        AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        if (!ForPause && BackgroundImage != null)
        {
            AddBackgroundImage();
        }
        Control layout = ForPause ? new CenterContainer() : new Control();
        layout.Theme = MenuTheme();
        AddChild(layout);
        layout.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _actions = Column(layout);
        if (ForPause)
        {
            Heading(_actions, "ПАУЗА", 54, 72.0);
        }
        else
        {
            Heading(_actions, "ПОЛНЫЙ ГАЗ", 96, 108.0);
            var spacer = new Control();
            spacer.CustomMinimumSize = spacer.CustomMinimumSize with { Y = 96.0f };
            _actions.AddChild(spacer);
        }
        _primary = Button(_actions, ForPause ? "Продолжить" : "Играть", OnPrimary);
        _settingsButton = Button(_actions, "Настройки", OpenSettings);
        Button(_actions, "Выход", Leave);
        BuildSettings(layout);
        _settings.Hide();
        if (ForPause)
        {
            Hide();
        }
        else
        {
            if (BackgroundMusic != null && DisplayServer.GetName() != "headless")
            {
                PlayBackgroundMusic();
            }
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _primary.GrabFocus(true);
        }
    }

    private void AddBackgroundImage()
    {
        var image = new TextureRect();
        image.Name = "BackgroundImage";
        image.Texture = BackgroundImage;
        image.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        image.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        image.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(image);
        image.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    private void PlayBackgroundMusic()
    {
        var track = BackgroundMusic.Duplicate() as AudioStreamOggVorbis;
        track.Loop = true;
        var player = new AudioStreamPlayer();
        player.Name = "MenuMusic";
        player.Stream = track;
        player.VolumeDb = -8.0f;
        AddChild(player);
        player.Play();
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (!Visible || RaceLoading.IsActive(GetTree()) || !inputEvent.IsActionPressed("ui_cancel"))
        {
            return;
        }
        if (_settings.Visible)
        {
            GetViewport().SetInputAsHandled();
            CloseSettings();
        }
        else if (ForPause)
        {
            GetViewport().SetInputAsHandled();
            EmitSignal(SignalName.ResumeRequested);
        }
    }

    internal void OpenPause()
    {
        Show();
        _settings.Hide();
        _actions.Show();
        _primary.GrabFocus(true);
    }

    private void OnPrimary()
    {
        if (ForPause)
        {
            EmitSignal(SignalName.ResumeRequested);
        }
        else
        {
            RaceLoading.Start(GetTree());
        }
    }

    private void Leave()
    {
        GameSettings.Instance.Save();
        if (ForPause)
        {
            GetTree().Paused = false;
            GetTree().ChangeSceneToFile(MenuScene);
        }
        else
        {
            GetTree().Quit();
        }
    }

    private void OpenSettings()
    {
        _volume.SetValueNoSignal(GameSettings.Instance.Volume * 100.0);
        _look.SetValueNoSignal(GameSettings.Instance.LookMultiplier * 100.0);
        _volumeValue.Text = $"{Mathf.RoundToInt(_volume.Value)}%";
        _lookValue.Text = $"{Mathf.RoundToInt(_look.Value)}%";
        _actions.Hide();
        _settings.Show();
        _volume.GrabFocus();
    }

    private void CloseSettings()
    {
        GameSettings.Instance.Save();
        _settings.Hide();
        _actions.Show();
        _settingsButton.GrabFocus();
    }

    private void BuildSettings(Control layout)
    {
        _settings = Column(layout);
        Heading(_settings, "НАСТРОЙКИ", 48);
        _volumeValue = SettingLabel("Громкость");
        _volume = Slider(0.0, 100.0, ChangeVolume);
        _lookValue = SettingLabel("Скорость поворота камеры");
        _look = Slider(GameSettings.LookMin * 100.0, GameSettings.LookMax * 100.0, ChangeLook);
        Button(_settings, "Назад", CloseSettings);
    }

    private void ChangeVolume(double value)
    {
        GameSettings.Instance.SetVolume(value / 100.0);
        _volumeValue.Text = $"{Mathf.RoundToInt(value)}%";
    }

    private void ChangeLook(double value)
    {
        GameSettings.Instance.SetLookMultiplier(value / 100.0);
        _lookValue.Text = $"{Mathf.RoundToInt(value)}%";
    }

    private VBoxContainer Column(Control parent)
    {
        var column = new VBoxContainer();
        column.CustomMinimumSize = column.CustomMinimumSize with { X = 408 };
        column.AddThemeConstantOverride("separation", 14);
        parent.AddChild(column);
        if (!ForPause)
        {
            column.Position = new Vector2(76.0f, 62.0f);
        }
        return column;
    }

    private void Heading(Control parent, string textValue, int fontSize, double height = 56.0)
    {
        var heading = new Label();
        heading.Text = textValue;
        heading.AddThemeFontSizeOverride("font_size", fontSize);
        heading.HorizontalAlignment = ForPause ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.CustomMinimumSize = heading.CustomMinimumSize with { Y = (float)height };
        parent.AddChild(heading);
    }

    private Button Button(Control parent, string textValue, Action action)
    {
        var button = new TextButton();
        button.Text = textValue;
        button.CustomMinimumSize = button.CustomMinimumSize with { Y = 58.0f };
        button.Alignment = ForPause ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        button.SizeFlagsHorizontal = ForPause ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.ShrinkBegin;
        button.AddThemeFontSizeOverride("font_size", 42);
        button.Pressed += action;
        parent.AddChild(button);
        return button;
    }

    private Label SettingLabel(string textValue)
    {
        var row = new HBoxContainer();
        var title = new Label();
        title.Text = textValue;
        title.AddThemeFontSizeOverride("font_size", 20);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(title);
        var value = new Label();
        value.AddThemeFontSizeOverride("font_size", 20);
        row.AddChild(value);
        _settings.AddChild(row);
        return value;
    }

    internal HSlider Slider(double minimum, double maximum, Godot.Range.ValueChangedEventHandler action)
    {
        var slider = new HSlider();
        slider.MinValue = minimum;
        slider.MaxValue = maximum;
        slider.Step = 1.0;
        slider.CustomMinimumSize = slider.CustomMinimumSize with { Y = 28 };
        slider.ValueChanged += action;
        _settings.AddChild(slider);
        return slider;
    }

    private Theme MenuTheme()
    {
        var theme = new Theme();
        theme.DefaultFont = OsdFont;
        theme.DefaultFontSize = 24;
        theme.SetColor("font_color", "Label", Paper);
        theme.SetStylebox("slider", "HSlider", Box(new Color("262626"), new Color("595959"), 8.0));
        var fill = Box(new Color("bfbfbf"), new Color("bfbfbf"), 8.0);
        theme.SetStylebox("grabber_area", "HSlider", fill);
        theme.SetStylebox("grabber_area_highlight", "HSlider", fill);
        var handle = Image.CreateEmpty(12, 22, false, Image.Format.Rgba8);
        handle.Fill(Paper);
        var handleTexture = ImageTexture.CreateFromImage(handle);
        theme.SetIcon("grabber", "HSlider", handleTexture);
        theme.SetIcon("grabber_highlight", "HSlider", handleTexture);
        return theme;
    }

    private StyleBoxFlat Box(Color fill, Color outline, double height = 0.0)
    {
        var style = new StyleBoxFlat();
        style.BgColor = fill;
        style.BorderColor = outline;
        style.SetBorderWidthAll(1);
        style.ContentMarginTop = (float)(height * 0.5);
        style.ContentMarginBottom = (float)(height * 0.5);
        return style;
    }
}
