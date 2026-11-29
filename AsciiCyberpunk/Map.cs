using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace AsciiCyberpunk;

// ───────────────────────── Map ─────────────────────────
class Map
{
    public int Width { get; }
    public int Height { get; }
    readonly Tile[,] tiles;   // [ligne, colonne] = [y, x]
    readonly sbyte[,] shade;  // brightness step of each spot (-ShadeLevels..+ShadeLevels): gives the "stains"
    readonly Rgb[,] glow;     // colored light that neon signs cast on the ground around them
    int lastWindowW, lastWindowH;

    // The wall tiles of every building (one list per building), used to give each one a door
    readonly List<List<(int X, int Y)>> buildings = new();

    // Where the player starts (set by the generation)
    public int SpawnX { get; private set; } = 1;
    public int SpawnY { get; private set; } = 1;

    // A rectangle of tiles. Right and Bottom are the first column / row AFTER the rectangle.
    readonly record struct Rect(int X, int Y, int W, int H)
    {
        public int Right => X + W;
        public int Bottom => Y + H;
    }

    // One screen cell, ready to draw: a character and its colors, each packed as 0xRRGGBB (Bg = -1: no background)
    readonly record struct Cell(char Glyph, int Fg, int Bg);

    // ── City tuning: play with these numbers ──
    const int WaterWidth = 12;         // width of the sea on the west side
    const int RoadWidth = 3;           // width of the waterfront road
    const int AvenueWidth = 4;         // width of the long main streets
    const int MaxBlockDepth = 11;      // no land is farther than this from a street (lower = more streets, smaller blocks)
    const double ThroughStreetChance = 0.45;   // extra streets: chance to cross to another street (otherwise: a dead end)
    const int MaxBranches = 400;       // safety limit on the number of extra streets
    const int MinLot = 6;              // smallest building (walls included)
    const int MaxLotSide = 14;         // usual largest building side (a building can end up a bit bigger, see PackBuildings)
    const double ShapedChance = 0.7;   // chance that a big enough lot gets an L, U or T shape
    const double ParkChance = 0.04;    // chance that a lot is a tiny park instead of a building
    const double NeonChance = 0.06;    // chance that a street-facing wall tile is a neon sign
    const double WindowChance = 0.15;  // chance that a street-facing wall tile is a lit window
    const int RoadblockDepth = 2;      // thickness of the roadblocks at the edge of the map

    // ── Look tuning ──
    const int ShadeScale = 6;          // size of the brightness patches, in tiles (bigger = larger, softer patches)
    const int ShadeLevels = 3;         // brightness steps each way (0 = no variation at all)
    const int GlowRadius = 2;          // how far neon light reaches, in tiles (walls stop it)
    const double GlowStrength = 0.30;  // light right next to a neon sign (0.0 to 1.0); it fades with distance

    // ── Wilderness tuning (used by GenerateWilderness, for future outdoor maps) ──
    const double GrassChance = 0.45;   // starting proportion of grass (0.0 to 1.0)
    const int SmoothingPasses = 4;     // more passes = bigger, smoother patches

    // Viewport layout: size relative to the window, and space around it
    const double ViewWidthPercent = 0.60;    // viewport width  = 60% of the window width
    const double ViewHeightPercent = 0.80;   // viewport height = 80% of the window height
    const int MarginLeft = 4;                // empty columns between the window edge and the viewport
    const int MarginTop = 2;                 // empty rows between the window top and the viewport
    const int HudLines = 2;                  // lines of text shown under the viewport

    // ANSI escape codes: "ESC [" starts a command (color, cursor move, erase...)
    // Colors use the true color form: ESC[38;2;R;G;Bm (text) and ESC[48;2;R;G;Bm (background)
    const string Esc = "\u001b[";

    // ── Drawing state ──
    const int BridgeGap = 6;            // unchanged cells are rewritten (not skipped) when the gap between two changes is this small
    const int FlushThreshold = 30000;   // the frame is sent to the console in pieces of about this many characters
    static readonly bool ShowDrawStats = false;   // true: the HUD shows how long the last draw took and how much data it sent

