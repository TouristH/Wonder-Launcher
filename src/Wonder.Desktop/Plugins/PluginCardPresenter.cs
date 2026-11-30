// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Globalization;
using System.Runtime.CompilerServices;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop.Components;

internal static class PluginCardPresenter
{
    private static readonly ConditionalWeakTable<PluginBoardRegistration, EmbeddedBoardState> EmbeddedBoards = new();

    internal static ComponentContent Present(ComponentCard card, ComponentPresentationContext context, PluginBoardRegistration? board = null,
        Action<string, PluginBoardRegistration>? openArea = null)
    {
        if (card.Narration is not null) return PluginNarrationPresenter.Present(card, context);
        if (board is { Embedded: true, OpensWorkspaceArea: false } && (!context.IsPreview || board.IsDocumentFolder))
            return PresentEmbedded(context, board);
        PluginBoardWindow? boardWindow = null;
        var style = card.Style;
        var title = new TextBlock
        {
            Text = string.IsNullOrEmpty(card.Title) ? context.Definition.Title : card.Title,
            FontSize = style.TitleFontSize, LetterSpacing = style.TitleLetterSpacing,
            Foreground = Brush.Parse(style.TitleColor), LineHeight = 15,
            MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 0, 3)
        };
        var text = new TextBlock
        {
            FontSize = style.TextFontSize, Foreground = Brush.Parse(style.TextColor),
            LineHeight = style.TextLineHeight, TextWrapping = TextWrapping.Wrap, MaxLines = card.Scrollable ? 0 : 2,
            TextTrimming = card.Scrollable ? TextTrimming.None : TextTrimming.CharacterEllipsis
        };
        var footer = new TextBlock
        {
            FontSize = style.FooterFontSize, Foreground = Brush.Parse(style.FooterColor),
            LineHeight = 15, TextAlignment = TextAlignment.Right, MaxLines = card.Scrollable ? 0 : 1,
            TextWrapping = card.Scrollable ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = card.Scrollable ? TextTrimming.None : TextTrimming.CharacterEllipsis
        };
        var rows = new StackPanel { Spacing = 0 };
        var refreshers = new List<Action>();
        foreach (var row in card.Rows)
        {
            var line = new Grid
            {
                ColumnDefinitions = new(row.SecondaryValueKey is null ? "Auto,*" : "Auto,*,Auto"),
                ColumnSpacing = 6, MinHeight = card.RowLineHeight
            };
            var label = new TextBlock
            {
                Text = row.Label, FontSize = style.TextFontSize, LineHeight = card.RowLineHeight,
                Foreground = Brush.Parse(style.TitleColor)
            };
            line.Children.Add(label);
            var value = new TextBlock
            {
                FontSize = style.TextFontSize, LineHeight = card.RowLineHeight, MaxLines = card.Scrollable ? 0 : 1,
                TextWrapping = card.Scrollable ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = card.Scrollable ? TextTrimming.None : TextTrimming.CharacterEllipsis
            };
            if (row.Monospace) value.FontFamily = PageStyles.MonoFamily;
            Grid.SetColumn(value, 1);
            line.Children.Add(value);
            TextBlock? secondary = null;
            if (row.SecondaryValueKey is not null)
            {
                secondary = new TextBlock { FontSize = 12, LineHeight = card.RowLineHeight, Foreground = Brush.Parse(style.TitleColor) };
                Grid.SetColumn(secondary, 2);
                line.Children.Add(secondary);
            }
            Control rowControl = line;
            SolidColorBrush? accentBrush = null;
            if (row.AccentColor is { } accent)
            {
                accentBrush = new SolidColorBrush(Color.Parse(accent));
                rowControl = new Border { BorderBrush = accentBrush, BorderThickness = new(2, 0, 0, 0), Padding = new(8, 0, 0, 0), Child = line };
            }
            Border? actionSurface = null;
            Button? actionButton = null;
            if (row.ActionId is { } actionId)
            {
                var surface = new Border { Child = rowControl, Padding = new(0, 5), Background = Brushes.Transparent };
                var button = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch, Cursor = new Cursor(StandardCursorType.Hand),
                    Template = new FuncControlTemplate<Button>((_, _) => surface), IsEnabled = !context.IsPreview
                };
                actionSurface = surface;
                actionButton = button;
                AutomationProperties.SetName(button, row.Label.Length > 0 ? row.Label : context.Definition.Title);
                button.Click += (_, _) =>
                {
                    if (context.IsPreview) return;
                    if (board?.OpenActionId != actionId) { context.Invoke(actionId); return; }
                    if (board.OpensWorkspaceArea)
                    {
                        openArea?.Invoke(context.Definition.Id, board);
                        if (TopLevel.GetTopLevel(button) is ComponentLibraryWindow { Owner: Window main }) main.Activate();
                        return;
                    }
                    if (boardWindow is not null) { boardWindow.Activate(); return; }
                    if (TopLevel.GetTopLevel(button) is not Window owner) return;
                    boardWindow = new(board);
                    boardWindow.Closed += (_, _) => boardWindow = null;
                    boardWindow.Show(owner);
                };
                button.PropertyChanged += (_, args) =>
                {
                    if (args.Property == Button.IsPointerOverProperty)
                        RefreshEmphasis();
                };
                rowControl = button;
            }
            if (row.SeparatorBefore)
                rows.Children.Add(new Border { Height = 1, Background = Brush.Parse(style.Border), Margin = new(0, 3) });
            rows.Children.Add(rowControl);
            var target = rowControl;
            var normal = Brush.Parse(style.TextColor);
            var muted = Brush.Parse(style.TitleColor);
            refreshers.Add(() =>
            {
                var current = context.Get(row.ValueKey);
                if (value.Text != current) value.Text = current;
                if (actionButton is not null)
                    AutomationProperties.SetName(actionButton, row.Label.Length > 0 ? row.Label :
                        current.Length > 0 ? current : context.Definition.Title);
                var foreground = row.HighlightKey is null || context.Get(row.HighlightKey) == "true" ? normal : muted;
                var blend = row.HighlightProgressKey is null ? 0 : Number(row.HighlightProgressKey);
                value.Foreground = blend > 0 ? Blend(style.TextColor, row.HighlightColor, blend) : foreground;
                label.Foreground = blend > 0 ? Blend(style.TitleColor, row.HighlightColor, blend) : muted;
                if (row.ValueOffsetYKey is { } offset)
                    value.RenderTransform = new TranslateTransform(0,
                        double.TryParse(context.Get(offset), NumberStyles.Float, CultureInfo.InvariantCulture, out var y) &&
                        double.IsFinite(y) ? Math.Clamp(y, -4, 4) : 0);
                if (secondary is not null) secondary.Text = context.Get(row.SecondaryValueKey!);
                target.IsVisible = current.Length > 0 || secondary?.Text?.Length > 0;
                if (accentBrush is not null)
                    accentBrush.Opacity = row.AccentOpacityKey is null ? 1 : Number(row.AccentOpacityKey);
                RefreshEmphasis();
            });
            double Number(string key) => double.TryParse(context.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
                double.IsFinite(number) ? Math.Clamp(number, 0, 1) : 0;
            void RefreshEmphasis()
            {
                if (actionSurface is null) return;
                var emphasis = row.EmphasisKey is null ? 0 : Number(row.EmphasisKey);
                actionSurface.Background = emphasis > 0
                    ? new SolidColorBrush(Color.Parse(row.AccentColor ?? style.TextColor), emphasis * .2)
                    : actionButton?.IsPointerOver == true ? Brush.Parse("#22262E") : Brushes.Transparent;
            }
        }

