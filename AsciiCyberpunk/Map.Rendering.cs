using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AsciiCyberpunk;

partial class Map
{
    public void Draw(int playerX, int playerY, Player player, int currentTurn, IReadOnlyList<GameMessage> messages, bool showInventoryPanel)
    {
        long startTicks = Stopwatch.GetTimestamp();
        bytesThisFrame = 0;

        // If the console was resized, clear it once and redraw everything
        if (WindowResized)
        {
            Console.Clear();
            lastWindowW = Console.WindowWidth;
            lastWindowH = Console.WindowHeight;
            previousValid = false;
        }

        // Size of the visible part of the world ("viewport"): a share of the window,
        // never bigger than the map, and never so big that the margin, the HUD or the
        // last column (which would wrap to the next line) no longer fit in the window
        int maxViewW = Math.Max(1, Console.WindowWidth - MarginLeft - 1);
        int maxViewH = Math.Max(1, Console.WindowHeight - MarginTop - HudLines - 1);

        int viewW = Math.Min(Math.Min(Width, maxViewW), (int)(Console.WindowWidth * ViewWidthPercent));
        int viewH = Math.Min(Math.Min(Height, maxViewH), (int)(Console.WindowHeight * ViewHeightPercent));

        PanelStart = MarginLeft + viewW + PanelPadding;

        // The cell buffers follow the size of the viewport
        if (viewW != viewWidthNow || viewH != viewHeightNow)
        {
            viewWidthNow = viewW;
            viewHeightNow = viewH;
            current = new Cell[viewW * viewH];
            previous = new Cell[viewW * viewH];
            previousValid = false;
        }

        // Top-left corner of the viewport in world coordinates, clamped to the map edges
        int camX = Math.Clamp(playerX - viewW / 2, 0, Width - viewW);
        int camY = Math.Clamp(playerY - viewH / 2, 0, Height - viewH);

        // 1) The cells of this frame: visible tiles as they are, remembered tiles faded, the rest blank
        for (int y = 0; y < viewH; y++)
            for (int x = 0; x < viewW; x++)
            {
                int wx = camX + x, wy = camY + y;
                int index = wy * Width + wx;
                bool playerVisible = fov.Visible[wy, wx];
                bool cameraCurrentlyVisible = cameraVisible[wy, wx];
                bool previouslySeen = fov.Seen[wy, wx] || cameraSeen[wy, wx];

                current[y * viewW + x] =
                    playerVisible || cameraCurrentlyVisible ? look[index]
                    : previouslySeen ? dimLook[index]
                    : Unseen;
            }

        // ─────────────── REVEAL ACTIVE HACKERS ───────────────

        var activeHackers = GetEnemies()
            .Where(e => e.Enemy.IsHacking)
            .ToList();

        for (int i = 0; i < activeHackers.Count; i++)
        {
            var (enemy, x, y) = activeHackers[i];

            // Only draw enemies inside the current viewport.
            int col = x - camX;
            int row = y - camY;

            if (col < 0 || col >= viewW ||
                row < 0 || row >= viewH)
                continue;

            int index = row * viewW + col;

            // Reveal the enemy using its corresponding progress bar color.
            current[index] = new Cell(
                enemy.Glyph,
                GetActiveHackerColor(enemy),
                current[index].Bg
            );
        }

        // The player goes on top, keeping the background of the tile they stand on
        int playerCol = playerX - camX, playerRow = playerY - camY;
        if (playerCol >= 0 && playerCol < viewW && playerRow >= 0 && playerRow < viewH)
        {
            int i = playerRow * viewW + playerCol;
            current[i] = new Cell('@', Palette.Player.Packed, current[i].Bg);
        }

        // 2) Write only what changed since the last frame. For each stretch of changed cells the cursor
        //    is moved once, then the cells are written. (The whole screen is written when previousValid is false.)
        //    Colors are written as ANSI escape codes inside the text, and the whole frame is sent to the
        //    console in as few writes as possible: talking to the console is the slow part.
        frame.Append(Esc).Append("0m");   // start from the default colors
        currentFg = -2;                   // "no color set yet"
        currentBg = -1;                   // the default background

        for (int y = 0; y < viewH; y++)
        {
            if (frame.Length > FlushThreshold) FlushFrame();

            int row = y * viewW;
            int x = 0;

            while (x < viewW)
            {
                if (!Changed(row + x)) { x++; continue; }

                // A stretch of changed cells starts here
                AppendMove(MarginLeft + x, MarginTop + y);

                while (x < viewW)
                {
                    if (Changed(row + x))
                    {
                        WriteCell(row + x);
                        x++;
                        continue;
                    }

                    // Unchanged cells: if the next change is close, rewrite these cells too
                    // (cheaper than moving the cursor again); otherwise the stretch ends here
                    int gap = 1;
                    while (x + gap < viewW && gap <= BridgeGap && !Changed(row + x + gap)) gap++;

                    if (x + gap < viewW && gap <= BridgeGap)
                    {
                        for (int k = 0; k < gap; k++) WriteCell(row + x + k);
                        x += gap;
                    }
                    else break;
                }
            }
        }

        // 3) HUD, right under the viewport. "ESC[0m" resets the colors, "ESC[K" erases the rest of the line
        frame.Append(Esc).Append("0m");

        DrawPanel(playerX, playerY, player, messages, showInventoryPanel, viewH);

        AppendMove(MarginLeft, MarginTop + viewH);
        frame.Append($"Move: numpad   Quit: Q   Turn: {currentTurn}");
        if (ShowDrawStats)
            frame.Append($"   [draw {lastDrawMs:F1} ms, {lastDrawBytes / 1024.0:F0} KB]");
        frame.Append(Esc).Append('K');
        if (ShowDrawStats)
            frame.Append($"   [draw {lastDrawMs:F1} ms, {lastDrawBytes / 1024.0:F0} KB]");
        frame.Append(Esc).Append('K');

        FlushFrame();

        // The frame we just drew becomes the reference for the next one
        (previous, current) = (current, previous);
        previousValid = true;

        lastDrawMs = Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds;
        lastDrawBytes = bytesThisFrame;
    }

