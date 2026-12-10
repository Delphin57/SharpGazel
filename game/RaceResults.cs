using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RaceResults : Control
{
    private static readonly AudioStreamOggVorbis ResultsCue = GD.Load<AudioStreamOggVorbis>("res://audio/new/final_final.ogg");
    private const string MenuScene = "res://game/menu.tscn";
    private static readonly Vector2 StageSize = new Vector2(1280, 720);
    private static readonly List<double> StartTimes = [0.535, 1.51, 2.49, 4.26];
    private static readonly List<double> EndTimes = [1.51, 2.49, 3.47, 6.740];
    private const double RankTime = 8.17;
    private const double ReturnTime = 9.40;
    private static readonly List<string> CounterTitles = ["СБИТО МАШИН", "ДОСТАВЛЕНО ЛЮДЕЙ", "ГУДКИ", "ИТОГОВЫЕ ОЧКИ"];
    private static readonly List<double> CounterY = [198.0, 280.0, 362.0, 463.0];
    internal static readonly Color Red = new Color("ff3030");
    internal static readonly Color Green = new Color("33ff33");
    private static readonly Color Cyan = new Color("00f5ff");
    private static readonly Color Rule = new Color("373737");
    private static readonly List<Color> CounterColors = [Red, Green, Colors.White, Colors.Yellow];

    private sealed class Counter
    {
        internal Control Row;
        internal ResultsLine Value;
    }

    private Control _stage = new();
    private AudioStreamPlayer _cue = new();
    private RankReveal _rank = new();
    private TextButton _menuButton = new();
    private ResultsLine _heading;
    private ResultsLine _place;
    private ResultsLine _time;
    private ResultsLine _rival;
    private List<RaceResults.Counter> _counters = [];
    private List<ResultsLine> _lines = [];
    private List<int> _targets = new();
    private double _position = 0.0;
    private bool _useAudioClock = false;

    public override void _Ready()
    {
        MouseFilter = Control.MouseFilterEnum.Ignore;
        BuildBackdrop();
        _stage.Name = "ResultsLayout";
        _stage.MouseFilter = Control.MouseFilterEnum.Ignore;
        _stage.Size = StageSize;
        AddChild(_stage);
        Resized += FitStage;
        FitStage();

        _heading = Line(_stage, "ИТОГИ ЗАЕЗДА", new Rect2(72, 39, 632, 30), 22);
        _place = Line(_stage, "", new Rect2(72, 73, 616, 80), 73);
        _time = Line(_stage, "", new Rect2(729, 93, 479, 38), 24, Colors.White, HorizontalAlignment.Right);
        Divider(166.0);
        for (int index = 0; index < CounterTitles.Count; index++)
        {
            BuildCounter(index);
        }

        Divider(592.0);
        _rival = Line(_stage, "", new Rect2(72, 609, 750, 30), 20);
        Line(_stage, "R  НОВЫЙ ЗАЕЗД", new Rect2(72, 646, 640, 27), 18, Cyan);
        _rank.Name = "Rank";
        _rank.ZIndex = 2;
        _stage.AddChild(_rank);
        BuildReturnButton();
        _cue.Name = "ResultsCue";
        _cue.Stream = ResultsCue;
        AddChild(_cue);
        Hide();
    }

    internal void Begin(bool first, string raceTime, List<int> totals, string rank)
    {
        _targets = totals;
        _place.Tint = first ? Colors.Yellow : Red;
        _place.SetText(first ? "1 МЕСТО" : "2 МЕСТО");
        _time.SetText("ВАШЕ ВРЕМЯ " + raceTime);
        _rank.SetRank(rank);
        _position = 0.0;
        _useAudioClock = AudioServer.GetDriverName() != "Dummy" && DisplayServer.GetName() != "headless";
        Show();
        PresentAt(0.0);
        if (_useAudioClock)
        {
            _cue.Play();
        }
    }

    internal void UpdateRival(int rivalScore, string raceTime)
    {
        _rival.SetText($"СОПЕРНИК  {rivalScore} ОЧК.  /  {raceTime}");
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }
        if (_useAudioClock && _cue.Playing)
        {
            var heard = _cue.GetPlaybackPosition() + AudioServer.GetTimeSinceLastMix() - AudioServer.GetOutputLatency();
            _position = Math.Max(_position, heard);
        }
        else
        {
            _position += delta;
        }
        PresentAt(_position);
    }

    private void PresentAt(double time)
    {
        var headerAlpha = Mathf.SmoothStep(0.0, 0.26, time);
        _heading.Modulate = _heading.Modulate with { A = (float)headerAlpha };
        _place.Modulate = _place.Modulate with { A = (float)headerAlpha };
        _time.Modulate = _time.Modulate with { A = (float)headerAlpha };
        for (int index = 0; index < _counters.Count; index++)
        {
            var counter = _counters[index];
            if (time < StartTimes[index])
            {
                counter.Row.Hide();
                continue;
            }
            var reveal = Mathf.SmoothStep(StartTimes[index], StartTimes[index] + 0.18, time);
            var fraction = Mathf.SmoothStep(StartTimes[index], EndTimes[index], time);
            counter.Row.Show();
            counter.Row.Modulate = counter.Row.Modulate with { A = (float)reveal };
            counter.Row.Position = counter.Row.Position with { Y = (float)(CounterY[index] + (1.0 - reveal) * 9.0) };
            counter.Value.SetText((Math.Sign(_targets[index]) * Mathf.FloorToInt(Math.Abs(_targets[index]) * fraction)).ToString());
        }
        _rank.Animate(time - RankTime);
        var buttonAlpha = Mathf.SmoothStep(ReturnTime, ReturnTime + 0.48, time);
        var buttonDisabled = buttonAlpha < 0.96;
        _menuButton.Visible = buttonAlpha > 0.0;
        _menuButton.Modulate = _menuButton.Modulate with { A = (float)buttonAlpha };
        _menuButton.Position = _menuButton.Position with { Y = (float)(610.0 + (1.0 - buttonAlpha) * 13.0) };
        if (_menuButton.Disabled != buttonDisabled)
        {
            _menuButton.Disabled = buttonDisabled;
            _menuButton.RefreshHover();
        }
        foreach (ResultsLine line in _lines)
        {
            if (line.IsVisibleInTree())
            {
                line.Animate(time);
            }
        }
    }

    private void FitStage()
    {
        var fit = Math.Min(Size.X / StageSize.X, Size.Y / StageSize.Y);
        _stage.Scale = Vector2.One * (float)fit;
        _stage.Position = (Size - StageSize * (float)fit) * 0.5f;
    }

    private void BuildBackdrop()
    {
        var backdrop = new ColorRect();
        backdrop.Name = "Backdrop";
        backdrop.MouseFilter = Control.MouseFilterEnum.Ignore;
        backdrop.Color = Colors.Black;
        AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    private void BuildCounter(int index)
    {
        var total = index == CounterTitles.Count - 1;
        var counter = new RaceResults.Counter();
        counter.Row = new Control();
        counter.Row.Position = new Vector2(72, (float)CounterY[index]);
        counter.Row.Size = new Vector2(591, total ? 98 : 70);
        counter.Row.MouseFilter = Control.MouseFilterEnum.Ignore;
        _stage.AddChild(counter.Row);
        double height = counter.Row.Size.Y;
        Line(counter.Row, CounterTitles[index], new Rect2(0, 0, 355, (float)height), total ? 32 : 28);
        counter.Value = Line(counter.Row, "0", new Rect2(355, 0, 236, (float)height), total ? 76 : 53, CounterColors[index], HorizontalAlignment.Right);
        counter.Row.Hide();
        _counters.Add(counter);
    }

    private void BuildReturnButton()
    {
        _menuButton.Name = "ReturnToMenu";
        _menuButton.Text = "ВЕРНУТЬСЯ В МЕНЮ";
        _menuButton.Position = new Vector2(890, 610);
        _menuButton.Size = new Vector2(318, 61);
        _menuButton.AddThemeFontOverride("font", ResultsLine.Font);
        _menuButton.AddThemeFontSizeOverride("font_size", 23);
        _menuButton.Pressed += ReturnToMenu;
        _stage.AddChild(_menuButton);
        _menuButton.Hide();
    }

    private void ReturnToMenu()
    {
        GameSettings.Instance.Save();
        GetTree().ChangeSceneToFile(MenuScene);
    }

    private ResultsLine Line(Control parent, string value, Rect2 bounds, int fontSize, Color? colorOverride = null, HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        Color color = colorOverride ?? Colors.White;
        var line = new ResultsLine();
        line.Position = bounds.Position;
        line.Size = bounds.Size;
        line.Configure(value, fontSize, color, alignment, bounds.Position.X * 0.017 + bounds.Position.Y * 0.041 + _lines.Count);
        parent.AddChild(line);
        _lines.Add(line);
        return line;
    }

    private void Divider(double y)
    {
        var rule = new ColorRect();
        rule.Position = new Vector2(72.0f, (float)y);
        rule.Size = new Vector2(1136.0f, 1.0f);
        rule.Color = Rule;
        rule.MouseFilter = Control.MouseFilterEnum.Ignore;
        _stage.AddChild(rule);
    }
}
