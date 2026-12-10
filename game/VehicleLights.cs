using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class VehicleLights : Node3D
{
    private static readonly Color WarmWhite = new Color("fff0c8");

    private bool HighBeam = false;
    private StandardMaterial3D _lenses;
    private List<SpotLight3D> _beams = [];

    internal void Setup(Aabb bounds)
    {
        Name = "Headlights";
        _lenses = Blocks.Material(WarmWhite);
        _lenses.EmissionEnabled = true;
        _lenses.Emission = WarmWhite;
        double lampX = bounds.GetCenter().X;
        var lampY = bounds.Position.Y + bounds.Size.Y * 0.32;
        var lampZ = bounds.Position.Z - 0.05;
        foreach (double side in new double[] { -1.0, 1.0 })
        {
            var center = new Vector3((float)(lampX + side * bounds.Size.X * 0.36), (float)lampY, (float)lampZ);
            Blocks.Box(this, "Lens", new Vector3((float)(bounds.Size.X * 0.13), (float)(bounds.Size.Y * 0.085), 0.10f), center, _lenses);
            AddBeam(center);
        }
        ApplyLowBeam();
    }

    private void ApplyLowBeam()
    {
        HighBeam = false;
        _lenses.EmissionEnergyMultiplier = 1.15f;
        ConfigureBeams(29.0, 33.0, 1.35, -0.085);
    }

    internal void SetHighBeam(bool active)
    {
        if (HighBeam == active)
        {
            return;
        }
        if (active)
        {
            HighBeam = true;
            _lenses.EmissionEnergyMultiplier = 4.9f;
            ConfigureBeams(63.0, 24.0, 7.6, -0.035);
        }
        else
        {
            ApplyLowBeam();
        }
    }

    private void AddBeam(Vector3 center)
    {
        var beam = new SpotLight3D();
        beam.Position = center;
        beam.LightColor = WarmWhite;
        beam.SpotAttenuation = 0.85f;
        beam.SpotAngleAttenuation = 0.6f;
        beam.ShadowEnabled = false;
        AddChild(beam);
        _beams.Add(beam);
    }

    internal void ConfigureBeams(double reach, double angle, double energy, double pitch)
    {
        foreach (SpotLight3D beam in _beams)
        {
            beam.SpotRange = (float)reach;
            beam.SpotAngle = (float)angle;
            beam.LightEnergy = (float)energy;
            beam.Rotation = beam.Rotation with { X = (float)pitch };
        }
    }
}