    readonly Cell[] look;               // how every tile of the world looks (index = y * Width + x), worked out once
    Cell[] current = Array.Empty<Cell>();    // the cells of the frame being drawn (viewport size)
    Cell[] previous = Array.Empty<Cell>();   // the cells of the last frame, to find what changed
    bool previousValid;                 // false = the screen doesn't match "previous": redraw everything
    int viewWidthNow, viewHeightNow;
    int currentFg, currentBg;           // the colors currently set in the console while building a frame
    int bytesThisFrame;
    double lastDrawMs;
    int lastDrawBytes;

    // The frame is built here as text, then sent to the console in one write (reused every frame)
    readonly StringBuilder frame = new();
    readonly Stream stdout = Console.OpenStandardOutput();
    byte[] output = new byte[1 << 16];

    public Map(int width, int height)
    {
        Width = width;
        Height = height;
        tiles = new Tile[height, width];
        shade = new sbyte[height, width];
        glow = new Rgb[height, width];
        look = new Cell[width * height];

        // new Random() = a different map every run; new Random(42) = the same map every run
        var rng = new Random();

        GenerateCity(rng);
        GenerateShades(rng);   // brightness variation (the "stains")
        GenerateGlow();        // neon light: needs the tiles to exist, so it comes last
        BakeLook();            // works out the final look of every tile, once
    }

    // ───────────────────────── City generation ─────────────────────────
    //
    //  1. Streets come first: the waterfront road, a few long avenues that bend, then extra streets
    //     wherever a big stretch of land is still far from any street. Some of those cross all the way
    //     to another street, others stop short: dead ends.
    //  2. Sidewalks are laid along every street.
    //  3. The land that is left is packed with buildings of all sizes (and a few tiny parks).
    //  4. Doors, neon signs and windows, and roadblocks where a street runs off the map.
    //
    // North, east and south: buildings go right up to the edge of the map, and every street that
    // runs off the map is closed by a roadblock. West: the sea.
    void GenerateCity(Random rng)
    {
        int waterWidth = Math.Min(WaterWidth, Width / 4);

        // All the land starts as bare ground (Empty); the sea is stamped on the west side
        Fill(new Rect(0, 0, Width, Height), Tile.Empty);
        Fill(new Rect(0, 0, waterWidth, Height), Tile.Water);

        // The player starts on the waterfront road, halfway down the map
        SpawnX = waterWidth + RoadWidth / 2;
        SpawnY = Height / 2;

        BuildStreets(waterWidth, rng);
        LaySidewalks();

        buildings.Clear();
        PackBuildings(rng);

        // Every building stands: now each one gets a door, then the neon signs and windows.
        // (Both need the finished city, to know which walls face a street.)
        PlaceDoors(rng);
        DecorateWalls(rng);
        PlaceRoadblocks();
    }

    // ── Streets ──

    void BuildStreets(int waterWidth, Random rng)
    {
        int firstColumn = waterWidth + RoadWidth;

        // The waterfront road, along the sea
        PaintRoad(new Rect(waterWidth, 0, RoadWidth, Height));

        // Two long east-west avenues and two long north-south avenues. They bend: now and then
        // they shift sideways by a few tiles, which makes a turn.
        foreach (double fraction in new[] { 0.30, 0.70 })
        {
            int across = (int)(Height * fraction) + rng.Next(-6, 7);
            PaintStreet(true, firstColumn, Width, across, AvenueWidth, 0.8, 8, 4, Height - 4, rng);
        }
        foreach (double fraction in new[] { 0.38, 0.72 })
        {
            int across = firstColumn + (int)((Width - firstColumn) * fraction) + rng.Next(-8, 9);
            PaintStreet(false, 0, Height, across, AvenueWidth, 0.8, 8, firstColumn + 4, Width - 4, rng);
        }

        // Extra streets into the places that are still too far from any street
        FillDeepPockets(rng);
    }

