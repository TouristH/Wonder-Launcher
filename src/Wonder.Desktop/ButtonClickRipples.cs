// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace Wonder.Desktop;

internal static class ButtonClickRipples
{
    private static readonly ConditionalWeakTable<Button, State> States = new();
    private static bool _initialized;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        InputElement.PointerPressedEvent.AddClassHandler<Button>((button, e) =>
        {
            if (button.ClickMode == ClickMode.Press && e.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
                RememberOrigin(button, e);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerReleasedEvent.AddClassHandler<Button>((button, e) =>
        {
            if (button.ClickMode == ClickMode.Release && e.InitialPressMouseButton == MouseButton.Left)
                RememberOrigin(button, e);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        Button.ClickEvent.AddClassHandler<Button>((button, e) =>
        {
            if (e.Source == button && button is not ShapeButton) Show(button);
        }, handledEventsToo: true);
    }

    private static void RememberOrigin(Button button, PointerEventArgs e)
    {
        if (button is ShapeButton) return;
        var state = States.GetOrCreateValue(button);
        state.Origin = e.GetPosition(button);
        var generation = ++state.Generation;
        Dispatcher.UIThread.Post(() => { if (state.Generation == generation) state.Origin = null; });
    }

    private static void Show(Button button)
    {
        var size = button.Bounds.Size;
        if (!button.IsEffectivelyVisible || size.Width <= 0 || size.Height <= 0 || !AnimationsEnabled() || AdornerLayer.GetAdornerLayer(button) is not { } layer) return;
        var state = States.GetOrCreateValue(button);
        var origin = state.Origin ?? new Point(size.Width / 2, size.Height / 2);
        state.Origin = null;
        state.RemoveActive?.Invoke();
        var clip = new RectangleGeometry(new Rect(size), button.CornerRadius.TopLeft, button.CornerRadius.TopLeft);
        var ripple = new ClickRipple(WonderMotion.Clock, clip, () => button.IsEffectivelyVisible);
        state.RemoveActive = Remove;
        AdornerLayer.SetAdornedElement(ripple, button);
        AdornerLayer.SetIsClipEnabled(ripple, true);
        layer.Children.Add(ripple);
        button.DetachedFromVisualTree += Detach;
        ripple.Finished += Remove;
        ripple.Start(origin);

        void Detach(object? sender, VisualTreeAttachmentEventArgs args) => Remove();
        void Remove()
        {
            ripple.Finished -= Remove;
            button.DetachedFromVisualTree -= Detach;
            state.RemoveActive = null;
            layer.Children.Remove(ripple);
        }
    }

    internal static bool AnimationsEnabled() => ClickRipple.AnimationsEnabled(WonderMotion.Clock);

    private sealed class State
    {
        public Point? Origin;
        public int Generation;
        public Action? RemoveActive;
    }
}
