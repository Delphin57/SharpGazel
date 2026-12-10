using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SharpGazel;

public partial class TextButton : Button
{
    private const double HoverScale = 1.07;
    private const double HoverSeconds = 0.16;

    private Tween _scaleTween;

    public override void _Ready()
    {
        var empty = new StyleBoxEmpty();
        foreach (string state in new string[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
        {
            AddThemeStyleboxOverride(state, empty);
        }
        foreach (string color in new string[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_disabled_color", "font_focus_color" })
        {
            AddThemeColorOverride(color, Colors.White);
        }
        MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        Resized += UpdatePivot;
        MouseEntered += OnHover;
        MouseExited += () => AnimateScale(false);
        FocusEntered += RefreshHover;
        FocusExited += RefreshHover;
        UpdatePivot();
    }

    internal void RefreshHover()
    {
        AnimateScale(IsHovered());
    }

    private void UpdatePivot()
    {
        PivotOffset = new Vector2((float)(Alignment == HorizontalAlignment.Left ? 0.0 : Size.X * 0.5), (float)(Size.Y * 0.5));
    }

    private void OnHover()
    {
        if (!Disabled)
        {
            GameSettings.Instance.PlayButtonHover();
        }
        AnimateScale(true);
    }

    private void AnimateScale(bool hovered)
    {
        if (_scaleTween != null)
        {
            _scaleTween.Kill();
        }
        var active = !Disabled && (hovered || HasFocus(true));
        var target = Vector2.One * (float)(active ? HoverScale : 1.0);
        _scaleTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _scaleTween.TweenProperty(this, "scale", target, HoverSeconds);
    }
}
