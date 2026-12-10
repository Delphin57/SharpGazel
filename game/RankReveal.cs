using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class RankReveal : Control
{
    private static readonly Dictionary<string, Color> RankColors = new()
    {
        ["D"] = new Color("999999"),
        ["C"] = new Color("00d9ff"),
        ["B"] = new Color("33ff33"),
        ["A"] = new Color("bf2eff"),
        ["S"] = Colors.Yellow,
    };
    private static readonly Vector2 BadgeSize = new Vector2(400, 370);
    private static readonly Vector2 RevealCenter = new Vector2(640, 350);
    private static readonly Vector2 DockCenter = new Vector2(981, 373);

    private TextureRect _glow = new();
    private ResultsLine _glyph = new();
    private ResultsLine _caption = new();

    public override void _Ready()
    {
        MouseFilter = Control.MouseFilterEnum.Ignore;
        Size = BadgeSize;
        PivotOffset = Size * 0.5f;
        var gradient = new Gradient();
        gradient.Offsets = [0.0f, 0.26f, 0.64f, 1.0f];
        gradient.Colors = [new Color(1, 1, 1, 0.42f), new Color(1, 1, 1, 0.24f), new Color(1, 1, 1, 0.06f), new Color(1, 1, 1, 0)];
        var texture = new GradientTexture2D();
        texture.Width = 256;
        texture.Height = 256;
        texture.Fill = GradientTexture2D.FillEnum.Radial;
        texture.FillFrom = new Vector2(0.5f, 0.5f);
        texture.FillTo = new Vector2(1.0f, 0.5f);
        texture.Gradient = gradient;
        _glow.Texture = texture;
        _glow.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        _glow.MouseFilter = Control.MouseFilterEnum.Ignore;
        _glow.Size = new Vector2(348, 348);
        _glow.Position = (Size - _glow.Size) * 0.5f;
        AddChild(_glow);
        _caption.Position = new Vector2(60, 35);
        _caption.Size = new Vector2(280, 44);
        _caption.Configure("РАНГ", 29, Colors.White, HorizontalAlignment.Center, 1.33);
        AddChild(_caption);
        _glyph.Position = new Vector2(55, 75);
        _glyph.Size = new Vector2(290, 235);
        _glyph.Configure("", 214, Colors.White, HorizontalAlignment.Center, 4.07);
        AddChild(_glyph);
        Hide();
    }

    internal void SetRank(string value)
    {
        _glow.Modulate = RankColors[value];
        _glyph.SetText(value);
    }

    internal void Animate(double age)
    {
        if (age < 0.0)
        {
            Hide();
            return;
        }
        Show();
        var settle = Mathf.SmoothStep(0.63, 1.40, age);
        Position = RevealCenter.Lerp(DockCenter, (float)settle) - PivotOffset;
        Scale = Vector2.One * (float)Mathf.Lerp(2.05, 1.0, settle);
        Modulate = Modulate with { A = (float)(Mathf.Lerp(0.22, 1.0, Mathf.SmoothStep(0.0, 0.18, age))) };
        _glyph.Animate(age);
        _caption.Animate(age);
    }
}
