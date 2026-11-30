// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Controls;
using Wonder.Extensibility;
using Wonder.Workspace;

namespace Wonder.Desktop;

public sealed partial class WorkspaceView
{
    /// <summary>Adds missing native entry points while keeping every existing application and shortcut.</summary>
    internal void EnsureInstanceOverview(string focusDefinitionId)
    {
        CancelGesture();
        Document.EnsureLibrary(Components.Registry.Definitions.Select(item => item.Id));
        var area = Document.Areas.Where(item => item.SidebarEdge == SidebarEdge.None)
            .OrderByDescending(item => Snapshot.Areas[item.Id].Width).FirstOrDefault();
        if (area is null)
        {
            area = Document.AddArea(); area.Title = "实例工作区";
            Rebuild(); UpdateLayout();
        }
        var bounds = GetAreaBounds(area.Id);
        var occupied = area.Components.Select(item => GetComponentBounds(item.Id)).Where(rect => rect.Width > 0)
            .Select(rect => new PluginComponentPlacement.Bounds(rect.X, rect.Y, rect.Width, rect.Height)).ToList();
        // Plan the cards as a group so the first card's margins cannot crowd out the others.
        var pending = new[] { ComponentIds.LaunchLog, ComponentIds.Instances, ComponentIds.Launch }
            .Where(id => !Document.Areas.Any(item => item.Components.Any(shortcut => shortcut.DefinitionId == id)))
            .Select(id => Document.CreateShortcut(Document.Library.First(item => item.DefinitionId == id))).ToArray();
        if (pending.Length > 0)
        {
            var sizes = pending.Select(item => ComponentFootprint(item, area, bounds.Width)).ToArray();
            var positions = new (double X, double Y)[pending.Length];
            if (!Plan(12, allowOverlap: false) && !Plan(1, allowOverlap: false) && !Plan(0, allowOverlap: false))
                Plan(0, allowOverlap: true);
            for (var i = 0; i < pending.Length; i++)
            {
                var shortcut = pending[i];
                shortcut.X = positions[i].X - area.CenterX;
                shortcut.Y = positions[i].Y - area.CenterY;
                area.Components.Add(shortcut);
            }
            Rebuild(); NotifyChanged();

            bool Plan(double gap, bool allowOverlap)
            {
                List<PluginComponentPlacement.Bounds> reserved = [.. occupied];
                for (var i = 0; i < pending.Length; i++)
                {
                    var size = sizes[i];
                    var position = FindGuideEntryPosition(pending[i], area, bounds, size, reserved, gap, allowOverlap);
                    if (position is not { } offset) return false;
                    positions[i] = offset;
                    reserved.Add(new(bounds.X + bounds.Width / 2 + offset.X - size.Width / 2,
                        bounds.Y + bounds.Height / 2 + offset.Y - size.Height / 2, size.Width, size.Height));
                }
                return true;
            }
        }
        var targetArea = Document.Areas.First(item => item.Components.Any(shortcut => shortcut.DefinitionId == focusDefinitionId));
        if (targetArea.SidebarEdge != SidebarEdge.None) OpenSidebar(targetArea.Id);
        UpdateLayout();
        var target = _areas[targetArea.Id].Components.Values.First(item => item.Item.DefinitionId == focusDefinitionId);
        var targetBounds = GetAreaBounds(targetArea.Id);
        var visible = PlacementOffset(target.Item, targetArea, targetBounds, target.Footprint,
            target.Item.X + targetArea.CenterX, target.Item.Y + targetArea.CenterY);
        if (target.Item.X != visible.X - targetArea.CenterX || target.Item.Y != visible.Y - targetArea.CenterY)
        {
            target.Item.X = visible.X - targetArea.CenterX; target.Item.Y = visible.Y - targetArea.CenterY;
            InvalidateArrange(); NotifyChanged();
        }
        foreach (var view in _areas.Values.SelectMany(item => item.Components.Values)) view.SetSelected(false);
        target.ZIndex = _areas[targetArea.Id].Components.Values.Max(view => view.ZIndex) + 1;
        target.SetSelected(true);
        target.BringIntoView();
        ObserveInteraction("instance.overview", "实例工作区", focusDefinitionId);
    }

    private (double X, double Y)? FindGuideEntryPosition(ComponentItem item, Area area, LayoutRect bounds,
        Size size, IReadOnlyList<PluginComponentPlacement.Bounds> occupied, double gap, bool allowOverlap)
    {
        var left = bounds.X + AreaView.Inset + 1;
        var right = bounds.X + bounds.Width - AreaView.Inset - 1 - size.Width;
        var top = bounds.Y + AreaView.HeaderHeight + 16;
        var bottom = bounds.Y + bounds.Height - AreaView.Inset - 1 - size.Height;
        var xs = occupied.SelectMany(rect => new[] { rect.X - gap - size.Width, rect.X + rect.Width + gap })
            .Append(left).Append(right).Where(x => x >= left && x <= right).Distinct().OrderDescending().ToArray();
        var ys = occupied.SelectMany(rect => new[] { rect.Y - gap - size.Height, rect.Y + rect.Height + gap })
            .Append(top).Append(bottom).Where(y => y >= top && y <= bottom).Distinct().Order().ToArray();
        foreach (var x in xs)
        foreach (var y in ys)
        {
            var position = PlacementOffset(item, area, bounds, size,
                x + size.Width / 2 - bounds.X - bounds.Width / 2,
                y + size.Height / 2 - bounds.Y - bounds.Height / 2);
            var placedX = bounds.X + bounds.Width / 2 + position.X - size.Width / 2;
            var placedY = bounds.Y + bounds.Height / 2 + position.Y - size.Height / 2;
            if (occupied.All(rect => placedX + size.Width + gap <= rect.X || placedX >= rect.X + rect.Width + gap ||
                placedY + size.Height + gap <= rect.Y || placedY >= rect.Y + rect.Height + gap)) return position;
        }
        if (!allowOverlap) return null;
        var center = PluginComponentPlacement.FindCenter(left, right + size.Width, top,
            size.Width, size.Height, false, occupied);
        return PlacementOffset(item, area, bounds, size,
            center.X - bounds.X - bounds.Width / 2, center.Y - bounds.Y - bounds.Height / 2);
    }
}
