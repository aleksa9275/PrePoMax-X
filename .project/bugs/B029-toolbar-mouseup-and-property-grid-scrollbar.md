# B029 — Section view button did nothing; property grid drop-downs under the scrollbar (fixed)

Found 1 December 2026 by the maintainer in PrePoMax-X preview 11.

1. **Section view, Exploded view, Follower view and Capture did nothing from the tool bar.** The original wires these
   four tool buttons to `MouseUp` only (left button: on/off, right button: their settings form); the Avalonia tool
   strip raised only `Click` (`PerformClick`). FormsCompat's `ToolStripItem.PerformMouseClick` now raises MouseDown,
   Click (left button) and MouseUp as Windows does, and the tool strip calls it for a left click and for a right click.
   The menu entries (View - Section view) were not affected.
2. **The value column's drop-down arrows and "..." buttons lay under the vertical scrollbar** of every property grid
   (the Fluent scroll viewer draws its bar over its content). The rows now keep clear of the bar while it is shown, as
   the WinForms grid narrows its rows.

Checked in the local app with the window open (the maintainer's pontoon model): Edit Mesh Setup Item shows its
drop-down arrows left of the scrollbar; the Section view tool button turns the section on (left) and opens its
settings (right).
