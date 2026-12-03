// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace Wonder.UI.Avalonia;

public enum TextTone { Primary, Muted, Accent, Error }

/// <summary>Page controls resolve their semantic brushes from the nearest installed Wonder theme.</summary>
public static class PageStyles
{
    public static readonly FontFamily MonoFamily = new(WonderDesignTokens.MonoFamily);
    public static readonly CornerRadius CardRadius = new(WonderDesignTokens.CardRadius);

    public static void ApplyWindowTheme(Window window)
    {
        BindBrush(window, Window.BackgroundProperty, WonderThemeResources.BackgroundKey);
        BindBrush(window, Window.ForegroundProperty, WonderThemeResources.TextKey);
    }

    public static TextBlock PageTitle(string text, TextTone tone = TextTone.Primary) => Heading(text, WonderDesignTokens.PageTitleSize, tone);
    public static TextBlock DialogTitle(string text) => Heading(text, WonderDesignTokens.DialogTitleSize);
    public static TextBlock SectionTitle(string text, TextTone tone = TextTone.Primary) => Heading(text, WonderDesignTokens.LabelSize, tone);

    private static TextBlock Heading(string text, double size, TextTone tone = TextTone.Primary)
    {
        var heading = new TextBlock { Text = text, FontSize = size, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        BindBrush(heading, TextBlock.ForegroundProperty, BrushKey(tone));
        return heading;
    }

    public static StackPanel FormSection(string title, string description, bool accentTitle = false) => new()
    {
        Spacing = 12,
        Children =
        {
            Heading(title, WonderDesignTokens.FormTitleSize, accentTitle ? TextTone.Accent : TextTone.Primary),
            Hint(description)
        }
    };

    public static TextBlock Hint(string text = "") => Body(text, TextTone.Muted);
    public static TextBlock Error(string text = "") => Body(text, TextTone.Error);

    public static TextBlock Body(string text, TextTone tone = TextTone.Primary, bool selectable = false)
    {
        TextBlock message = selectable ? new SelectableTextBlock() : new TextBlock();
        message.Text = text;
        message.FontSize = WonderDesignTokens.BodySize;
        message.LineHeight = WonderDesignTokens.BodyLineHeight;
        message.TextWrapping = TextWrapping.Wrap;
        BindBrush(message, TextBlock.ForegroundProperty, BrushKey(tone));
        return message;
    }

    internal static string BrushKey(TextTone tone) => tone switch
    {
        TextTone.Primary => WonderThemeResources.TextKey,
        TextTone.Muted => WonderThemeResources.MutedKey,
        TextTone.Accent => WonderThemeResources.AccentKey,
        TextTone.Error => WonderThemeResources.ErrorKey,
        _ => throw new ArgumentOutOfRangeException(nameof(tone))
    };

    public static TextBlock Label(string text)
    {
        var label = new TextBlock { Text = text, FontSize = WonderDesignTokens.LabelSize, TextWrapping = TextWrapping.Wrap };
        BindBrush(label, TextBlock.ForegroundProperty, WonderThemeResources.TextKey);
        return label;
    }

    public static TextBlock Code(string text, bool selectable = false)
    {
        TextBlock value = selectable ? new SelectableTextBlock() : new TextBlock();
        value.Text = text;
        value.FontSize = WonderDesignTokens.BodySize;
        value.FontFamily = MonoFamily;
        value.TextWrapping = TextWrapping.Wrap;
        BindBrush(value, TextBlock.ForegroundProperty, WonderThemeResources.MutedKey);
        return value;
    }

    public static TextBlock Chevron()
    {
        var arrow = new TextBlock
        {
            Text = "›", FontSize = 22, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        };
        BindBrush(arrow, TextBlock.ForegroundProperty, WonderThemeResources.AccentKey);
        return arrow;
    }

    public static Border Card(Control child, Thickness? padding = null)
    {
        var card = new Border
        {
            CornerRadius = CardRadius, BorderThickness = new Thickness(WonderDesignTokens.Hairline),
            Padding = padding ?? new Thickness(WonderDesignTokens.CardPaddingX, WonderDesignTokens.CardPaddingY), Child = child
        };
        BindBrush(card, Border.BackgroundProperty, WonderSurfaceMaterials.CardKey);
        BindBrush(card, Border.BorderBrushProperty, WonderSurfaceMaterials.RimKey);
        return card;
    }

    public static StackPanel Field(string label, Control control, double spacing = WonderDesignTokens.FieldSpacing) =>
        new() { Spacing = spacing, Children = { Label(label), control } };

    public static ProgressBar ProgressBar(string automationName, bool indeterminate = false)
    {
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = WonderDesignTokens.ProgressHeight, IsIndeterminate = indeterminate };
        AutomationProperties.SetName(bar, automationName);
        return bar;
    }

    public static Button Button(string text, string automationName, Action onClick, Thickness? margin = null)
    {
        var button = new Button { Content = text, MinHeight = WonderDesignTokens.ButtonHeight, Margin = margin ?? new Thickness(0, 0, 8, 4) };
        AutomationProperties.SetName(button, automationName);
        button.Click += (_, _) => onClick();
        return button;
    }

    // An explicit local style such as a destructive action's colour can override the inherited resource.
    internal static IDisposable BindBrush(Control control, StyledProperty<IBrush?> property, string key) =>
        control.Bind(property, control.GetResourceObservable(key), BindingPriority.Style);
}