    // Paints a street along one axis, from start to end, as straight pieces 14 to 32 tiles long.
    // Between two pieces the street may "jog": it shifts sideways by a few tiles, making a turn.
    //   horizontal  true = runs east-west (start/end are x positions), false = north-south (y positions)
    //   across      where the street starts on the other axis (its top row, or its left column)
    //   minAcross / maxAcross   the street never leaves this range on the other axis
    void PaintStreet(bool horizontal, int start, int end, int across, int width,
                     double jogChance, int jogMax, int minAcross, int maxAcross, Random rng)
    {
        int limit = Math.Max(minAcross, maxAcross - width);
        int position = start;
        int offset = Math.Clamp(across, minAcross, limit);

        while (position < end)
        {
            int length = Math.Min(end - position, rng.Next(14, 33));
            PaintRoad(horizontal ? new Rect(position, offset, length, width)
                                 : new Rect(offset, position, width, length));
            position += length;
            if (position >= end) break;

            if (rng.NextDouble() < jogChance)
            {
                int newOffset = Math.Clamp(offset + rng.Next(-jogMax, jogMax + 1), minAcross, limit);

                // A short crosswise piece joins the old position to the new one
                int low = Math.Min(offset, newOffset);
                int span = Math.Abs(newOffset - offset) + width;
                PaintRoad(horizontal ? new Rect(position, low, width, span)
                                     : new Rect(low, position, span, width));
                offset = newOffset;
            }
        }
    }

    // Paints road on a rectangle (never over the sea, never outside the map)
    void PaintRoad(Rect area)
    {
        for (int y = Math.Max(0, area.Y); y < Math.Min(Height, area.Bottom); y++)
            for (int x = Math.Max(0, area.X); x < Math.Min(Width, area.Right); x++)
                if (tiles[y, x] != Tile.Water)
                    tiles[y, x] = Tile.Road;
    }

    // While some land is more than MaxBlockDepth tiles away from every street, add a street into it.
    // The street starts at the nearest street and runs in a straight line to that far point.
    // It then either carries on until it meets another street (a through street)
    // or stops a few tiles after the far point (a dead end).
    void FillDeepPockets(Random rng)
    {
        var ignored = new bool[Height, Width];   // pockets we couldn't connect: we don't try them again

        for (int attempt = 0; attempt < MaxBranches; attempt++)
        {
            int[,] distance = DistanceToRoad();

            // The land tile that is farthest from any street
            int best = 0, deepX = -1, deepY = -1;
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    if (!ignored[y, x] && distance[y, x] != int.MaxValue && distance[y, x] > best)
                    {
                        best = distance[y, x];
                        deepX = x;
                        deepY = y;
                    }

            if (best <= MaxBlockDepth) return;   // every part of the city is close enough to a street

            // The nearest street in a straight line from there, looking in each of the 4 directions
            int nearest = int.MaxValue, dirX = 0, dirY = 0;
            foreach (var (dx, dy) in Directions)
            {
                int steps = StepsToRoad(deepX, deepY, dx, dy);
                if (steps >= 0 && steps < nearest)
                {
                    nearest = steps;
                    dirX = dx;
                    dirY = dy;
                }
            }

            if (nearest == int.MaxValue)
            {
                // No straight way to a street from here: leave this pocket as it is
                for (int y = deepY - MaxBlockDepth; y <= deepY + MaxBlockDepth; y++)
                    for (int x = deepX - MaxBlockDepth; x <= deepX + MaxBlockDepth; x++)
                        if (InBounds(x, y)) ignored[y, x] = true;
                continue;
            }

            int width = rng.Next(2, 4);        // 2 or 3 tiles wide
            bool horizontal = dirY == 0;       // the street runs towards the street we found

            // Where the new street ends
            int endX, endY;
            if (rng.NextDouble() < ThroughStreetChance)
            {
                // Through street: carry on past the far point, until another street, the sea or the map edge
                int x = deepX, y = deepY;
                while (InBounds(x - dirX, y - dirY)
                       && tiles[y - dirY, x - dirX] != Tile.Water
                       && tiles[y - dirY, x - dirX] != Tile.Road)
                {
                    x -= dirX;
                    y -= dirY;
                }
                endX = x;
                endY = y;
            }
            else
            {
                // Dead end: stops 0 to 3 tiles after the far point
                endX = deepX - dirX * rng.Next(0, 4);
                endY = deepY - dirY * rng.Next(0, 4);
            }

            // The street goes from the street we found (roadX, roadY) to its end
            int roadX = deepX + dirX * nearest;
            int roadY = deepY + dirY * nearest;
            int x0 = Math.Min(roadX, endX), x1 = Math.Max(roadX, endX);
            int y0 = Math.Min(roadY, endY), y1 = Math.Max(roadY, endY);

            if (horizontal)
                PaintStreet(true, x0, x1 + 1, deepY - width / 2, width, 0.5, 3, 1, Height - 1, rng);
            else
                PaintStreet(false, y0, y1 + 1, deepX - width / 2, width, 0.5, 3, 1, Width - 1, rng);
        }
    }

