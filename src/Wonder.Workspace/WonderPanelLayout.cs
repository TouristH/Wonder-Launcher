// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.Workspace;

/// <summary>Tiles fill presentations in document order. Narrow partitions show one selected page.</summary>
public readonly record struct WonderPanelLayout
{
    private const double Gap = 8;
    public int Columns { get; }
    public int Rows { get; }
    public bool IsPaged { get; }
    public LayoutRect Bounds { get; }

    public WonderPanelLayout(LayoutRect bounds, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        Bounds = bounds;
        var maxColumns = Math.Max(1, (int)((bounds.Width + Gap) / (260 + Gap)));
        var maxRows = Math.Max(1, (int)((bounds.Height + Gap) / (160 + Gap)));
        IsPaged = count > (long)maxColumns * maxRows;
        Columns = IsPaged ? 1 : Math.Min(count, maxColumns);
        Rows = IsPaged ? 1 : (count + Columns - 1) / Columns;
    }

    public LayoutRect Slot(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (IsPaged) return Bounds;
        var width = Math.Max(0, (Bounds.Width - Gap * (Columns - 1)) / Columns);
        var height = Math.Max(0, (Bounds.Height - Gap * (Rows - 1)) / Rows);
        return new LayoutRect(Bounds.X + index % Columns * (width + Gap),
            Bounds.Y + index / Columns * (height + Gap), width, height);
    }
}
