using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace SharpGazel;

public partial class RaceLoading : CanvasLayer
{
    private const string LoaderName = "RaceLoading";
    private const string AssetsPath = "res://game/race_assets.tres";
    private const string RaceScene = "res://game/main.tscn";
    private const string MenuScene = "res://game/menu.tscn";
    private const double FrameBudgetMilliseconds = 6.0;

    private string _scenePath;
    private Label _status;
    private Resource _assets;

    internal static bool IsActive(SceneTree tree) => tree.Root.HasNode(LoaderName);

    internal static void Start(SceneTree tree, string scenePath = RaceScene)
    {
        if (IsActive(tree))
            return;

        var loading = new RaceLoading { Name = LoaderName, _scenePath = scenePath };
        tree.Root.AddChild(loading);
    }

    public override void _Ready()
    {
        Layer = 100;
        ProcessMode = ProcessModeEnum.Always;

        var backdrop = new ColorRect { Color = new Color("161817") };
        AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        backdrop.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _status = new Label { Text = "Загрузка маршрута…" };
        _status.AddThemeFontOverride("font", CabDisplay.Font);
        _status.AddThemeFontSizeOverride("font_size", 32);
        center.AddChild(_status);

        LoadRace();
    }

    private async void LoadRace()
    {
        SceneTree tree = GetTree();
        bool wasPaused = tree.Paused;
        bool was3DDisabled = tree.Root.Disable3D;
        bool switchedScene = false;
        tree.Paused = true;
        tree.Root.Disable3D = true;
        try
        {
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            // Only asset resources are read on the worker. Scene creation and texture edits stay on the main thread.
            var load = Task.Run(() => GD.Load<Resource>(AssetsPath));
            while (!load.IsCompleted)
                await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            _assets = await load ?? throw new InvalidOperationException($"Could not load {AssetsPath}.");
            _status.Text = "Подготовка текстур…";
            await RunInSlices(tree, PreparePalettes());

            _status.Text = "Подготовка маршрута…";
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            // Scene resources with managed scripts are opened on the main thread.
            var packedRace = GD.Load<PackedScene>(_scenePath)
                ?? throw new InvalidOperationException($"Could not load {_scenePath}.");
            Error error = tree.ChangeSceneToPacked(packedRace);
            if (error != Error.Ok)
                throw new InvalidOperationException($"Could not open {_scenePath}: {error}.");
            switchedScene = true;

            await ToSignal(tree, SceneTree.SignalName.SceneChanged);
            var route = (Route)tree.CurrentScene;
            await RunInSlices(tree, route.PrepareRace());

            if (DisplayServer.GetName() != "headless" && !was3DDisabled)
            {
                _status.Text = "Подготовка эффектов…";
                await WarmEventMaterials(tree, route);
                tree.Root.Disable3D = false;
                await WarmRaceView(tree, route);
            }
        }
        catch (Exception error)
        {
            GD.PushError($"Race loading failed: {error.Message}");
            if (switchedScene)
                tree.ChangeSceneToFile(MenuScene);
        }
        finally
        {
            _assets = null;
            tree.Root.Disable3D = was3DDisabled;
            tree.Paused = wasPaused;
            QueueFree();
        }
    }

    private IEnumerable PreparePalettes()
    {
        foreach (Variant model in _assets.GetMeta("models").AsGodotArray())
        {
            foreach (object step in ModelParts.PreparePalettes((PackedScene)model.AsGodotObject()))
                yield return step;
        }
    }

    private async Task RunInSlices(SceneTree tree, IEnumerable steps)
    {
        long start = Stopwatch.GetTimestamp();
        foreach (object _ in steps)
        {
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds < FrameBudgetMilliseconds)
                continue;

            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            start = Stopwatch.GetTimestamp();
        }
    }

    private async Task WarmEventMaterials(SceneTree tree, Route route)
    {
        if (!route.Sequence.Late.Events.Encounters.Any(encounter => encounter.Kind == CourseEvents.Kind.Finale))
            return;

        var warmup = new EventWarmup(route.SpeedView.WorldEnvironment.Environment);
        AddChild(warmup.Viewport);
        try
        {
            route.Rival.WarmRockets(warmup);
            await RenderBatch(tree, warmup);
            warmup.AddExplosion(route.Traffic.CreateExplosion());
            await RenderBatch(tree, warmup);
        }
        finally
        {
            warmup.Viewport.QueueFree();
        }
    }

    private async Task WarmRaceView(SceneTree tree, Route route)
    {
        var late = route.Sequence.Late;
        route.SpeedView.UpdateMirrors(warmAll: true);
        if (late.Events.Encounters.Any(encounter => encounter.Kind == CourseEvents.Kind.Orb))
        {
            try
            {
                // Draw the beam light against the actual road and cars, including the mirror views.
                Vector3 ahead = route.Road.Sample(route.Progress + 21.0).Origin;
                late.PreviewOrb(ahead, opaque: false);
                await RenderFrame(tree);
                late.PreviewOrb(ahead, opaque: true);
                await RenderFrame(tree);
                var behind = route.Cab.GlobalPosition + route.Cab.GlobalBasis.Z * 18.0f;
                late.PreviewOrb(behind, opaque: true);
                await RenderFrame(tree);
            }
            finally
            {
                late.EndOrbPreview();
            }
        }
        route.SpeedView.UpdateMirrors();
        await RenderFrame(tree);
    }

    private async Task RenderBatch(SceneTree tree, EventWarmup warmup)
    {
        warmup.Viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        await RenderFrame(tree);
        warmup.Viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        warmup.Clear();
    }

    private async Task RenderFrame(SceneTree tree)
    {
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
