// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Styling;

namespace Wonder.Desktop;

/// <summary>
/// Recolours the Fluent controls by overriding the resource keys their ControlThemes read.
/// Replacing a ControlTheme wholesale is not an option: a theme without its own template
/// renders nothing. The values are the shared <see cref="Palette"/> brushes themselves, so a
/// later <see cref="Palette.Apply"/> repaints every open window without rebuilding this table.
/// </summary>
internal static class WonderTheme
{
    public static void Install()
    {
        var application = Avalonia.Application.Current;
        if (application is null) return;
        var resources = application.Resources;

        application.Styles.Add(new Style(selector => selector.OfType<ComboBox>())
        {
            Setters =
            {
                new Setter(ItemsControl.ItemTemplateProperty,
                    new FuncDataTemplate<string>((text, _) => new HoverScrollTextBlock { Text = text }))
            }
        });

        Palette.Root.Install(resources);
    }
}
