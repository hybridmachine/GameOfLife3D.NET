# Live sculpting with a drawing pad

Status: approved 2026-12-30

## Intent

Make the app something to play with: draw on a flat pad and watch the whole
tower regrow as you draw. Today, editing removes the tower on every click and
shows only the ground from above.

## Goals

- The tower follows the brush while the mouse button is still down.
- The whole tower stays in view, and the camera can keep moving.
- You can start from a blank grid.
- Mistakes are cheap: undo any of the last 100 strokes.

## Not included

Redo, copy/paste, placing library patterns with the brush, painting
generations above the first, and drawing in the 3D scene itself.

It has failed if painting feels laggy, or if the tower lags behind or
disappears during a stroke.

## Approaches

| Approach | Trade-off |
|---|---|
| **Drawing pad (chosen)** | The tower is never blocked, and dragging can't be confused with moving the camera. Your eyes move between two places, and large grids need zoom. |
| Paint in the 3D scene | More hands-on, but the tower grows from the ground you paint on, so it must fade while you paint. Needs another way to move the camera. |

## What you see

```
┌ Drawing Pad ───────────── × ┐
│ [Toggle][Draw][Erase]       │
│ Brush 3 [-][+]              │
│ ┌─────────────────────────┐ │
│ │ · · · ■ ■ · · · · · · · │ │
│ │ · · ■ ■ · · · · · · · · │ │
│ │ · · · ■ · · ▒ ▒ · · · · │◂│  ◂ where the camera is looking from
│ │ · · · · · · ▒ ▒ · · · · │ │  ▒ brush outline
│ └─────────────────────────┘ │
│ [Undo] [Rotate] [Clear]     │
└─────────────────────────────┘
```

A normal app window that you can move and resize. It opens at the bottom left,
above the timeline. The pad shows generation 0 as seen from directly above,
with the far edge of the scene at the top.

## Behavior

**Opening and closing**
- **B**, or Edit > Drawing Pad, opens and closes it. **Esc** also closes it.
- It replaces the top-down edit mode. The camera no longer jumps, and auto
  orbit keeps running.
- It opens with the current pattern and shows the range from generation 0.
- Cinematic mode and flythrough close it, as they do edit mode today.

**Painting**
- Left-drag paints a continuous line, with no gaps on fast strokes.
- Draw and Erase do what they say. Toggle looks at the first cell of the
  stroke: starting on an empty cell draws, starting on a live one erases. It
  stays the default.
- Scroll zooms around the cursor, and right-drag moves the zoomed view, like
  panning in the scene. It opens showing the whole grid.
- `[` and `]` change the brush size, as now.
- **R** rotates the pattern when the cursor is over the pad. Anywhere else it
  raises the camera, as usual.
- **Undo** (Ctrl+Z or Cmd+Z) takes back one whole stroke, Rotate or Clear.
  Loading a pattern or changing the grid size starts a new history.

**The tower**
- While the pad is open, the tower always grows to its target height: the
  number of generations it had, or 50 if it had fewer. Patterns loaded with the
  pad open grow straight away too.
- Play still works and raises the target as it adds generations.
- Each frame spends up to 8 ms growing the tower and continues on the next
  frame. In measurements on an M1, grids up to 100 finish 100 generations well
  inside that. On a 200 grid the top of the tower can drop while you paint and
  fills back in as soon as you pause.

## How it's built

- **`Editing/EditingController`** keeps the tools, brush and rotation, and gains
  strokes, undo history and the target height. It has no UI code, so all of it
  can be unit tested. The 3D picking and camera snapping go away, along with
  `GridRayCaster`, which nothing else uses.
- **`UI/DrawingPad.cs`** (new) draws the window and turns mouse input into
  strokes. It is a separate file so `ImGuiUI.cs` doesn't grow further.
- **`GameEngine`** gains a way to compute generations until a time limit.
- **Rebuilds are immediate while the pad is open.** Above 250,000 cells the
  renderer normally rebuilds in the background, and each brush move would
  restart that work. In a test with 355,000 cells the tower showed the latest
  stroke in 0 of 60 frames that way, and in 60 of 60 with immediate rebuilds,
  which take 1–3 ms.
- The pad's cells are drawn as one small texture, because a full 200 grid is
  40,000 cells and drawing each separately risks ImGui's vertex limit.

## Testing

- **Unit tests:** gap-free strokes, all three tools, undo (including its limit
  and reset), target height, growth under a time limit, and a large tower
  staying up to date during a stroke. The current editing tests move to the new
  stroke methods.
- **In the real app, by script:** opening, painting, zooming and closing the
  pad, with frame times on 50, 100 and 200 grids.
- **By hand:** how it feels with a real mouse and trackpad.

`README.md`, `CLAUDE.md`, `AGENTS.md` and the shortcuts window are updated to
match.

## Left to the builder

Exact sizes, colors, icons and zoom limits, following the existing theme.
