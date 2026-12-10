using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RaceGates : Node3D
{
    private static readonly PackedScene Signal = GD.Load<PackedScene>("res://new_models/models1/svetofor.fbx");
    private static readonly Font VcrFont = GD.Load<Font>("res://fonts/vcrosdmonorus_vhsicons.ttf");
    private static readonly List<string> LensNames = ["Cylinder_002", "Cylinder", "Cylinder_011"];

    public enum Light
    {
        Red,
        Yellow,
        Green,
    }

    private sealed partial class SignalHead : Node3D
    {
        internal List<MeshInstance3D> Lamps = [];
    }

    private Node3D _intro;
    private List<StandardMaterial3D> _lit = [];
    private StandardMaterial3D _unlit = Blocks.Material(new Color("344549"));
    private StandardMaterial3D _frame = Blocks.Material(new Color("243b43"));

    public override void _Ready()
    {
        List<Color> colors = [new Color("fc5b51"), new Color("ffd261"), new Color("6becac")];
        foreach (Color color in colors)
        {
            var surface = Blocks.Material(color);
            surface.EmissionEnabled = true;
            surface.Emission = color;
            surface.EmissionEnergyMultiplier = 0.6f;
            _lit.Add(surface);
        }
        _intro = CreateSignal(Transform3D.Identity);
        _intro.Name = "StartSignal";
    }

    internal void ShowStartingCount(int count)
    {
        var light = RaceGates.Light.Red;
        if (count == 1)
        {
            light = RaceGates.Light.Yellow;
        }
        else if (count == 0)
        {
            light = RaceGates.Light.Green;
        }
        SetSignal(_intro, light);
    }

    internal Node3D CreateSignal(Transform3D at)
    {
        var gate = new RaceGates.SignalHead();
        gate.Name = "RouteSignal";
        gate.Transform = at;
        AddChild(gate, true);
        var stripe = Blocks.Material(new Color("ede8cc"));
        Blocks.Box(gate, "StopLine", new Vector3((float)(Road.LaneWidth * Road.LaneCount), 0.02f, 0.43f), new Vector3(0, 0.018f, 0), stripe);

        var model = Signal.Instantiate() as Node3D;
        model.Position = new Vector3(8.76f, 0, -8.2f);
        model.Rotation = model.Rotation with { Y = (float)(-Math.PI * 0.5) };
        gate.AddChild(model);
        var support = model.GetNode("Cube_008") as MeshInstance3D;
        ModelParts.Paint(support, 0, new Color("243b43"));
        var housing = model.GetNode("Cube_007") as MeshInstance3D;
        ModelParts.Paint(housing, 0, new Color("243b43"));
        double headZ = housing.Position.Z;
        var head = new Node3D();
        model.AddChild(head);
        housing.Reparent(head, false);
        foreach (string lensName in LensNames)
        {
            model.GetNode(lensName).Reparent(head, false);
        }

        for (int lane = 0; lane < Road.LaneCount; lane++)
        {
            Node3D laneHead = lane == 0 ? head : head.Duplicate() as Node3D;
            laneHead.Name = $"Lane{lane + 1}Signal";
            if (lane != 0)
            {
                model.AddChild(laneHead);
            }
            laneHead.Position = laneHead.Position with { Z = (float)(model.Position.X - headZ - Road.LaneCenter(lane)) };
            foreach (string lensName in LensNames)
            {
                gate.Lamps.Add(laneHead.GetNode(lensName) as MeshInstance3D);
            }
        }
        SetSignal(gate, RaceGates.Light.Red);
        return gate;
    }

    internal void SetSignal(Node3D signalRoot, RaceGates.Light light)
    {
        var gate = signalRoot as RaceGates.SignalHead;
        for (int index = 0; index < gate.Lamps.Count; index++)
        {
            var color = index % _lit.Count;
            gate.Lamps[index].MaterialOverride = color == (int)light ? _lit[color] : _unlit;
        }
    }

    internal Node3D PlaceFinish(Transform3D at)
    {
        var gate = new Node3D();
        gate.Name = "FinishGate";
        gate.Transform = at;
        AddChild(gate);
        var mint = Blocks.Material(new Color("539387"));
        var cream = Blocks.Material(new Color("f0e5cc"));
        foreach (int side in new int[] { -1, 1 })
        {
            Blocks.Box(gate, "FinishPost", new Vector3(0.34f, 4.8f, 0.36f), new Vector3((float)(8.63 * side), 2.4f, 0), mint);
        }
        Blocks.Box(gate, "FinishBeam", new Vector3(17.6f, 0.82f, 0.46f), new Vector3(0, 4.54f, 0), _frame);
        var finishText = new Label3D();
        finishText.Text = "КОНЕЧНАЯ";
        finishText.Font = VcrFont;
        finishText.FontSize = 54;
        finishText.PixelSize = 0.011f;
        finishText.OutlineSize = 0;
        finishText.Modulate = new Color("51ff6a");
        finishText.Position = new Vector3(0, 4.56f, 0.244f);
        gate.AddChild(finishText);
        for (int row = 0; row < 2; row++)
        {
            for (int tile = 0; tile < 16; tile++)
            {
                if ((row + tile) % 2 == 0)
                {
                    Blocks.Box(gate, "FinishPaint", new Vector3(0.83f, 0.016f, 0.36f), new Vector3((float)((tile - 7.5) * 0.83), 0.02f, (float)((row - 0.5) * 0.36)), cream);
                }
            }
        }
        return gate;
    }
}