    // Number of steps from (x, y) to the first street in a straight line, or -1 if the sea
    // or the edge of the map comes first
    int StepsToRoad(int x, int y, int dx, int dy)
    {
        int steps = 0;
        while (InBounds(x, y) && tiles[y, x] != Tile.Water && tiles[y, x] != Tile.Road)
        {
            x += dx;
            y += dy;
            steps++;
        }
        return InBounds(x, y) && tiles[y, x] == Tile.Road ? steps : -1;
    }

    // For every land tile: how many steps to the nearest street (int.MaxValue for the sea)
    int[,] DistanceToRoad()
    {
        var distance = new int[Height, Width];
        var queue = new Queue<(int X, int Y)>();

        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (tiles[y, x] == Tile.Road)
                {
                    distance[y, x] = 0;
                    queue.Enqueue((x, y));
                }
                else
                {
                    distance[y, x] = int.MaxValue;
                }
            }

        while (queue.Count > 0)
        {
            var (cx, cy) = queue.Dequeue();

            foreach (var (dx, dy) in Directions)
            {
                int nx = cx + dx, ny = cy + dy;
                if (!InBounds(nx, ny) || tiles[ny, nx] == Tile.Water) continue;
                if (distance[ny, nx] <= distance[cy, cx] + 1) continue;

                distance[ny, nx] = distance[cy, cx] + 1;
                queue.Enqueue((nx, ny));
            }
        }

