using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

[GlobalClass]
public partial class VisualEffects : Resource
{
    [ExportGroup("Posterization")]
    [Export]
    public bool Posterization = true;
    [Export(PropertyHint.Range, "2,64,1")]
    public int ColorLevels = 12;
    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public double PosterizationStrength = 0.9;
    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public double Dithering = 0.3;

    [ExportGroup("Pixelation")]
    [Export]
    public bool Pixelation = true;
    [Export(PropertyHint.Range, "120,1080,1")]
    public int PixelHeight = 480;

    [ExportGroup("Field of view")]
    [Export]
    public bool DynamicFov = true;
    [Export(PropertyHint.Range, "55.0,110.0,1.0")]
    public double BaseFov = 73.0;
    [Export(PropertyHint.Range, "55.0,125.0,1.0")]
    public double MaximumFov = 98.0;
    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public double MotionBlur = 1.0;

    [ExportGroup("Vignette")]
    [Export(PropertyHint.Range, "0.0,0.25,0.005")]
    public double VignetteStrength = 0.085;

    [ExportGroup("Speed lines")]
    [Export]
    public bool SpeedLines = true;
    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public double LineThreshold = 0.41;
    [Export(PropertyHint.Range, "0.0,2.0,0.05")]
    public double LineIntensity = 1.0;
    [Export(PropertyHint.Range, "1,42,1")]
    public int LineCount = 42;
    [Export(PropertyHint.Range, "0.2,3.0,0.05")]
    public double LineSpeed = 1.0;
    [Export]
    public Color LineColor = new Color("eaf4f5");

    [ExportGroup("Camera motion")]
    [Export(PropertyHint.Range, "0.0,3.0,0.05")]
    public double CameraShake = 1.0;
    [Export(PropertyHint.Range, "0.2,3.0,0.05")]
    public double ShakeFrequency = 1.0;
    [Export(PropertyHint.Range, "0.0,3.0,0.05")]
    public double ImpactShake = 1.0;
    [Export(PropertyHint.Range, "0.0,3.0,0.05")]
    public double CameraSway = 1.0;
    [Export(PropertyHint.Range, "0.2,3.0,0.05")]
    public double SwayFrequency = 1.0;
    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public double IdleSway = 0.4;
}
