using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class ResultsLine : Control
{
    internal static readonly Font Font = GD.Load<Font>("res://fonts/vcrosdmonorus_vhsicons.ttf");

    internal string Text = "";
    internal Color Tint = Colors.White;
    private int _fontSize = 24;
    private HorizontalAlignment _alignment = HorizontalAlignment.Left;
    private double _phase = 0.0;
    private double _motionTime = 0.0;
    private List<string> _words = new();
    private List<float> _widths = new();
    private double _width = 0.0;
    private double _space = 0.0;

    internal void Configure(string value, int fontSize, Color color, HorizontalAlignment alignment, double phase)
    {
        MouseFilter = Control.MouseFilterEnum.Ignore;
        _fontSize = fontSize;
        Tint = color;
        _alignment = alignment;
        _phase = phase;
        _space = Font.GetStringSize(" ", HorizontalAlignment.Left, -1, _fontSize).X;
        SetText(value);
    }

    internal void SetText(string value)
    {
        if (Text == value)
        {
            return;
        }
        Text = value;
        AccessibilityName = Text;
        _words = new List<string>(value.Split(" ", StringSplitOptions.RemoveEmptyEntries));
        _widths.Clear();
        _width = Math.Max(0.0, (_words.Count - 1) * _space);
        for (int index = 0; index < _words.Count; index++)
        {
            float width = Font.GetStringSize(_words[index], HorizontalAlignment.Left, -1, _fontSize).X;
            _widths.Add(width);
            _width += width;
        }
        QueueRedraw();
    }

    internal void Animate(double time)
    {
        _motionTime = time;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var left = 0.0;
        if (_alignment == HorizontalAlignment.Center)
        {
            left = (Size.X - _width) * 0.5;
        }
        else if (_alignment == HorizontalAlignment.Right)
        {
            left = Size.X - _width;
        }
        var baseline = Font.GetAscent(_fontSize) - Font.GetHeight(_fontSize) * 0.5;
        for (int index = 0; index < _words.Count; index++)
        {
            var phase = _phase + index * 2.37;
            var drift = new Vector2((float)(Math.Sin(_motionTime * 2.23 + phase) * 0.32), (float)(Math.Cos(_motionTime * 2.71 + phase) * 0.38));
            var center = new Vector2((float)(left + _widths[index] * 0.5), (float)(Size.Y * 0.5));
            DrawSetTransform(center + drift, (float)(Math.Sin(_motionTime * 2.04 + phase) * 0.003));
            DrawString(Font, new Vector2((float)(-_widths[index] * 0.5), (float)baseline), _words[index], HorizontalAlignment.Left, -1, _fontSize, Tint);
            left += _widths[index] + _space;
        }
        DrawSetTransform(Vector2.Zero);
    }
}
