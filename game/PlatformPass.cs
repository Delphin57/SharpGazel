using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class PlatformPass : RefCounted
{
    public enum Stage
    {
        Off,
        Fading,
        Waiting,
        Passing,
    }

    private const double FadeOut = 0.52;
    private const double FadeIn = 0.17;
    private const double PassSpeed = 30.0;
    private const double PassEnd = 31.0;
    private const double FollowDistance = 42.0;
    internal static readonly double BayDivider = Road.ParkingX - Road.LaneWidth * 0.5;

    internal PlatformPass.Stage CurrentStage = PlatformPass.Stage.Off;
    internal int FollowingStop = -1;
    private bool _followedPlayer = false;
    private int _observedStop = -1;
    private bool _rivalEntered = false;
    private bool _played = false;
    private double _marker = 0.0;
    private double _elapsed = 0.0;

    internal bool IsFadingOrHidden()
    {
        return CurrentStage is PlatformPass.Stage.Fading or PlatformPass.Stage.Waiting;
    }

    internal bool Advance(Route game, double delta)
    {
        if (FollowingStop >= 0)
        {
            if (game.Rival.Checkpoint == FollowingStop && (game._playerServed[FollowingStop] || game.StopIndex == FollowingStop && game.Lane == Road.BusLane))
            {
                return false;
            }
            FollowingStop = -1;
        }
        if (CurrentStage == PlatformPass.Stage.Off)
        {
            ObserveBay(game);
            if (CurrentStage == PlatformPass.Stage.Off)
            {
                return false;
            }
        }
        Rival rival = game.Rival;
        if (IsFadingOrHidden() && (game.StopIndex != _observedStop || game.Lane != Road.BusLane))
        {
            rival.SetVisualAlpha(1.0);
            _played = false;
            CurrentStage = PlatformPass.Stage.Off;
            return false;
        }
        _elapsed += delta;
        switch (CurrentStage)
        {
            case PlatformPass.Stage.Fading:
            {
                rival.Progress = Math.Min(rival.Progress + rival.CurrentSpeed() * delta, Math.Max(rival.Progress, _marker - 6.0));
                rival.PlaceOnRoad(game.Road, 0.0);
                rival.SetVisualAlpha(1.0 - Mathf.SmoothStep(0.0, FadeOut, _elapsed));
                if (_elapsed >= FadeOut)
                {
                    CurrentStage = PlatformPass.Stage.Waiting;
                }
                break;
            }
            case PlatformPass.Stage.Waiting:
            {
                if (game.CurrentPhase == Route.Phase.Stopped && (game._exitTotal == 0 || game._exitProgress > 0.0 || game._exited > 0))
                {
                    StartPass(game);
                }
                break;
            }
            case PlatformPass.Stage.Passing:
            {
                var previous = rival.Progress;
                rival.Progress += PassSpeed * delta;
                rival.PlaceOnRoad(game.Road, 0.0);
                rival.SetVisualAlpha(Mathf.SmoothStep(0.0, FadeIn, _elapsed));
                if (previous < _marker && rival.Progress >= _marker)
                {
                    rival.SkipPlatform(false);
                }
                if (rival.Progress >= _marker + PassEnd)
                {
                    rival.SetVisualAlpha(1.0);
                    game.Traffic.ReleasePassingLane();
                    CurrentStage = PlatformPass.Stage.Off;
                }
                break;
            }
        }
        return true;
    }

    internal bool FinishFollowing(int stop)
    {
        if (FollowingStop != stop)
        {
            return false;
        }
        FollowingStop = -1;
        _followedPlayer = true;
        return true;
    }

    private void ObserveBay(Route game)
    {
        int stop = game.StopIndex;
        if (stop >= game._stopDistances.Count)
        {
            return;
        }
        if (_observedStop != stop)
        {
            _observedStop = stop;
            _rivalEntered = false;
            _played = false;
        }
        double marker = game._stopDistances[stop];
        Rival rival = game.Rival;
        // The split formation already owns its approach to the platform.
        if (game.Sequence.Late.ClaimsPlatform(stop) || game._platforms[stop].QueueTakenByRival || rival.Checkpoint > stop)
        {
            _rivalEntered = true;
            return;
        }
        if (rival.Checkpoint == stop && rival.Progress >= marker - Road.BayBefore && rival.Lateral >= BayDivider)
        {
            _rivalEntered = true;
        }
        if (_played || game.Lane != Road.BusLane || game.Cab._laneOffset < BayDivider)
        {
            return;
        }
        if (game.Progress < marker - Road.BayBefore || game.Progress > marker)
        {
            return;
        }
        double lead = game.Progress - rival.Progress;
        if (!_followedPlayer && rival.Checkpoint == stop && !rival.AtPlatform && rival.Passengers > 0 && lead > 0.0 && lead <= FollowDistance)
        {
            FollowingStop = stop;
            return;
        }
        if (_rivalEntered && !game.PlayerHasBayPriority())
        {
            return;
        }
        _played = true;
        _marker = marker;
        _elapsed = 0.0;
        CurrentStage = PlatformPass.Stage.Fading;
    }

    private void StartPass(Route game)
    {
        Rival rival = game.Rival;
        var leadTime = Math.Clamp(game._exitTotal * 0.14, 0.27, 0.66);
        var from = _marker - PassSpeed * leadTime;
        var lane = Road.RightLane;
        double rightLimit = game.Traffic.FrontLimit(from - 8.0, Road.LaneCenter(lane));
        double leftLimit = game.Traffic.FrontLimit(from - 8.0, Road.LaneCenter(lane - 1));
        if (rightLimit < _marker + PassEnd && leftLimit > rightLimit)
        {
            lane -= 1;
        }
        game.Traffic.ReservePassingLane(lane, from - 8.0, _marker + PassEnd + 8.0, game.Progress);
        rival.AtPlatform = false;
        rival.Checkpoint = _observedStop;
        rival.Progress = from;
        rival.TravelLane = lane;
        rival.Lateral = Road.LaneCenter(lane);
        rival.Launch(PassSpeed);
        rival.PlaceOnRoad(game.Road, 0.0);
        rival.PlayPass();
        _elapsed = 0.0;
        CurrentStage = PlatformPass.Stage.Passing;
    }
}
