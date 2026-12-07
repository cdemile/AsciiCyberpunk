using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AsciiCyberpunk;

partial class Map
{
    void GenerateShades(Random rng)
    {
        int gridW = Width / ShadeScale + 2;
        int gridH = Height / ShadeScale + 2;
        var grid = new double[gridH, gridW];

        for (int gy = 0; gy < gridH; gy++)
            for (int gx = 0; gx < gridW; gx++)
                grid[gy, gx] = rng.NextDouble() * 2 - 1;   // -1 to +1

        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                double fx = (double)x / ShadeScale;
                double fy = (double)y / ShadeScale;
                int gx = (int)fx;
                int gy = (int)fy;

                // Position inside the grid cell (0 to 1), eased so transitions are soft
                double tx = fx - gx;
                double ty = fy - gy;
                tx = tx * tx * (3 - 2 * tx);
                ty = ty * ty * (3 - 2 * ty);

                // Blend the four corners of the grid cell
                double top = grid[gy, gx] + (grid[gy, gx + 1] - grid[gy, gx]) * tx;
                double bottom = grid[gy + 1, gx] + (grid[gy + 1, gx + 1] - grid[gy + 1, gx]) * tx;
                double value = top + (bottom - top) * ty;   // -1 to +1

                // Round to a few steps (fewer distinct colors = faster drawing)
                shade[y, x] = (sbyte)Math.Round(value * ShadeLevels);
            }
    }

    // The four directions light can spread in (no diagonals: it goes from tile to tile)
    static readonly (int Dx, int Dy)[] Directions = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    // Neon signs light up the ground around them, tinted with their own color.
    // The light SPREADS from tile to tile, up to GlowRadius steps, and is stopped by walls, windows and signs:
    // it can go around a corner or through an open door, but never through a building.
    void GenerateGlow()
    {
        var queue = new Queue<(int X, int Y, int Distance)>();
        var visited = new HashSet<(int, int)>();

        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (!TileInfo.IsLightSource(tiles[y, x].Type)) continue;
                Rgb color = TileInfo.Look(tiles[y, x].Type).Fg;

                queue.Clear();
                visited.Clear();

                // A sign faces the hall: the light starts from its open neighbors,
                // never from the inside of the building (Floor) it is mounted on
                foreach (var (dx, dy) in Directions)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || nx >= Width || ny < 0 || ny >= Height) continue;
                    if (TileInfo.BlocksLight(tiles[ny, nx].Type) || tiles[ny, nx].Type == TileType.Floor) continue;

                    queue.Enqueue((nx, ny, 1));
                    visited.Add((nx, ny));
                }

                // Spread outwards, one step at a time
                while (queue.Count > 0)
                {
                    var (cx, cy, distance) = queue.Dequeue();

                    // Strongest next to the sign, weaker with distance; overlapping lights add up
                    glow[cy, cx] += color.Dim(GlowStrength / distance);

                    if (distance >= GlowRadius) continue;

                    foreach (var (dx, dy) in Directions)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if (nx < 0 || nx >= Width || ny < 0 || ny >= Height) continue;
                        if (TileInfo.BlocksLight(tiles[ny, nx].Type)) continue;
                        if (!visited.Add((nx, ny))) continue;   // already reached by a shorter path

                        queue.Enqueue((nx, ny, distance + 1));
                    }
                }
            }
    }

    // Ground that neon signs shine on is lit too
    void MarkGlowLit()
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (glow[y, x] != default) lit[y, x] = true;

        // Uncomment to make every hall lit (only the rooms then vary):
        // if (tiles[y, x] == Tile.HallFloor) lit[y, x] = true;
    }


    // ── Gameplay ──

    // Returns true if in bounds and not solid
}
