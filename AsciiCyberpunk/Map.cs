using System;

namespace AsciiCyberpunk;

// ───────────────────────── Map ─────────────────────────
class Map
{
    public int Width { get; }
    public int Height { get; }
    readonly Tile[,] tiles;   // [ligne, colonne] = [y, x]
    int lastWindowW, lastWindowH;

    // Terrain tuning: play with these numbers
    const double GrassChance = 0.45;   // starting proportion of grass (0.0 to 1.0)
    const int SmoothingPasses = 4;     // more passes = bigger, smoother patches

    // Viewport layout: size relative to the window, and space around it
    const double ViewWidthPercent = 0.60;    // viewport width  = 60% of the window width
    const double ViewHeightPercent = 0.80;   // viewport height = 80% of the window height
    const int MarginLeft = 4;                // empty columns between the window edge and the viewport
    const int MarginTop = 2;                 // empty rows between the window top and the viewport
    const int HudLines = 2;                  // lines of text shown under the viewport

    // ANSI escape codes: "ESC [" starts a command (color, cursor move, erase...)
    const string Esc = "\u001b[";
    static readonly string LeftMargin = new string(' ', MarginLeft);

    // ConsoleColor -> ANSI foreground code. The order is the order of the ConsoleColor enum
    // (Black, DarkBlue, DarkGreen, DarkCyan, DarkRed, DarkMagenta, DarkYellow, Gray, DarkGray, Blue, ...)
    static readonly int[] AnsiColor = { 30, 34, 32, 36, 31, 35, 33, 37, 90, 94, 92, 96, 91, 95, 93, 97 };

    // The whole frame is built in this one buffer, reused every frame (no new allocation each time)
    readonly System.Text.StringBuilder frame = new();

    public Map(int width, int height)
    {
        Width = width;
        Height = height;
        tiles = new Tile[height, width];

        // new Random() = a different map every run; new Random(42) = the same map every run
        Generate(new Random());
    }

    // ── Generation ──

    void Generate(Random rng)
    {
        // 1) Random noise: each cell is grass or empty ground, with no structure yet
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                tiles[y, x] = rng.NextDouble() < GrassChance ? Tile.Grass : Tile.Empty;

        // 2) Smoothing: each pass makes cells look like their neighbors, so noise turns into patches
        for (int pass = 0; pass < SmoothingPasses; pass++)
            Smooth();

        // 3) Features placed on top of the terrain
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                bool isBorder = x == 0 || y == 0 || x == Width - 1 || y == Height - 1;
                bool nearSpawn = x < 4 && y < 4;   // keep the starting area free of obstacles

                if (isBorder)
                    tiles[y, x] = Tile.Wall;
                else if (x >= 10 && x < 20 && y >= 5 && y < 12)   // a 10x7 lake
                    tiles[y, x] = Tile.Water;
                else if (!nearSpawn && tiles[y, x] == Tile.Grass && rng.NextDouble() < 0.08)
                    tiles[y, x] = Tile.Tree;                      // trees only grow on grass
            }
    }

    // One smoothing pass (cellular automaton)
    void Smooth()
    {
        // We read from the current grid and write into a copy.
        // If we wrote directly, cells already updated would change the result for the next ones.
        var next = (Tile[,])tiles.Clone();

        for (int y = 1; y < Height - 1; y++)
            for (int x = 1; x < Width - 1; x++)
            {
                int grass = CountGrassAround(x, y);

                if (grass >= 5) next[y, x] = Tile.Grass;        // surrounded by grass -> grass
                else if (grass <= 3) next[y, x] = Tile.Empty;   // surrounded by ground -> ground
                // exactly 4: keep the current tile
            }

        Array.Copy(next, tiles, next.Length);
    }

    // Number of grass tiles among the 8 neighbors (x and y are never on the border here)
    int CountGrassAround(int x, int y)
    {
        int count = 0;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if ((dx != 0 || dy != 0) && tiles[y + dy, x + dx] == Tile.Grass)
                    count++;
        return count;
    }

    // ── Gameplay ──

    // Returns true if in bounds and not solid
    public bool IsWalkable(int x, int y) =>
        x >= 0 && x < Width && y >= 0 && y < Height && !TileInfo.IsSolid(tiles[y, x]);

    // ── Drawing ──

    // True if the console size changed since the last Draw (the game uses it to know it must redraw)
    public bool WindowResized =>
        Console.WindowWidth != lastWindowW || Console.WindowHeight != lastWindowH;

    public void Draw(int playerX, int playerY)
    {
        // If the console was resized, clear it once to remove leftovers
        if (WindowResized)
        {
            Console.Clear();
            lastWindowW = Console.WindowWidth;
            lastWindowH = Console.WindowHeight;
        }

        // Size of the visible part of the world ("viewport"): a share of the window,
        // never bigger than the map, and never so big that the margin, the HUD or the
        // last column (which would wrap to the next line) no longer fit in the window
        int maxViewW = Math.Max(1, Console.WindowWidth - MarginLeft - 1);
        int maxViewH = Math.Max(1, Console.WindowHeight - MarginTop - HudLines - 1);

        int viewW = Math.Min(Math.Min(Width, maxViewW), (int)(Console.WindowWidth * ViewWidthPercent));
        int viewH = Math.Min(Math.Min(Height, maxViewH), (int)(Console.WindowHeight * ViewHeightPercent));

        // Top-left corner of the viewport in world coordinates, clamped to the map edges
        int camX = Math.Clamp(playerX - viewW / 2, 0, Width - viewW);
        int camY = Math.Clamp(playerY - viewH / 2, 0, Height - viewH);

        // Build the WHOLE frame (cursor move + colors + characters + HUD) as one string,
        // then send it to the console with a single Console.Write.
        // Talking to the console is the slow part, so the fewer calls, the faster the draw.
        frame.Clear();
        frame.Append(Esc).Append(MarginTop + 1).Append(";1H");   // move the cursor to the top-left of the viewport

        int currentColor = -1;   // -1 = no color chosen yet in this frame

        for (int y = 0; y < viewH; y++)
        {
            frame.Append(LeftMargin);   // blank space between the window edge and the viewport

            for (int x = 0; x < viewW; x++)
            {
                // Screen position (x, y) -> world position (worldX, worldY)
                int worldX = camX + x;
                int worldY = camY + y;

                // The player is drawn on top of the tile
                var (glyph, color) = (worldX == playerX && worldY == playerY)
                    ? ('@', ConsoleColor.White)
                    : TileInfo.Look(tiles[worldY, worldX]);

                // Only emit a color code when the color actually changes
                if ((int)color != currentColor)
                {
                    frame.Append(Esc).Append(AnsiColor[(int)color]).Append('m');
                    currentColor = (int)color;
                }
                frame.Append(glyph);
            }
            frame.AppendLine();
        }

        // HUD, right under the viewport. "ESC[0m" resets the color, "ESC[K" erases the rest of the
        // line (so no PadRight is needed to remove leftovers when the text gets shorter)
        frame.Append(Esc).Append("0m");
        frame.Append(LeftMargin).Append($"Position: ({playerX}, {playerY})").Append(Esc).Append('K').AppendLine();
        frame.Append(LeftMargin).Append("Move: arrows or WASD   Quit: Q").Append(Esc).Append('K').AppendLine();

        Console.Write(frame.ToString());
    }
}