    bool Changed(int index) => !previousValid || current[index] != previous[index];

    // Writes one cell, preceded by the color codes it needs (only the ones that differ from the current colors)
    void WriteCell(int index)
    {
        Cell cell = current[index];

        if (cell.Fg != currentFg)
        {
            AppendColor(38, cell.Fg);
            currentFg = cell.Fg;
        }

        if (cell.Bg != currentBg)
        {
            if (cell.Bg < 0) frame.Append(Esc).Append("49m");   // back to the default background
            else AppendColor(48, cell.Bg);
            currentBg = cell.Bg;
        }

        frame.Append(cell.Glyph);
    }

    // ANSI true color: ESC[38;2;R;G;Bm sets the text color, ESC[48;2;R;G;Bm the background color
    void AppendColor(int code, int packed) =>
        frame.Append(Esc).Append(code).Append(";2;")
             .Append((packed >> 16) & 255).Append(';').Append((packed >> 8) & 255).Append(';').Append(packed & 255)
             .Append('m');

    // Moves the cursor to a column and a row of the window (both counted from 0)
    void AppendMove(int column, int row) =>
        frame.Append(Esc).Append(row + 1).Append(';').Append(column + 1).Append('H');

    // Sends what has been built so far to the console, in ONE write
    // (all the characters are plain ASCII, so one byte each: no big string is created)
    void FlushFrame()
    {
        if (frame.Length == 0) return;
        if (output.Length < frame.Length) output = new byte[frame.Length * 2];

        int length = 0;
        foreach (ReadOnlyMemory<char> chunk in frame.GetChunks())
            length += Encoding.ASCII.GetBytes(chunk.Span, output.AsSpan(length));

        stdout.Write(output, 0, length);
        stdout.Flush();

        bytesThisFrame += length;
        frame.Clear();
    }
}
