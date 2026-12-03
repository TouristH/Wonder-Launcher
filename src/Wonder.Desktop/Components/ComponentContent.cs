// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop.Components;

internal sealed class ComponentPresentationContext(ComponentDefinition definition, bool preview,
    Func<IReadOnlyDictionary<string, string>> values, Action<string, string?> invoke, Geometry? outline = null,
    Action? openDetails = null)
{
    public ComponentDefinition Definition { get; } = definition;
    public bool IsPreview { get; } = preview;
    public Geometry? Outline { get; } = outline;
    public IReadOnlyDictionary<string, string> Values => values();
    public string Get(string key, string fallback = "") => Values.GetValueOrDefault(key, fallback);
    public void Invoke(string action, string? value = null) { if (!IsPreview) invoke(action, value); }
    public void OpenDetails() { if (!IsPreview) openDetails?.Invoke(); }
}

/// <summary>Desktop-only presentation adapter. It owns controls and optional view-local subscriptions.</summary>
internal sealed class ComponentContent(Control control, Action? refresh = null, Action<bool>? select = null,
    Func<Point, bool>? canStartDrag = null, Action? dispose = null, Control? focusTarget = null) : IDisposable
{
    public Control Control { get; } = control;
    public Control? FocusTarget { get; } = focusTarget ?? control as Button;
    public void Refresh() => refresh?.Invoke();
    public void SetSelected(bool value) => select?.Invoke(value);
    public bool CanStartDrag(Point point) => canStartDrag?.Invoke(point) ?? true;
    public void Dispose() => dispose?.Invoke();

    public static ComponentContent Text(ComponentPresentationContext context, string text)
    {
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(16) };
        body.Children.Add(PageStyles.SectionTitle(context.Definition.Title));
        body.Children.Add(PageStyles.Body(text));
        return Card(body);
    }

    public static ComponentContent ActionCard(ComponentPresentationContext context, Control body, string label, string action,
        Action refresh, Func<bool>? enabled = null, Func<string>? description = null) =>
        ActionCard(context, body, label, _ => context.Invoke(action), refresh, enabled, description);

    internal static ComponentContent SummaryBar(ComponentPresentationContext context, string label,
        Func<IReadOnlyDictionary<string, string>, string> summary, Action<Button> open,
        Func<IReadOnlyDictionary<string, string>, string>? description = null)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10,
            VerticalAlignment = VerticalAlignment.Center };
        var title = PageStyles.Body(context.Definition.Title, TextTone.Accent);
        title.FontWeight = FontWeight.SemiBold;
        title.MaxLines = 1;
        row.Children.Add(title);
        var text = PageStyles.Body("");
        text.MaxLines = 1;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        var help = label;
        return ActionCard(context, row, label, open, () =>
        {
            var values = context.Values;
            text.Text = summary(values);
            help = description?.Invoke(values) ?? text.Text;
        }, description: () => help);
    }

    private static ComponentContent ActionCard(ComponentPresentationContext context, Control body, string label,
        Action<Button> open, Action refresh, Func<bool>? enabled = null, Func<string>? description = null)
    {
        body.IsHitTestVisible = false;
        var surface = new Border { CornerRadius = PageStyles.CardRadius, ClipToBounds = true };
        surface.Child = new GlassSurface(surface, WonderMotion.Clock) { Padding = new Thickness(16, 12), Child = body };
        // Keep pointer hits stable while the painted surface shrinks during a press.
        var hitTarget = new Border { Background = Brushes.Transparent, CornerRadius = surface.CornerRadius, Child = surface };
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            // The inner surface owns press feedback; Fluent must not scale the hit target too.
            RenderTransform = new MatrixTransform(Matrix.Identity),
            Template = new FuncControlTemplate<Button>((_, _) => hitTarget)
        };
        Wonder.UI.Avalonia.SurfaceFeedback.Attach(surface, WonderMotion.Clock, button);
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => { if (!context.IsPreview) open(button); };
        var selected = false;
        var theme = Palette.Root;
        button.ResourcesChanged += (_, _) =>
        {
            theme = WonderThemeResources.Find(button) ?? Palette.Root;
            Paint();
        };
        void Paint()
        {
            surface.Background = button.IsPressed ? theme.Pressed : button.IsPointerOver ? theme.Hover : theme.Materials.GlassFace;
            surface.BorderBrush = selected || button.IsFocused ? theme.Materials.ActiveGlassRim : button.IsPointerOver ? theme.Materials.HoverRim : theme.Materials.GlassRim;
            surface.BorderThickness = new Thickness(selected || button.IsFocused ? 2 : 1);
            body.Opacity = button.IsEnabled || context.IsPreview ? 1 : .55;
        }
        button.PropertyChanged += (_, args) =>
        {
            if (args.Property == Button.IsPressedProperty || args.Property == Button.IsPointerOverProperty ||
                args.Property == Button.IsFocusedProperty || args.Property == Button.IsEnabledProperty) Paint();
        };
        void Update()
        {
            refresh();
            button.IsEnabled = !context.IsPreview && (enabled?.Invoke() ?? true);
            var help = description?.Invoke() ?? context.Definition.Description;
            AutomationProperties.SetHelpText(button, help);
            ToolTip.SetTip(button, help);
            Paint();
        }
        Update();
        return new ComponentContent(button, Update, value => { selected = value; Paint(); });
    }

    internal static ComponentContent Card(Control body, Action? refresh = null, Func<Point, bool>? canStartDrag = null,
        Action? dispose = null, Control? focusTarget = null)
    {
        var border = new Border
        {
            CornerRadius = PageStyles.CardRadius, ClipToBounds = true
        };
        border.Child = new GlassSurface(border, WonderMotion.Clock) { Child = body };
        var selected = false;
        void Paint()
        {
            var materials = (WonderThemeResources.Find(border) ?? Palette.Root).Materials;
            border.Background = materials.RaisedCard;
            border.BorderBrush = selected ? materials.ActiveGlassRim : materials.GlassRim;
            border.BorderThickness = new Thickness(selected ? 2 : 1);
        }
        Paint();
        border.ResourcesChanged += (_, _) => Paint();
        return new ComponentContent(border, refresh, value => { selected = value; Paint(); }, canStartDrag, dispose, focusTarget);
    }
}