        var body = new Grid { RowDefinitions = new("Auto,*,Auto") };
        body.Children.Add(title);
        var contents = new StackPanel { Spacing = 3 };
        contents.Children.Add(text);
        contents.Children.Add(rows);
        if (card.Scrollable)
        {
            if (!card.KeepFooterVisible) contents.Children.Add(footer);
            var scroll = new ScrollViewer
            {
                Content = contents, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                IsScrollInertiaEnabled = card.ScrollInertiaEnabled
            };
            if (card.ScrollBarWidth is { } width)
            {
                scroll.AllowAutoHide = false;
                var barTemplate = new FuncControlTemplate<ScrollBar>((bar, scope) =>
                    {
                        var thumb = new Thumb
                        {
                            MinHeight = 12, Width = width, MinWidth = width,
                            Template = new FuncControlTemplate<Thumb>((_, _) => new Border { Background = Brush.Parse(style.Border) })
                        };
                        var track = new Track { Name = "PART_Track", Orientation = Orientation.Vertical,
                            IsDirectionReversed = true, Thumb = thumb };
                        scope.Register("PART_Track", track);
                        track.Bind(Track.MinimumProperty, new Binding(nameof(ScrollBar.Minimum)) { Source = bar });
                        track.Bind(Track.MaximumProperty, new Binding(nameof(ScrollBar.Maximum)) { Source = bar });
                        track.Bind(Track.ViewportSizeProperty, new Binding(nameof(ScrollBar.ViewportSize)) { Source = bar });
                        track.Bind(Track.ValueProperty, new Binding(nameof(ScrollBar.Value)) { Source = bar, Mode = BindingMode.TwoWay });
                        return track;
                    });
                scroll.TemplateApplied += (_, _) =>
                {
                    foreach (var bar in scroll.GetVisualDescendants().OfType<ScrollBar>())
                    {
                        if (bar.Orientation != Orientation.Vertical) continue;
                        bar.Width = bar.MinWidth = bar.MaxWidth = width;
                        bar.Margin = default;
                        bar.Template = barTemplate;
                    }
                };
            }
            AutomationProperties.SetName(scroll, context.Definition.Title + "内容");
            Grid.SetRow(scroll, 1);
            body.Children.Add(scroll);
            if (card.KeepFooterVisible)
            {
                Grid.SetRow(footer, 2);
                body.Children.Add(footer);
            }
        }
        else
        {
            Grid.SetRow(contents, 1);
            Grid.SetRow(footer, 2);
            body.Children.Add(contents);
            body.Children.Add(footer);
        }
        var border = new Border
        {
            Background = new SolidColorBrush(Color.Parse(style.Background), style.BackgroundOpacity),
            BorderBrush = Brush.Parse(style.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(style.CornerRadius), Padding = new Thickness(style.Padding),
            ClipToBounds = true, Child = body
        };
        AutomationProperties.SetName(border, context.Definition.Title);
        void Refresh()
        {
            var currentText = context.Get(card.TextKey);
            if (text.Text != currentText) text.Text = currentText;
            text.IsVisible = currentText.Length > 0;
            var currentFooter = context.Get(card.FooterKey);
            if (footer.Text != currentFooter) footer.Text = currentFooter;
            footer.IsVisible = currentFooter.Length > 0;
            foreach (var refresh in refreshers) refresh();
        }
        Refresh();
        var headerOnlyDrag = card.Scrollable || card.Rows.Any(row => row.ActionId is not null);
        return new ComponentContent(border, Refresh,
            canStartDrag: point => !headerOnlyDrag || point.Y < style.Padding + 19,
            dispose: () => boardWindow?.Close());
    }

