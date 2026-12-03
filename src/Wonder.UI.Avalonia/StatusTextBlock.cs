// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Controls;
using Avalonia.Media;

namespace Wonder.UI.Avalonia;

/// <summary>A status message whose semantic colour follows its current theme scope.</summary>
public sealed class StatusTextBlock : TextBlock
{
    private IDisposable _colour;
    private TextTone _tone = TextTone.Muted;

    public StatusTextBlock()
    {
        FontSize = WonderDesignTokens.BodySize;
        LineHeight = WonderDesignTokens.BodyLineHeight;
        TextWrapping = TextWrapping.Wrap;
        _colour = PageStyles.BindBrush(this, ForegroundProperty, WonderThemeResources.MutedKey);
    }

    public bool IsError
    {
        get => Tone == TextTone.Error;
        set => Tone = value ? TextTone.Error : TextTone.Muted;
    }

    public TextTone Tone
    {
        get => _tone;
        set
        {
            if (_tone == value) return;
            var key = PageStyles.BrushKey(value);
            _tone = value;
            _colour.Dispose();
            _colour = PageStyles.BindBrush(this, ForegroundProperty, key);
        }
    }
}