        return distance;
    }

    bool InBounds(int x, int y) => x >= 0 && x < Width && y >= 0 && y < Height;

    // Where a street runs off the map (north, east or south) it is closed by a roadblock.
    // On the west side the streets end at the sea, which needs no roadblock.
    void PlaceRoadblocks()
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (tiles[y, x] == Tile.Road
                    && (y < RoadblockDepth || y >= Height - RoadblockDepth || x >= Width - RoadblockDepth))
                    tiles[y, x] = Tile.Roadblock;
    }

    // ── Sidewalks and buildings ──

    // Bare ground that touches a street (even by a corner) becomes sidewalk
    void LaySidewalks()
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (tiles[y, x] != Tile.Empty) continue;

                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (InBounds(x + dx, y + dy) && tiles[y + dy, x + dx] == Tile.Road)
                            tiles[y, x] = Tile.Sidewalk;
            }
    }

    // Packs the free land (bare ground left between the sidewalks) with buildings.
    // Going through the map row by row, the first free tile found becomes the top-left corner of a lot
    // of random size, as big as the free space allows. Because every lot is placed against the ones
    // before it, the buildings fit together tightly, whatever the shape of the land.
    // Strips of land too narrow for a building stay bare ground.
    void PackBuildings(Random rng)
    {
        var free = new bool[Height, Width];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                free[y, x] = tiles[y, x] == Tile.Empty;

        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (!free[y, x]) continue;

                // Width: random, but never leaving a sliver on the right that is too narrow to use
                int availableW = RunRight(free, x, y);
                if (availableW < MinLot) { free[y, x] = false; continue; }   // too narrow: stays bare ground

                int w = rng.Next(MinLot, Math.Min(MaxLotSide, availableW) + 1);
                if (availableW - w < MinLot) w = availableW;

                // Height: how far down this width stays free (narrow the lot if it is too short)
                int availableH = AvailableHeight(free, x, y, w);
                while (availableH < MinLot && w > MinLot)
                {
                    w--;
                    availableH = AvailableHeight(free, x, y, w);
                }
                if (availableH < MinLot) { free[y, x] = false; continue; }

                int h = rng.Next(MinLot, Math.Min(MaxLotSide, availableH) + 1);
                if (availableH - h < MinLot) h = availableH;

                for (int j = y; j < y + h; j++)
                    for (int i = x; i < x + w; i++)
                        free[j, i] = false;

                BuildLot(new Rect(x, y, w, h), rng);
            }
    }

    // Free tiles in a row, starting at (x, y) and going right
    static int RunRight(bool[,] free, int x, int y)
    {
        int count = 0;
        while (x + count < free.GetLength(1) && free[y, x + count]) count++;
        return count;
    }

    // Free tiles in a column, starting at (x, y) and going down
    static int RunDown(bool[,] free, int x, int y)
    {
        int count = 0;
        while (y + count < free.GetLength(0) && free[y + count, x]) count++;
        return count;
    }

    // How many rows down a lot of this width, starting at (x, y), stays free
    static int AvailableHeight(bool[,] free, int x, int y, int width)
    {
        int height = int.MaxValue;
        for (int i = 0; i < width; i++)
            height = Math.Min(height, RunDown(free, x + i, y));
        return height;
    }

    // Builds one building on a lot (or, now and then, a tiny park). The building fills the lot,
    // or an L, U or T shape inside it.
    void BuildLot(Rect lot, Random rng)
    {
        if (rng.NextDouble() < ParkChance)
        {
            Fill(lot, Tile.Grass);
            PlantTrees(lot, rng);
            return;
        }

        // 1) The footprint: which tiles of the lot belong to the building (at first, all of them)
        var footprint = new bool[lot.H, lot.W];
        for (int y = 0; y < lot.H; y++)
            for (int x = 0; x < lot.W; x++)
                footprint[y, x] = true;

        // A big enough lot may get a shape: some rectangles are cut out of the footprint
        if (lot.W >= 9 && lot.H >= 9 && rng.NextDouble() < ShapedChance)
            foreach (Rect carve in ChooseCarves(lot.W, lot.H, rng))
                for (int y = carve.Y; y < carve.Bottom; y++)
                    for (int x = carve.X; x < carve.Right; x++)
                        footprint[y, x] = false;

        // 2) Turn the footprint into tiles
        var walls = new List<(int X, int Y)>();

        for (int ly = 0; ly < lot.H; ly++)
            for (int lx = 0; lx < lot.W; lx++)
            {
                int worldX = lot.X + lx;
                int worldY = lot.Y + ly;

                if (!footprint[ly, lx])
                {
                    tiles[worldY, worldX] = Tile.Sidewalk;   // the cut-out part of the lot: a small plaza
                    continue;
                }

                // A wall is a footprint tile with at least one of its 8 neighbors outside the footprint
                // (diagonals included, so the walls of a concave corner have no hole)
                bool isWall = false;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = lx + dx, ny = ly + dy;
                        if (nx < 0 || nx >= lot.W || ny < 0 || ny >= lot.H || !footprint[ny, nx])
                            isWall = true;
                    }

                tiles[worldY, worldX] = isWall ? Tile.Wall : Tile.Floor;
                if (isWall) walls.Add((worldX, worldY));
            }

        buildings.Add(walls);
    }

    // The rectangles to cut out of a (w x h) lot to give its building a shape (empty = plain rectangle).
    // The shape is designed in one orientation, then randomly turned and mirrored.
    static List<Rect> ChooseCarves(int w, int h, Random rng)
    {
        bool transpose = rng.Next(2) == 0;
        bool flipX = rng.Next(2) == 0;
        bool flipY = rng.Next(2) == 0;

        // For a turned shape, design it on a (h x w) lot, then swap x and y
        var designed = CarveShape(transpose ? h : w, transpose ? w : h, rng);

        var carves = new List<Rect>();
        foreach (Rect rect in designed)
        {
            Rect r = transpose ? new Rect(rect.Y, rect.X, rect.H, rect.W) : rect;
            if (flipX) r = r with { X = w - r.X - r.W };
            if (flipY) r = r with { Y = h - r.Y - r.H };
            carves.Add(r);
        }
        return carves;
    }

    // One shape, designed for a (w x h) lot, with the cut-outs on the top side. The numbers keep
    // every arm of the building at least 4 tiles thick (so there is always room for a floor inside).
    static List<Rect> CarveShape(int w, int h, Random rng)
    {
        var carves = new List<Rect>();

        switch (rng.Next(3))
        {
            case 0:   // L shape: one corner is cut out
                if (w >= 9 && h >= 9)
                    carves.Add(new Rect(0, 0, rng.Next(3, w - 3), rng.Next(3, h - 3)));
                break;

            case 1:   // U shape: a notch in the top side
                if (w >= 12 && h >= 9)
                {
                    int notchW = rng.Next(3, w - 7);
                    int notchX = rng.Next(4, w - notchW - 3);
                    carves.Add(new Rect(notchX, 0, notchW, rng.Next(3, h - 3)));
                }
                break;

            default:  // T shape: both top corners are cut out, leaving a stem in the middle
                if (w >= 13 && h >= 9)
                {
                    int stem = rng.Next(4, w - 5);
                    int cutLeft = rng.Next(3, w - stem - 2);
                    int cutRight = w - stem - cutLeft;
                    int cutHeight = rng.Next(3, h - 3);
                    carves.Add(new Rect(0, 0, cutLeft, cutHeight));
                    carves.Add(new Rect(w - cutRight, 0, cutRight, cutHeight));
                }
                break;
        }

        return carves;
    }

    // ── Doors and decoration (after all the buildings are built) ──

    // The four neon sign colors; each one is equally likely
    static readonly Tile[] NeonTiles = { Tile.NeonPink, Tile.NeonYellow, Tile.NeonCyan, Tile.NeonPurple };

    // Gives every building a door on a wall that faces ground the player can walk to.
    // A building with no such wall (for example one surrounded by other buildings) stays sealed.
    void PlaceDoors(Random rng)
    {
        bool[,] reachable = FindReachableGround();

        // Open ground outside that the player can really get to (not an enclosed courtyard)
        bool IsReachableOutdoor(int x, int y) => IsOutdoor(x, y) && reachable[y, x];

        foreach (var walls in buildings)
        {
            var candidates = new List<(int X, int Y)>();
            foreach (var (x, y) in walls)
                if (IsFlatWallFacing(x, y, IsReachableOutdoor))
                    candidates.Add((x, y));

            if (candidates.Count == 0) continue;

            var (doorX, doorY) = candidates[rng.Next(candidates.Count)];
            tiles[doorY, doorX] = Tile.Door;
        }
    }

    // Flood fill from the spawn point: which tiles can the player walk to over open ground?
    bool[,] FindReachableGround()
    {
        var reachable = new bool[Height, Width];
        var queue = new Queue<(int X, int Y)>();

        reachable[SpawnY, SpawnX] = true;
        queue.Enqueue((SpawnX, SpawnY));

        while (queue.Count > 0)
        {
            var (cx, cy) = queue.Dequeue();

            foreach (var (dx, dy) in Directions)
            {
                int nx = cx + dx, ny = cy + dy;
                if (nx < 0 || nx >= Width || ny < 0 || ny >= Height) continue;
                if (reachable[ny, nx] || TileInfo.IsSolid(tiles[ny, nx])) continue;

                reachable[ny, nx] = true;
                queue.Enqueue((nx, ny));
            }
        }

        return reachable;
    }

    // Adds neon signs and lit windows, but only on walls that face the outside.
    // Walls shared between two buildings, corners and the edge of the map stay plain.
    void DecorateWalls(Random rng)
    {
        for (int y = 1; y < Height - 1; y++)
            for (int x = 1; x < Width - 1; x++)
            {
                if (tiles[y, x] != Tile.Wall) continue;
                if (!IsFlatWallFacing(x, y, IsOutdoor)) continue;

                double roll = rng.NextDouble();
                if (roll < NeonChance)
                    tiles[y, x] = NeonTiles[rng.Next(NeonTiles.Length)];
                else if (roll < NeonChance + WindowChance)
                    tiles[y, x] = Tile.Window;
            }
    }

    // True for a "flat" piece of wall (not a corner): open ground on one side, more wall on both
    // sides along it. "isOpen" says what counts as open ground.
    bool IsFlatWallFacing(int x, int y, Func<int, int, bool> isOpen)
    {
        if (x < 1 || y < 1 || x >= Width - 1 || y >= Height - 1) return false;

        return (isOpen(x, y - 1) && IsWall(x - 1, y) && IsWall(x + 1, y))     // faces north
            || (isOpen(x, y + 1) && IsWall(x - 1, y) && IsWall(x + 1, y))     // faces south
            || (isOpen(x - 1, y) && IsWall(x, y - 1) && IsWall(x, y + 1))     // faces west
            || (isOpen(x + 1, y) && IsWall(x, y - 1) && IsWall(x, y + 1));    // faces east
    }

    // Part of a building's wall (plain, window or neon: a decorated tile is still wall)
    bool IsWall(int x, int y) => TileInfo.BlocksLight(tiles[y, x]);

    // Open ground outside the buildings
    bool IsOutdoor(int x, int y) =>
        tiles[y, x] is Tile.Sidewalk or Tile.Road or Tile.Grass or Tile.Tree or Tile.Empty;

    void PlantTrees(Rect area, Random rng)
    {
        for (int y = area.Y; y < area.Bottom; y++)
            for (int x = area.X; x < area.Right; x++)
                if (rng.NextDouble() < 0.12) tiles[y, x] = Tile.Tree;
    }

    // Fills a rectangle with one tile type
    void Fill(Rect area, Tile tile)
    {
        for (int y = area.Y; y < area.Bottom; y++)
            for (int x = area.X; x < area.Right; x++)
                tiles[y, x] = tile;
    }

    // ───────────────────────── Wilderness generation ─────────────────────────
    // Not used by the first map (the city). Kept for future outdoor maps:
    // call GenerateWilderness(new Random()) instead of GenerateCity in the constructor to try it.
    void GenerateWilderness(Random rng)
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
                bool nearSpawn = x < 4 && y < 4;   // the spawn area stays free of obstacles

                if (isBorder)
                    tiles[y, x] = Tile.Wall;
                else if (x >= 10 && x < 20 && y >= 5 && y < 12)   // a 10x7 lake
                    tiles[y, x] = Tile.Water;
                else if (!nearSpawn && tiles[y, x] == Tile.Grass && rng.NextDouble() < 0.08)
                    tiles[y, x] = Tile.Tree;                      // trees only grow on grass
            }

        SpawnX = 1;
        SpawnY = 1;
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

    // ───────────────────────── Look: shades and glow ─────────────────────────

    // Gives every spot of the map a brightness step, as smooth "stains" instead of random grain:
    // we pick random values on a coarse grid (one point every ShadeScale tiles) and blend smoothly
    // between them. Neighbors get similar shades, so the console draws long runs of the same color.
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
                if (!TileInfo.IsLightSource(tiles[y, x])) continue;
                Rgb color = TileInfo.Look(tiles[y, x]).Fg;

                queue.Clear();
                visited.Clear();

                // A sign faces the street: the light starts from its open neighbors,
                // never from the inside of the building (Floor) it is mounted on
                foreach (var (dx, dy) in Directions)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || nx >= Width || ny < 0 || ny >= Height) continue;
                    if (TileInfo.BlocksLight(tiles[ny, nx]) || tiles[ny, nx] == Tile.Floor) continue;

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
                        if (TileInfo.BlocksLight(tiles[ny, nx])) continue;
                        if (!visited.Add((nx, ny))) continue;   // already reached by a shorter path

                        queue.Enqueue((nx, ny, distance + 1));
                    }
                }
            }
    }

    // ── Gameplay ──

    // Returns true if in bounds and not solid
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

    public void Draw(int playerX, int playerY)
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

        // 1) The cells of this frame: a row-by-row copy from the baked world, then the player on top
        for (int y = 0; y < viewH; y++)
            Array.Copy(look, (camY + y) * Width + camX, current, y * viewW, viewW);

        int playerCol = playerX - camX, playerRow = playerY - camY;
        if (playerCol >= 0 && playerCol < viewW && playerRow >= 0 && playerRow < viewH)
        {
            int i = playerRow * viewW + playerCol;
            current[i] = new Cell('@', Palette.Player.Packed, current[i].Bg);   // keeps the tile's background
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

        AppendMove(MarginLeft, MarginTop + viewH);
        frame.Append($"Position: ({playerX}, {playerY})").Append(Esc).Append('K');

        AppendMove(MarginLeft, MarginTop + viewH + 1);
        frame.Append("Move: arrows or WASD   Quit: Q");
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