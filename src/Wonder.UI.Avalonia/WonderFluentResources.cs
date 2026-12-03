// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Wonder.UI.Avalonia;

internal static class WonderFluentResources
{
    internal static void Install(IResourceDictionary resources, WonderThemeResources theme)
    {
        resources["ButtonBackground"] = theme.Surface;
        resources["ButtonBackgroundPointerOver"] = theme.Hover;
        resources["ButtonBackgroundPressed"] = theme.Pressed;
        resources["ButtonBackgroundDisabled"] = theme.Sunken;
        resources["ButtonForeground"] = theme.Text;
        resources["ButtonForegroundPointerOver"] = theme.Text;
        resources["ButtonForegroundPressed"] = theme.Text;
        resources["ButtonForegroundDisabled"] = theme.Muted;
        resources["ButtonBorderBrush"] = theme.LineStrong;
        resources["ButtonBorderBrushPointerOver"] = theme.LineStrong;
        resources["ButtonBorderBrushPressed"] = theme.AccentLine;
        resources["ButtonBorderBrushDisabled"] = theme.Line;

        resources["AccentButtonBackground"] = theme.Accent;
        resources["AccentButtonBackgroundPointerOver"] = theme.Emphasis;
        resources["AccentButtonBackgroundPressed"] = theme.Accent;
        resources["AccentButtonBackgroundDisabled"] = theme.Sunken;
        resources["AccentButtonForeground"] = theme.OnAccent;
        resources["AccentButtonForegroundPointerOver"] = theme.OnAccent;
        resources["AccentButtonForegroundPressed"] = theme.OnAccent;
        resources["AccentButtonForegroundDisabled"] = theme.Muted;
        resources["AccentButtonBorderBrush"] = theme.Accent;
        resources["AccentButtonBorderBrushPointerOver"] = theme.Accent;
        resources["AccentButtonBorderBrushPressed"] = theme.Accent;
        resources["AccentButtonBorderBrushDisabled"] = theme.Line;

        foreach (var suffix in new[] { "Checked", "CheckedPointerOver", "CheckedPressed" })
        {
            resources["ToggleButtonBackground" + suffix] = theme.Accent;
            resources["ToggleButtonForeground" + suffix] = theme.OnAccent;
        }
        resources["ToggleButtonBackgroundCheckedDisabled"] = theme.Sunken;
        resources["ToggleButtonForegroundCheckedDisabled"] = theme.Muted;

        resources["TextControlBackground"] = theme.Sunken;
        resources["TextControlBackgroundPointerOver"] = theme.Sunken;
        resources["TextControlBackgroundFocused"] = theme.Sunken;
        resources["TextControlBackgroundDisabled"] = theme.Sunken;
        resources["TextControlForeground"] = theme.Text;
        resources["TextControlForegroundFocused"] = theme.Text;
        resources["TextControlForegroundPointerOver"] = theme.Text;
        resources["TextControlForegroundDisabled"] = theme.Muted;
        resources["TextControlBorderBrush"] = theme.LineStrong;
        resources["TextControlBorderBrushPointerOver"] = theme.LineStrong;
        resources["TextControlBorderBrushFocused"] = theme.Accent;
        resources["TextControlBorderBrushDisabled"] = theme.Line;
        resources["TextControlPlaceholderForeground"] = theme.Muted;
        resources["TextControlPlaceholderForegroundFocused"] = theme.Muted;

        resources["ComboBoxBackground"] = theme.Sunken;
        resources["ComboBoxBackgroundPointerOver"] = theme.Sunken;
        resources["ComboBoxBackgroundPressed"] = theme.Sunken;
        resources["ComboBoxBackgroundDisabled"] = theme.Sunken;
        resources["ComboBoxBackgroundUnfocused"] = theme.Sunken;
        resources["ComboBoxForeground"] = theme.Text;
        resources["ComboBoxForegroundFocused"] = theme.Text;
        resources["ComboBoxForegroundDisabled"] = theme.Muted;
        resources["ComboBoxBorderBrush"] = theme.LineStrong;
        resources["ComboBoxBorderBrushPointerOver"] = theme.LineStrong;
        resources["ComboBoxBorderBrushPressed"] = theme.AccentLine;
        resources["ComboBoxBorderBrushDisabled"] = theme.Line;
        resources["ComboBoxBackgroundBorderBrushFocused"] = theme.Accent;
        resources["ComboBoxPlaceHolderForeground"] = theme.Muted;
        resources["ComboBoxDropDownBackground"] = theme.Surface;
        resources["ComboBoxDropDownBorderBrush"] = theme.LineStrong;
        resources["ComboBoxDropDownGlyphForeground"] = theme.Muted;
        resources["ComboBoxDropDownGlyphForegroundDisabled"] = theme.Line;
        resources["ComboBoxDropDownGlyphForegroundFocused"] = theme.Accent;
        resources["ComboBoxDropDownGlyphForegroundFocusedPressed"] = theme.Accent;
        resources["ComboBoxItemForeground"] = theme.Text;
        resources["ComboBoxItemForegroundPointerOver"] = theme.Text;
        resources["ComboBoxItemForegroundPressed"] = theme.Text;
        resources["ComboBoxItemForegroundDisabled"] = theme.Muted;
        resources["ComboBoxItemForegroundSelected"] = theme.Text;
        resources["ComboBoxItemForegroundSelectedPointerOver"] = theme.Text;
        resources["ComboBoxItemForegroundSelectedPressed"] = theme.Text;
        resources["ComboBoxItemForegroundSelectedDisabled"] = theme.Muted;
        resources["ComboBoxItemBackground"] = theme.Surface;
        resources["ComboBoxItemBackgroundPointerOver"] = theme.Hover;
        resources["ComboBoxItemBackgroundPressed"] = theme.Pressed;
        resources["ComboBoxItemBackgroundDisabled"] = theme.Surface;
        resources["ComboBoxItemBackgroundSelected"] = theme.Active;
        resources["ComboBoxItemBackgroundSelectedPointerOver"] = theme.Hover;
        resources["ComboBoxItemBackgroundSelectedPressed"] = theme.Pressed;
        resources["ComboBoxItemBackgroundSelectedDisabled"] = theme.Sunken;
        resources["ComboBoxItemBorderBrushPointerOver"] = theme.LineStrong;
        resources["ComboBoxItemBorderBrushPressed"] = theme.AccentLine;
        resources["ComboBoxItemBorderBrushDisabled"] = theme.Line;
        resources["ComboBoxItemBorderBrushSelected"] = theme.AccentLine;
        resources["ComboBoxItemBorderBrushSelectedPointerOver"] = theme.LineStrong;
        resources["ComboBoxItemBorderBrushSelectedPressed"] = theme.AccentLine;
        resources["ComboBoxItemBorderBrushSelectedDisabled"] = theme.Line;

        resources["CheckBoxCheckBackgroundFillUnchecked"] = theme.Sunken;
        resources["CheckBoxCheckBackgroundFillUncheckedPointerOver"] = theme.Sunken;
        resources["CheckBoxCheckBackgroundFillUncheckedPressed"] = theme.Surface;
        resources["CheckBoxCheckBackgroundFillUncheckedDisabled"] = theme.Sunken;
        resources["CheckBoxCheckBackgroundFillChecked"] = theme.Accent;
        resources["CheckBoxCheckBackgroundFillCheckedPointerOver"] = theme.Emphasis;
        resources["CheckBoxCheckBackgroundFillCheckedPressed"] = theme.Accent;
        resources["CheckBoxCheckBackgroundFillCheckedDisabled"] = theme.Sunken;
        resources["CheckBoxCheckBackgroundFillIndeterminate"] = theme.Accent;
        resources["CheckBoxCheckBackgroundFillIndeterminatePointerOver"] = theme.Emphasis;
        resources["CheckBoxCheckBackgroundFillIndeterminatePressed"] = theme.Accent;
        resources["CheckBoxCheckBackgroundFillIndeterminateDisabled"] = theme.Sunken;
        resources["CheckBoxCheckBackgroundStrokeUnchecked"] = theme.LineStrong;
        resources["CheckBoxCheckBackgroundStrokeUncheckedPointerOver"] = theme.LineStrong;
        resources["CheckBoxCheckBackgroundStrokeUncheckedPressed"] = theme.AccentLine;
        resources["CheckBoxCheckBackgroundStrokeUncheckedDisabled"] = theme.Line;
        resources["CheckBoxCheckBackgroundStrokeCheckedPointerOver"] = theme.Emphasis;
        resources["CheckBoxCheckBackgroundStrokeCheckedPressed"] = theme.Accent;
        resources["CheckBoxCheckBackgroundStrokeCheckedDisabled"] = theme.Line;
        resources["CheckBoxCheckBackgroundStrokeIndeterminate"] = theme.Accent;
        resources["CheckBoxCheckBackgroundStrokeIndeterminatePointerOver"] = theme.Emphasis;
        resources["CheckBoxCheckBackgroundStrokeIndeterminatePressed"] = theme.Accent;
        resources["CheckBoxCheckBackgroundStrokeIndeterminateDisabled"] = theme.Line;
        resources["CheckBoxCheckGlyphForegroundUnchecked"] = theme.Sunken;
        resources["CheckBoxCheckGlyphForegroundUncheckedPointerOver"] = theme.Sunken;
        resources["CheckBoxCheckGlyphForegroundUncheckedPressed"] = theme.Sunken;
        resources["CheckBoxCheckGlyphForegroundUncheckedDisabled"] = theme.Muted;
        resources["CheckBoxCheckGlyphForegroundChecked"] = theme.OnAccent;
        resources["CheckBoxCheckGlyphForegroundCheckedPointerOver"] = theme.OnAccent;
        resources["CheckBoxCheckGlyphForegroundCheckedPressed"] = theme.OnAccent;
        resources["CheckBoxCheckGlyphForegroundCheckedDisabled"] = theme.Muted;
        resources["CheckBoxCheckGlyphForegroundIndeterminate"] = theme.OnAccent;
        resources["CheckBoxCheckGlyphForegroundIndeterminatePointerOver"] = theme.OnAccent;
        resources["CheckBoxCheckGlyphForegroundIndeterminatePressed"] = theme.OnAccent;
        resources["CheckBoxCheckGlyphForegroundIndeterminateDisabled"] = theme.Muted;
        resources["CheckBoxForegroundChecked"] = theme.Accent;
        resources["CheckBoxBorderBrushChecked"] = theme.Accent;
        resources["CheckBoxBackgroundChecked"] = theme.AccentSoft;

        resources["RadioButtonOuterEllipseFill"] = theme.Sunken;
        resources["RadioButtonOuterEllipseFillPointerOver"] = theme.Sunken;
        resources["RadioButtonOuterEllipseFillPressed"] = theme.Surface;
        resources["RadioButtonOuterEllipseFillDisabled"] = theme.Sunken;
        resources["RadioButtonOuterEllipseStroke"] = theme.LineStrong;
        resources["RadioButtonOuterEllipseStrokePointerOver"] = theme.LineStrong;
        resources["RadioButtonOuterEllipseStrokePressed"] = theme.AccentLine;
        resources["RadioButtonOuterEllipseStrokeDisabled"] = theme.Line;
        resources["RadioButtonOuterEllipseCheckedFill"] = theme.Accent;
        resources["RadioButtonOuterEllipseCheckedFillPointerOver"] = theme.Emphasis;
        resources["RadioButtonOuterEllipseCheckedFillPressed"] = theme.Accent;
        resources["RadioButtonOuterEllipseCheckedFillDisabled"] = theme.Sunken;
        resources["RadioButtonOuterEllipseCheckedStroke"] = theme.Accent;
        resources["RadioButtonOuterEllipseCheckedStrokePointerOver"] = theme.Emphasis;
        resources["RadioButtonOuterEllipseCheckedStrokePressed"] = theme.Accent;
        resources["RadioButtonOuterEllipseCheckedStrokeDisabled"] = theme.Line;
        resources["RadioButtonCheckGlyphFill"] = theme.OnAccent;
        resources["RadioButtonCheckGlyphFillPointerOver"] = theme.OnAccent;
        resources["RadioButtonCheckGlyphFillPressed"] = theme.OnAccent;
        resources["RadioButtonCheckGlyphFillDisabled"] = theme.Muted;

        resources["SliderThumbBackground"] = theme.Accent;
        resources["SliderThumbBackgroundPointerOver"] = theme.Emphasis;
        resources["SliderThumbBackgroundPressed"] = theme.Accent;
        resources["SliderThumbBackgroundDisabled"] = theme.Muted;
        resources["SliderTrackValueFill"] = theme.Accent;
        resources["SliderTrackValueFillPointerOver"] = theme.Emphasis;
        resources["SliderTrackValueFillPressed"] = theme.Accent;
        resources["SliderTrackValueFillDisabled"] = theme.Line;
        resources["SliderTrackFill"] = theme.Sunken;
        resources["SliderTrackFillPointerOver"] = theme.Sunken;
        resources["SliderTrackFillPressed"] = theme.Surface;
        resources["SliderTrackFillDisabled"] = theme.Sunken;

        resources["ToggleSwitchFillOn"] = theme.Accent;
        resources["ToggleSwitchFillOnPointerOver"] = theme.Emphasis;
        resources["ToggleSwitchFillOnPressed"] = theme.Accent;
        resources["ToggleSwitchFillOnDisabled"] = theme.Sunken;
        resources["ToggleSwitchFillOff"] = theme.LineStrong;
        resources["ToggleSwitchFillOffPointerOver"] = theme.LineStrong;
        resources["ToggleSwitchFillOffPressed"] = theme.Line;
        resources["ToggleSwitchKnobFillOn"] = theme.OnAccent;
        resources["ToggleSwitchKnobFillOnPointerOver"] = theme.OnAccent;
        resources["ToggleSwitchKnobFillOnPressed"] = theme.OnAccent;
        resources["ToggleSwitchKnobFillOnDisabled"] = theme.Muted;
        resources["ToggleSwitchKnobFillOff"] = theme.Surface;
        resources["ToggleSwitchKnobFillOffPointerOver"] = theme.Surface;
        resources["ToggleSwitchKnobFillOffPressed"] = theme.Surface;
        resources["ToggleSwitchKnobFillOffDisabled"] = theme.Muted;
        resources["ToggleSwitchStrokeOn"] = theme.Accent;
        resources["ToggleSwitchStrokeOff"] = theme.LineStrong;
        resources["ToggleSwitchStrokeOnDisabled"] = theme.Line;
        resources["ToggleSwitchStrokeOffDisabled"] = theme.Line;

        resources["ScrollBarThumbFillPointerOver"] = theme.Muted;
        resources["ScrollBarThumbFillPressed"] = theme.AccentLine;
        resources["ScrollBarThumbFillDisabled"] = theme.Line;
        resources["ScrollBarTrackFill"] = theme.Background;

        resources["MenuFlyoutPresenterBackground"] = theme.Surface;
        resources["MenuFlyoutPresenterBorderBrush"] = theme.LineStrong;
        resources["MenuFlyoutItemBackgroundPointerOver"] = theme.Hover;
        resources["MenuFlyoutItemBackgroundPressed"] = theme.Pressed;
        resources["MenuFlyoutItemForeground"] = theme.Text;
        resources["MenuFlyoutItemForegroundPointerOver"] = theme.Text;
        resources["MenuFlyoutItemForegroundDisabled"] = theme.Muted;

        resources["ToolTipBackground"] = theme.Raised;
        resources["ToolTipForeground"] = theme.Text;
        resources["ToolTipBorderBrush"] = theme.LineStrong;

        resources["SystemControlHighlightAccentBrush"] = theme.Accent;
        resources["SystemControlFocusVisualPrimaryBrush"] = theme.Accent;
        resources["SystemControlFocusVisualSecondaryBrush"] = theme.LineStrong;

        resources["ControlCornerRadius"] = new CornerRadius(8);
        resources["OverlayCornerRadius"] = new CornerRadius(12);
        resources["ButtonPadding"] = new Thickness(14, 7);
    }
}
