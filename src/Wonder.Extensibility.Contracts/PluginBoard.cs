// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.Extensibility.Contracts;

/// <summary>A view opened by a component action. The plugin owns the scene and its commands.</summary>
public sealed record PluginBoardRegistration(string OpenActionId, string Title, Func<PluginBoardFrame> Open,
    Func<string, string?, PluginBoardFrame> Invoke)
{
    public Func<PluginBoardCaption>? GetCaption { get; init; }
    public Action? Close { get; init; }
    public bool Embedded { get; init; }
    /// <summary>Open the stage in its own native workspace area when the player uses the entry.</summary>
    public bool OpensWorkspaceArea { get; init; }
    /// <summary>Show this component as a document folder, including when it is closed.</summary>
    public bool IsDocumentFolder { get; init; }
    /// <summary>Consume a pending request to display a newly acquired document.</summary>
    public Func<bool>? TakeOpenRequest { get; init; }
    public Func<PluginBoardFrame>? Read { get; init; }
    public Action<bool, bool>? ObserveActivity { get; init; }
    public object? TransferScope { get; init; }
    public IReadOnlyList<PluginBoardRegistration> Companions { get; init; } = [];
}

public sealed record PluginBoardCaption(string Text, double Opacity);

public sealed record PluginBoardFrame(string Scene, string Description, string Feedback,
    IReadOnlyList<PluginBoardReadout> Readouts, IReadOnlyList<PluginBoardGroup> Groups)
{
    public string? EscapeActionId { get; init; }
    public PluginBoardSpace? Space { get; init; }
}

/// <summary>East and north in metres.</summary>
public sealed record PluginBoardPoint(double East, double North);

/// <summary>The first room is the default. The viewport does not own puzzle state.</summary>
public sealed record PluginBoardSpace(string Key, IReadOnlyList<PluginBoardRoom> Rooms)
{
    public bool MovementEnabled { get; init; } = true;
}

public sealed record PluginBoardRoom(string Id, string Name, PluginBoardPoint Min, PluginBoardPoint Max,
    PluginBoardPoint Start, PluginBoardPoint LookAt, IReadOnlyList<PluginBoardPortal> Portals,
    IReadOnlyList<PluginBoardObject> Objects)
{
    public PluginBoardBridge? Bridge { get; init; }
    /// <summary>A visible gap in the floor when no interactive bridge is present.</summary>
    public PluginBoardFloorGap? FloorGap { get; init; }
}

public sealed record PluginBoardFloorGap(double NearNorth, double FarNorth);

/// <summary>Deck state for a gap across the room. Crossing the assembled deck invokes the board action.</summary>
public sealed record PluginBoardBridge(double East, double NearNorth, double FarNorth, bool JointsConnected,
    bool NearBoard, bool FarBoard, bool SideStep, bool DoorLit, bool Morning, bool Crossed, string CrossActionId);

/// <summary>A null reason means the door is open. A window never admits passage.</summary>
public sealed record PluginBoardPortal(string RoomId, string Name, PluginBoardPoint Center,
    string? LockedReason = null, bool Window = false)
{
    /// <summary>Draw a door panel across a locked doorway. Passage always follows LockedReason.</summary>
    public bool ShowLockedPanel { get; init; } = true;
}

/// <summary>An inspection point may offer actions from the same planar frame.</summary>
public sealed record PluginBoardObject(string Name, string Kind, PluginBoardPoint Center,
    IReadOnlyList<PluginBoardSpaceAction>? Actions = null, string? Detail = null);

public sealed record PluginBoardSpaceAction(string Id, string Label);

public sealed record PluginBoardReadout(string Label, string Text);

/// <summary>A planar rail sketch. ExitLane is zero, one or two from left to right.</summary>
public sealed record PluginBoardTrack(int ExitLane, bool HasTicket, bool Arrived);

public sealed record PluginBoardGroup(string Label, string Text, IReadOnlyList<PluginBoardAction> Actions)
{
    /// <summary>Consecutive groups marked as tiles are laid out in one row.</summary>
    public bool Tile { get; init; }
    public PluginBoardTrack? Track { get; init; }
    public string? InputActionId { get; init; }
    public string InputLabel { get; init; } = "";
    public string? InputValue { get; init; }
    public bool Multiline { get; init; }
    public bool SelectableText { get; init; }
    public string? DraftActionId { get; init; }
}

public sealed record PluginBoardAction(string Id, string Label, bool Enabled = true, bool Selected = false)
{
    /// <summary>A matching drag invokes the source action followed by the target action.</summary>
    public string? DragGroup { get; init; }
    public string? DropGroup { get; init; }
    public bool ClosesBoard { get; init; }
    /// <summary>Prompt for a local text file and submit up to 16,384 characters instead of a path.</summary>
    public bool ReadsTextFile { get; init; }
}
