using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RaceIntro : Node
{
    public enum Stage
    {
        Boarding,
        Map,
        Speedometer,
        WaitGas,
        Approach,
        LookLeft,
        LookRight,
        Challenge,
        Rev,
        WordBe,
        CardPause,
        WordFirst,
        Countdown,
        Complete,
    }

    internal const double StartPosition = -74.0;
    private static readonly int RivalLane = Road.RightLane - 1;
    private const double ApproachSeconds = 8.4;
    private const double BoardSeconds = 0.9;
    private const int RequiredHonks = 3;
    private const int CountdownSeconds = 5;
    private const double ManualLookSeconds = 1.35;
    private const double Epsilon = 0.000001;

    internal RaceIntro.Stage CurrentStage = RaceIntro.Stage.Boarding;
    private double _time = 0.0;
    private BusStop _platform;
    private int _honks = 0;
    private double _boardingProgress = 0.0;
    private int _arrivals = 0;
    private int _queueSize = 0;
    private int _count = 0;
    private double _manualLookLeft = 0.0;

    private Route Game;

    public override void _Ready()
    {
        Game = GetParent<Route>();
    }

    internal void Begin()
    {
        _platform = new BusStop();
        _platform.Name = "TutorialStop";
        Game.GetNode("Stops").AddChild(_platform);
        _platform.PlacePlatform("Стартовая остановка", StartPosition, true);
        _queueSize = _platform.WaitingCount();
        _platform.Transform = Game.Road.Sample(StartPosition).TranslatedLocal(new Vector3((float)BusStop.PlatformX, 0.0f, (float)BusStop.DriverOffsetZ));
        _platform.PrepareService(new List<int>(), _queueSize, true);
        Game.Cab.Place(Game.Road.Sample(StartPosition), Game.Lane, true, 1.0);
        Game.Cab.SetServiceDoor(true);
        Game.Rival.TravelLane = RivalLane;
        Game.Rival.Lateral = Road.LaneCenter(RivalLane);
        Game.Rival.Hide();
        Game.Traffic.StageOpening(Game.Road, StartPosition, 0.0);
        Game.SpeedView.SetSpeedFraction(0.0);
        Game.Dashboard.SetRaceClockVisible(false);
        Enter(RaceIntro.Stage.Boarding);
        UpdateCabinPrompt();
    }

    internal void HandleInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventMouseMotion motion && !motion.ScreenRelative.IsZeroApprox())
        {
            Game.Cab.Look(motion.ScreenRelative);
            _manualLookLeft = ManualLookSeconds;
        }
        if (inputEvent.IsActionPressed("honk"))
        {
            Game.Honk();
            if (CurrentStage == RaceIntro.Stage.Boarding)
            {
                _honks += 1;
                _platform.BoostService();
            }
            else if (CurrentStage == RaceIntro.Stage.Challenge)
            {
                Enter(RaceIntro.Stage.Rev);
            }
        }
        else if (inputEvent.IsActionReleased("honk"))
        {
            Game.SetPlayerHorn(false);
        }
        if (CurrentStage == RaceIntro.Stage.WaitGas && inputEvent.IsActionPressed("accelerate"))
        {
            Enter(RaceIntro.Stage.Approach);
        }
    }

    internal void Advance(double delta)
    {
        _time += delta;
        _manualLookLeft = Math.Max(0.0, _manualLookLeft - delta);
        switch (CurrentStage)
        {
            case RaceIntro.Stage.Boarding:
            {
                BoardPassengers(delta);
                break;
            }
            case RaceIntro.Stage.Map:
            {
                if (_manualLookLeft == 0.0)
                {
                    Game.Cab.FocusOnDisplay(false, delta);
                }
                if (_time >= 3.5)
                {
                    Enter(RaceIntro.Stage.Speedometer);
                }
                break;
            }
            case RaceIntro.Stage.Speedometer:
            {
                if (_manualLookLeft == 0.0)
                {
                    Game.Cab.FocusOnDisplay(true, delta);
                }
                if (_time >= 3.2)
                {
                    Enter(RaceIntro.Stage.WaitGas);
                }
                break;
            }
            case RaceIntro.Stage.WaitGas:
            {
                if (_time < 1.0)
                {
                    GuideView(0.0, Cab.DefaultLookPitch, delta);
                }
                break;
            }
            case RaceIntro.Stage.Approach:
            {
                ApproachLight(delta);
                break;
            }
            case RaceIntro.Stage.LookLeft:
            {
                GuideView(Mathf.DegToRad(96.0), -0.04, delta);
                if (_time >= 1.25)
                {
                    Enter(RaceIntro.Stage.LookRight);
                }
                break;
            }
            case RaceIntro.Stage.LookRight:
            {
                GuideView(0.0, Cab.DefaultLookPitch, delta);
                if (_time >= 0.9)
                {
                    Enter(RaceIntro.Stage.Challenge);
                }
                break;
            }
            case RaceIntro.Stage.Rev:
            {
                GuideView(Mathf.DegToRad(83.0), -0.04, delta);
                Game.Rival.Rev(1.35);
                if (_time >= 1.65)
                {
                    Enter(RaceIntro.Stage.WordBe);
                }
                break;
            }
            case RaceIntro.Stage.WordBe:
            {
                GuideView(0.0, Cab.DefaultLookPitch, delta);
                if (_time >= 0.72)
                {
                    Enter(RaceIntro.Stage.CardPause);
                }
                break;
            }
            case RaceIntro.Stage.CardPause:
            {
                GuideView(0.0, Cab.DefaultLookPitch, delta);
                Game.Rival.Rev(0.65);
                if (_time >= 0.8)
                {
                    Enter(RaceIntro.Stage.WordFirst);
                }
                break;
            }
            case RaceIntro.Stage.WordFirst:
            {
                GuideView(0.0, Cab.DefaultLookPitch, delta);
                if (_time >= 0.86)
                {
                    Enter(RaceIntro.Stage.Countdown);
                }
                break;
            }
            case RaceIntro.Stage.Countdown:
            {
                AdvanceCountdown();
                break;
            }
        }
        UpdateCabinPrompt();
        Game.UpdateHud();
    }

    internal void GuideView(double yaw, double pitch, double delta)
    {
        if (_manualLookLeft == 0.0)
        {
            Game.Cab.GuideView(yaw, pitch, delta);
        }
    }

    private void Enter(RaceIntro.Stage next)
    {
        CurrentStage = next;
        _time = 0.0;
        Game.Dashboard.ShowCabinPrompt("");
        switch (CurrentStage)
        {
            case RaceIntro.Stage.Map:
            {
                Game.Cab.PowerDisplay(false);
                break;
            }
            case RaceIntro.Stage.Speedometer:
            {
                Game.Cab.PowerDisplay(true);
                break;
            }
            case RaceIntro.Stage.Approach:
            {
                Game.Cab.SetServiceDoor(false);
                break;
            }
            case RaceIntro.Stage.LookLeft:
            {
                if (Game.Audio.IntroChallenge != null)
                {
                    Game.Audio.Play(AudioEvents.Event.IntroChallenge);
                }
                else
                {
                    Game.Rival.Honk();
                }
                break;
            }
            case RaceIntro.Stage.Rev:
            {
                Game.Audio.Play(AudioEvents.Event.IntroRev);
                Game.Rival.PlayRev();
                break;
            }
            case RaceIntro.Stage.WordBe:
            {
                Game.Dashboard.ShowIntroCard("БУДЬ");
                Game.Audio.Play(AudioEvents.Event.IntroWordBe);
                break;
            }
            case RaceIntro.Stage.CardPause:
            {
                Game.Dashboard.ShowIntroCard("");
                Game.Dashboard.SetIntroFade(1.0);
                break;
            }
            case RaceIntro.Stage.WordFirst:
            {
                Game.Dashboard.ShowIntroCard("ПЕРВЫМ", Colors.Red);
                Game.Audio.Play(AudioEvents.Event.IntroWordFirst);
                break;
            }
            case RaceIntro.Stage.Countdown:
            {
                Game.Dashboard.ShowIntroCard("");
                ShowCount(CountdownSeconds);
                Game.Audio.Music.StartCountdown();
                Game.Audio.Play(AudioEvents.Event.IntroCountdown);
                Game.Audio.Play(AudioEvents.Event.IntroRev);
                Game.Rival.PlayRev();
                break;
            }
            case RaceIntro.Stage.Complete:
            {
                _platform.QueueFree();
                Game.Dashboard.ShowCountdown(0);
                Game.Dashboard.SetRaceClockVisible(true);
                Game.Audio.Play(AudioEvents.Event.IntroGo);
                Game.LaunchRace();
                break;
            }
        }
    }

    private void UpdateCabinPrompt()
    {
        Camera3D camera = Game.Cab._camera;
        switch (CurrentStage)
        {
            case RaceIntro.Stage.Boarding:
            {
                var text = $"МЫШЬ — осмотреться\nПРОБЕЛ — гудок и ускоренная посадка пассажиров {Math.Min(_honks, RequiredHonks)}/{RequiredHonks}";
                Game.Dashboard.ShowCabinPrompt(text, camera, Game.Cab.SteeringHint);
                break;
            }
            case RaceIntro.Stage.Map:
            {
                Game.Dashboard.ShowCabinPrompt("Карта и расстояние до остановки", camera, Game.Cab.MapHint);
                break;
            }
            case RaceIntro.Stage.Speedometer:
            {
                Game.Dashboard.ShowCabinPrompt("Текущая скорость", camera, Game.Cab.SpeedometerHint);
                break;
            }
            case RaceIntro.Stage.WaitGas:
            {
                Game.Dashboard.ShowCabinPrompt("W — тронуться", camera, Game.Cab.WindshieldHint);
                break;
            }
            case RaceIntro.Stage.Challenge:
            {
                Game.Dashboard.ShowCabinPrompt("ПРОБЕЛ — принять вызов", camera, Game.Cab.SteeringHint);
                break;
            }
        }
    }

    private void BoardPassengers(double delta)
    {
        _boardingProgress += _platform.ServiceTime(delta);
        while (_boardingProgress >= BoardSeconds && _arrivals < _queueSize)
        {
            _boardingProgress -= BoardSeconds;
            Game.BoardPassenger(_platform, _arrivals);
            _arrivals += 1;
        }
        if (_arrivals < _queueSize)
        {
            _platform.ShowExchange(0, _arrivals, 0.0, _boardingProgress / BoardSeconds);
        }
        else
        {
            if (_platform.WaitingCount() > 0)
            {
                _platform.FinishService(0, _arrivals);
            }
            if (_honks >= RequiredHonks)
            {
                Enter(RaceIntro.Stage.Map);
            }
        }
    }

    private void ApproachLight(double delta)
    {
        var approach = Mathf.SmoothStep(0.0, 1.0, Math.Min(1.0, _time / ApproachSeconds));
        var nextProgress = Mathf.Lerp(StartPosition, 0.0, approach);
        double previousSpeed = Game.Speed;
        Game.Speed = (nextProgress - Game.Progress) / delta;
        Game.Progress = nextProgress;
        Game.Cab.Place(Game.Road.Sample(Game.Progress), Game.Lane, false, delta);
        Game.Cab.UpdatePitch((Game.Speed - previousSpeed) / delta, delta);
        GuideView(0.0, Cab.DefaultLookPitch, delta);
        Game.Traffic.StageOpening(Game.Road, Game.Progress, approach);
        Game.StreamCourse();
        if (approach >= 0.7)
        {
            Game.Rival.Show();
            var rivalProgress = Mathf.Lerp(-30.0, 0.8, Mathf.SmoothStep(0.7, 1.0, approach));
            double rivalSpeed = (rivalProgress - Game.Rival.Progress) / delta;
            Game.Rival.Launch(approach >= 1.0 ? 0.0 : Math.Max(0.0, rivalSpeed));
            Game.Rival.Progress = rivalProgress;
            Game.Rival.PlaceOnRoad(Game.Road, delta);
        }
        if (approach >= 1.0)
        {
            Game.Speed = 0.0;
            Game.Cab.UpdatePitch(0.0, 1.0);
            Enter(RaceIntro.Stage.LookLeft);
        }
    }

    private void ShowCount(int count)
    {
        _count = count;
        Game.Gates.ShowStartingCount(count);
        Game.Dashboard.ShowCountdown(count);
        if (count > 0)
        {
            Game.Audio.Play(AudioEvents.Event.IntroTick);
        }
    }

    private void AdvanceCountdown()
    {
        Game.Rival.Rev(1.0);
        var remaining = Math.Max(0, Mathf.CeilToInt(CountdownSeconds - _time - Epsilon));
        if (remaining != _count)
        {
            ShowCount(remaining);
        }
        if (remaining == 0)
        {
            Enter(RaceIntro.Stage.Complete);
        }
    }
}
