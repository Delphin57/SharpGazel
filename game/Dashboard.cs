using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class Dashboard : CanvasLayer
{
    private static readonly Font OsdFont = GD.Load<Font>("res://fonts/vcrosdmonorus_vhsicons.ttf");

    private static readonly Color Paper = Colors.White;

    private Control _root = new();
    private Label _raceClock;
    private ColorRect _introFade;
    private Label _introTitle;
    private Label _cabinHint;
    private Camera3D _cabinCamera;
    private Marker3D _cabinAnchor;
    private Label _countdown;
    private RaceResults _results = new();

    public override void _Ready()
    {
        _root.Name = "Instruments";
        _root.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(_root);
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        BuildHeader();
        BuildIntro();
        _results.Name = "RaceResults";
        _results.ZIndex = 3;
        _root.AddChild(_results);
        _results.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        PositionCabinHint();
    }

    internal void UpdateRace(double elapsed, int rivalScore)
    {
        _raceClock.Text = FormatTime(elapsed);
    }

    internal void SetRaceClockVisible(bool active)
    {
        _raceClock.Visible = active;
    }

    internal void SetIntroFade(double alpha)
    {
        _introFade.Color = _introFade.Color with { A = (float)alpha };
        _introFade.Visible = alpha > 0.0;
    }

    internal void ShowIntroCard(string word, Color? tintOverride = null)
    {
        Color tint = tintOverride ?? Colors.White;
        SetIntroFade(word.Length == 0 ? 0.0 : 1.0);
        _introTitle.Text = word;
        _introTitle.Modulate = tint;
        _introTitle.Visible = !(word.Length == 0);
    }

    internal void ShowCountdown(int count)
    {
        _countdown.Text = count.ToString();
        _countdown.Visible = count > 0;
    }

    internal void ShowCabinPrompt(string value, Camera3D camera = null, Marker3D anchor = null)
    {
        if (_cabinHint.Text == value && _cabinCamera == camera && _cabinAnchor == anchor)
        {
            return;
        }
        _cabinHint.Text = value;
        _cabinCamera = camera;
        _cabinAnchor = anchor;
        PositionCabinHint();
    }

    private void PositionCabinHint()
    {
        if (_cabinHint.Text.Length == 0 || !GodotObject.IsInstanceValid(_cabinCamera) || !GodotObject.IsInstanceValid(_cabinAnchor))
        {
            _cabinHint.Hide();
            return;
        }
        var anchor = _cabinAnchor.GlobalPosition;
        var projected = _cabinCamera.UnprojectPosition(anchor);
        var viewportRect = GetViewport().GetVisibleRect();
        _cabinHint.Visible = !_cabinCamera.IsPositionBehind(anchor) && viewportRect.HasPoint(projected);
        if (_cabinHint.Visible)
        {
            var point = projected / viewportRect.Size * _root.Size;
            _cabinHint.Position = point - new Vector2((float)(_cabinHint.Size.X * 0.5), (float)(_cabinHint.Size.Y + 12.0));
        }
    }

    internal void ShowFinish(int score, double elapsed, int rivalScore, double rivalTime, int delivered, int carsHit, int hornPresses)
    {
        if (!_results.Visible)
        {
            var first = rivalTime < 0.0 || elapsed < rivalTime;
            _results.Begin(first, FormatTime(elapsed), [carsHit, delivered, hornPresses, score], RankForScore(score));
        }
        _results.UpdateRival(rivalScore, rivalTime < 0.0 ? "В ПУТИ" : FormatTime(rivalTime));
    }

    private static string RankForScore(int score)
    {
        if (score >= 350)
        {
            return "S";
        }
        if (score >= 250)
        {
            return "A";
        }
        if (score >= 80)
        {
            return "B";
        }
        return score >= 40 ? "C" : "D";
    }

    private string FormatTime(double seconds)
    {
        var tenths = Mathf.RoundToInt(seconds * 10.0);
        return $"{Mathf.FloorToInt(tenths / 600.0):D2}:{Mathf.FloorToInt(tenths / 10.0) % 60:D2}.{tenths % 10}";
    }

    private void BuildHeader()
    {
        _raceClock = Label(_root, "", new Rect2(-150, 15, 300, 58), 48, Paper, HorizontalAlignment.Center);
        _raceClock.AnchorLeft = 0.5f;
        _raceClock.AnchorRight = 0.5f;
        _raceClock.OffsetLeft = -150;
        _raceClock.OffsetRight = 150;
        _raceClock.AddThemeConstantOverride("outline_size", 4);
        _raceClock.AddThemeColorOverride("font_outline_color", new Color("171b1b"));
    }

    private void BuildIntro()
    {
        _introFade = Bar(_root, new Rect2(), Colors.Black);
        _introFade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _introFade.ZIndex = 1;
        _countdown = IntroLabel(new Vector2(0.5f, 0.0f), new Rect2(-90, 14, 180, 90), 78);
        _cabinHint = IntroLabel(Vector2.Zero, new Rect2(0, 0, 420, 60), 21);
        _cabinHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _introTitle = IntroLabel(new Vector2(0.5f, 0.5f), new Rect2(-590, -83, 1180, 166), 110);
        _introTitle.ZIndex = 2;
        SetIntroFade(0.0);
    }

    private Label IntroLabel(Vector2 anchor, Rect2 bounds, int fontSize)
    {
        var label = Label(_root, "", bounds, fontSize, Colors.White, HorizontalAlignment.Center);
        label.SetAnchor(Side.Left, anchor.X, true);
        label.SetAnchor(Side.Right, anchor.X, true);
        label.SetAnchor(Side.Top, anchor.Y, true);
        label.SetAnchor(Side.Bottom, anchor.Y, true);
        label.AddThemeConstantOverride("outline_size", 5);
        label.AddThemeColorOverride("font_outline_color", new Color("171b1b"));
        label.Hide();
        return label;
    }

    private Label Label(Control parent, string value, Rect2 bounds, int fontSize, Color color, HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        var label = new Label();
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        label.AddThemeFontOverride("font", OsdFont);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        label.Text = value;
        label.Position = bounds.Position;
        label.Size = bounds.Size;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.HorizontalAlignment = alignment;
        parent.AddChild(label);
        return label;
    }

    internal ColorRect Bar(Control parent, Rect2 bounds, Color color)
    {
        var bar = new ColorRect();
        bar.MouseFilter = Control.MouseFilterEnum.Ignore;
        bar.Position = bounds.Position;
        bar.Size = bounds.Size;
        bar.Color = color;
        parent.AddChild(bar);
        return bar;
    }
}