    private static ComponentContent PresentEmbedded(ComponentPresentationContext context, PluginBoardRegistration board)
    {
        var holder = new EmbeddedBoardHost(board);
        var open = board.IsDocumentFolder ? PluginDocumentFolder.CreateButton(board.Title) :
            new Button { Content = board.Title, Margin = new(12), HorizontalAlignment = HorizontalAlignment.Left };
        open.IsEnabled = !context.IsPreview;
        var state = EmbeddedBoards.GetOrCreateValue(board);
        PluginBoardView? view = null;
        holder.Child = open;
        holder.OpenBoard = Show;
        open.Click += (_, _) => Show();
        holder.AttachedToVisualTree += (_, _) => { if (!context.IsPreview && state.IsOpen && view is null) Show(); };
        AutomationProperties.SetName(open, context.Definition.Title);
        return ComponentContent.Card(holder, canStartDrag: point => point.Y < 30 &&
            (holder.InputHitTest(point) as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is null,
            dispose: () => view?.Dispose());

        void Show()
        {
            if (context.IsPreview) return;
            if (view is not null) { view.FocusPage(); return; }
            view = new(board, state.Viewport);
            view.Dismissed += () =>
            {
                state.IsOpen = false;
                state.Viewport.InSpace = false;
                view.Dispose(); view = null; holder.Child = open; open.Focus();
            };
            state.IsOpen = true;
            holder.Child = view;
            view.Open();
        }
    }

    private sealed class EmbeddedBoardState
    {
        public bool IsOpen { get; set; }
        public PluginBoardViewportState Viewport { get; } = new();
    }

    internal sealed class EmbeddedBoardHost(PluginBoardRegistration board) : Border
    {
        public PluginBoardRegistration Board { get; } = board;
        public Action? OpenBoard { get; set; }
    }

    private static IBrush Blend(string from, string to, double amount)
    {
        var start = Color.Parse(from);
        var end = Color.Parse(to);
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return new SolidColorBrush(Color.FromRgb(Channel(start.R, end.R), Channel(start.G, end.G), Channel(start.B, end.B)));
    }
}
