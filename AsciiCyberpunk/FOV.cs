using System;

namespace AsciiCyberpunk;

// Field of view by recursive shadowcasting: which tiles can be seen from a given tile?
class Fov
{
    readonly int width, height;
    public readonly bool[,] Visible;   // [y, x] seen right now
    public readonly bool[,] Seen;      // [y, x] seen at some point (the map "memory")

    // How the 8 octants turn the scan: (xx, xy, yx, yy) for each of them
    static readonly int[,] Octants =
    {
        { 1,  0,  0, -1, -1,  0,  0,  1 },
        { 0,  1, -1,  0,  0, -1,  1,  0 },
        { 0,  1,  1,  0,  0, -1, -1,  0 },
        { 1,  0,  0,  1, -1,  0,  0, -1 },
    };

    public Fov(int width, int height)
    {
        this.width = width;
        this.height = height;
        Visible = new bool[height, width];
        Seen = new bool[height, width];
    }

    // Works out what can be seen from (ox, oy), up to "radius" tiles away.
    // "opaque(x, y)" says whether a tile blocks sight. The origin tile itself is never tested,
    // so someone standing in a doorway sees both sides.
    public void Compute(int ox, int oy, int radius, Func<int, int, bool> opaque,
                    Func<int, int, bool> isLit, int darkRadius)
    {
        Array.Clear(Visible);
        Visible[oy, ox] = true;

        for (int o = 0; o < 8; o++)
            CastLight(ox, oy, 1, 1.0, 0.0, radius,
                      Octants[0, o], Octants[1, o], Octants[2, o], Octants[3, o], opaque);

        // Unlit tiles are only seen from close up; everything still visible is remembered
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!Visible[y, x]) continue;

                if (!isLit(x, y) && Math.Max(Math.Abs(x - ox), Math.Abs(y - oy)) > darkRadius)
                    Visible[y, x] = false;
                else
                    Seen[y, x] = true;
            }
    }

    void CastLight(int cx, int cy, int row, double start, double end, int radius,
                   int xx, int xy, int yx, int yy, Func<int, int, bool> opaque)
    {
        if (start < end) return;

        int radiusSq = radius * radius;
        double newStart = 0;

        for (int j = row; j <= radius; j++)
        {
            int dx = -j - 1, dy = -j;
            bool blocked = false;

            while (dx <= 0)
            {
                dx++;
                int x = cx + dx * xx + dy * xy;
                int y = cy + dx * yx + dy * yy;

                // Slopes of the left and right edges of this tile, seen from the origin
                double leftSlope = (dx - 0.5) / (dy + 0.5);
                double rightSlope = (dx + 0.5) / (dy - 0.5);

                if (start < rightSlope) continue;
                if (end > leftSlope) break;

                bool inBounds = x >= 0 && x < width && y >= 0 && y < height;
                if (inBounds && dx * dx + dy * dy < radiusSq) Visible[y, x] = true;

                bool isOpaque = !inBounds || opaque(x, y);

                if (blocked)
                {
                    // Scanning a run of opaque tiles
                    if (isOpaque) { newStart = rightSlope; continue; }
                    blocked = false;
                    start = newStart;
                }
                else if (isOpaque && j < radius)
                {
                    // An opaque tile: scan what is beyond the part of the beam before it
                    blocked = true;
                    CastLight(cx, cy, j + 1, start, leftSlope, radius, xx, xy, yx, yy, opaque);
                    newStart = rightSlope;
                }
            }

            if (blocked) break;
        }
    }
}