//------------------------------------------------------------------------------
// File: MarkupTool.cs
// Responsibility:
//   Enumerates available editor interaction modes/tools.
//------------------------------------------------------------------------------

namespace AutomationScreenStudio.Models.Markups;

/// <summary>
/// Tool modes supported by <see cref="Controls.EditorControl"/>.
/// </summary>
public enum MarkupTool
{
    Select,
    Rectangle,
    RoundedRectangle,
    Ellipse,
    Line,
    Arrow,
    Text,
    Bubble
}
