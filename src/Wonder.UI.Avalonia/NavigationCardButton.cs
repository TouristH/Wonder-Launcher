// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace Wonder.UI.Avalonia;

/// <summary>A theme-aware navigation action with its own selection and optional compact presentation.</summary>
public sealed class NavigationCardButton : Button
{
    private readonly Border _surface;
    private readonly StackPanel _body;
    private readonly TextBlock _title, _caption;
    private readonly TextBlock? _detail;
    private bool _selected;
    public bool Selected { get => _selected; set { _selected = value; Classes.Set("selected", value); Paint(); } }

    public NavigationCardButton(MotionClock clock, string automationName, string title, string subtitle, string? detail, Action onClick)
    {
        AutomationProperties.SetName(this, automationName);
        Click += (_, _) => onClick();
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        MinHeight = 88;
        var body = _body = new StackPanel { Spacing = 9 };
        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,20") };
        _title = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
        heading.Children.Add(_title);
        var arrow = PageStyles.Chevron();
        Grid.SetColumn(arrow, 1); heading.Children.Add(arrow); body.Children.Add(heading);
        _caption = PageStyles.Hint(subtitle); body.Children.Add(_caption);
        if (!string.IsNullOrWhiteSpace(detail))
        {
            _detail = PageStyles.Hint(detail); _detail.MaxLines = 2; _detail.TextTrimming = TextTrimming.CharacterEllipsis; body.Children.Add(_detail);
        }
        _surface = new Border { CornerRadius = PageStyles.CardRadius, BorderThickness = new Thickness(1), Padding = new Thickness(18, 15), Child = body };
        SurfaceFeedback.Attach(_surface, clock, this);
        // Keep pointer hits stable while the painted surface shrinks during a press.
        var hitTarget = new Border { Background = Brushes.Transparent, CornerRadius = _surface.CornerRadius, Child = _surface };
        Template = new FuncControlTemplate<Button>((_, _) => hitTarget);
        ToolTip.SetTip(this, string.Join("\n", new[] { title, subtitle, detail }.Where(x => !string.IsNullOrWhiteSpace(x))));
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsPointerOverProperty || e.Property == IsPressedProperty || e.Property == IsFocusedProperty || e.Property == IsEnabledProperty) Paint();
        };
        ResourcesChanged += (_, _) => Paint();
        Paint();
    }

    public void SetCompact(bool compact)
    {
        _body.VerticalAlignment = VerticalAlignment.Center;
        _body.Spacing = compact ? 6 : 9;
        _title.MaxLines = compact ? 1 : 2;
        _title.TextWrapping = compact ? TextWrapping.NoWrap : TextWrapping.Wrap;
        _caption.MaxLines = compact ? 2 : 3;
        _caption.TextTrimming = TextTrimming.CharacterEllipsis;
        if (_detail is not null)
        {
            _detail.MaxLines = compact ? 1 : 2;
            _detail.TextWrapping = compact ? TextWrapping.NoWrap : TextWrapping.Wrap;
        }
    }

    private void Paint()
    {
        if (WonderThemeResources.Find(this) is { } theme)
        {
            _title.Foreground = theme.Text;
            _caption.Foreground = theme.Accent;
            _surface.Background = IsPressed ? theme.Pressed : IsPointerOver ? theme.Materials.HoverFace :
                _selected ? theme.Materials.GlassFace : theme.Materials.FrostedCard;
            _surface.BorderBrush = IsFocused || _selected ? theme.Materials.ActiveGlassRim :
                IsPointerOver ? theme.Materials.HoverRim : theme.Materials.GlassRim;
        }
        _surface.BorderThickness = new Thickness(IsFocused || _selected ? 2 : 1);
        _surface.Opacity = IsEnabled ? 1 : .5;
    }
}
