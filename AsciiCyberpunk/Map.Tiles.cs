using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AsciiCyberpunk;

partial class Map
{
    public bool IsWalkable(int x, int y) =>
    x >= 0 && x < Width && y >= 0 && y < Height && !TileInfo.IsSolid(tiles[y, x]);
    // ── Drawing ──

    // Works out how every tile of the world looks (its character and colors, with the brightness shade
    // and the neon glow applied), once. Drawing then only copies ready-made cells.
    // If a tile changes later in the game (a wall destroyed...), call BakeCell for that tile.
    void BakeLook()
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                BakeCell(x, y);
    }

    void BakeCell(int x, int y)
    {
        TileStyle style = TileInfo.Look(tiles[y, x]);

        int shift = shade[y, x] * style.Variation;
        Rgb fg = style.Fg.Shift(shift);
        Rgb? bg = style.Bg?.Shift(shift);

        // The faded version, for tiles seen before but out of sight now (no neon glow)
        dimLook[y * Width + x] = new Cell(style.Glyph, fg.Dim(RememberedBrightness).Packed,
                                          bg is Rgb d ? d.Dim(RememberedBrightness).Packed : -1);

        // Add the light cast by neon signs nearby
        Rgb light = glow[y, x];
        if (light != default)
            bg = (bg ?? new Rgb(0, 0, 0)) + light;

        look[y * Width + x] = new Cell(style.Glyph, fg.Packed, bg is Rgb b ? b.Packed : -1);
    }

    // True if the console size changed since the last Draw (the game uses it to know it must redraw)
    public bool WindowResized =>
        Console.WindowWidth != lastWindowW || Console.WindowHeight != lastWindowH;

    // Forget what is on the screen: the next Draw redraws everything.
    // Call this after anything else has written on the console (a menu, a message...).
    public void Invalidate() => previousValid = false;

    // Recomputes what the player can see from (playerX, playerY)
    public void UpdateVision(int playerX, int playerY)
    {
        fov.Compute(playerX, playerY, SightRadius,
                    (x, y) =>
                            TileInfo.BlocksSight(tiles[y, x].Type) ||
                            tiles[y, x].Objects.OfType<Door>().Any(door => !door.IsOpen),
                    (x, y) => lit[y, x], DarkSightRadius);

        if (DebugRevealMap)
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    fov.Seen[y, x] = true;
    }

    void UpdateCameraVision(IEnumerable<(int X, int Y, int Radius)> cameras)
    {
        // Clear live vision; explored camera vision remains.
        Array.Clear(cameraVisible);

        foreach (var (cameraX, cameraY, radius) in cameras)
        {
            cameraFov.Compute(
                cameraX,
                cameraY,
                radius,
                (x, y) =>
                    TileInfo.BlocksSight(tiles[y, x].Type) ||
                    tiles[y, x].Objects.OfType<Door>()
                        .Any(door => !door.IsOpen),
                (x, y) => true,
                0
            );

            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    if (!cameraFov.Visible[y, x])
                        continue;

                    cameraVisible[y, x] = true;
                    cameraSeen[y, x] = true;
                }
            }
        }
    }

    public void RefreshCameraVision()
    {
        var cameras = GetCameras()
        .Where(c => c.Camera.IsActive)
        .Select(c => (c.X, c.Y, c.Camera.VisionRadius));

        UpdateCameraVision(cameras);
    }

    public bool HasLineOfSight(int x0, int y0, int x1, int y1)
    {
        if (!InBounds(x0, y0) || !InBounds(x1, y1))
            return false;

        int dx = Math.Abs(x1 - x0);
        int dy = Math.Abs(y1 - y0);

        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;

        int error = dx - dy;

        while (x0 != x1 || y0 != y1)
        {
            int error2 = 2 * error;

            if (error2 > -dy)
            {
                error -= dy;
                x0 += sx;
            }

            if (error2 < dx)
            {
                error += dx;
                y0 += sy;
            }

            // The destination itself doesn't block visibility.
            if (x0 == x1 && y0 == y1)
                return true;

            Tile tile = tiles[y0, x0];

            bool blocksSight =
                TileInfo.BlocksSight(tile.Type) ||
                tile.Objects.OfType<Door>().Any(door => !door.IsOpen);

            if (blocksSight)
                return false;
        }

        return true;
    }
}
