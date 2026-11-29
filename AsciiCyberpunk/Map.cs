using System;
using System.Collections.Generic;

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

    // ── City tuning: play with these numbers ──
    const int WaterWidth = 12;         // width of the sea on the west side
    const int RoadWidth = 3;           // width of the waterfront road
    const int MinBlock = 12;           // smallest city block, in tiles (sidewalk included)
    const int MaxBlock = 22;           // largest city block (the last one of a row can be a bit larger)
    const double NarrowStreetChance = 0.15;   // chance that a street is a narrow alley (2 tiles)
    const double AvenueChance = 0.20;         // chance that a street is a wide avenue (5 tiles); the rest are 3 tiles
    const int MinLot = 6;              // smallest building (walls included)
    const int MaxLotArea = 300;        // a lot bigger than this (in tiles) is always split again
    const double StopSplitChance = 0.6;   // below that size, chance to stop splitting and build
    const double ShapedChance = 0.7;   // chance that a big enough lot gets an L, U or T shape
    const double ParkChance = 0.04;    // chance that a block is a tiny park instead of buildings
    const double NeonChance = 0.06;    // chance that a street-facing wall tile is a neon sign
    const int RoadblockDepth = 2;      // thickness of the roadblocks at the edge of the map
    const double WindowChance = 0.15;  // chance that a street-facing wall tile is a lit window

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
    static readonly string LeftMargin = new string(' ', MarginLeft);

    // The whole frame is built in this one buffer, reused every frame (no new allocation each time)
    readonly System.Text.StringBuilder frame = new();

    public Map(int width, int height)
    {
        Width = width;
        Height = height;
        tiles = new Tile[height, width];
        shade = new sbyte[height, width];
        glow = new Rgb[height, width];

        // new Random() = a different map every run; new Random(42) = the same map every run
        var rng = new Random();

        GenerateCity(rng);
        GenerateShades(rng);   // brightness variation (the "stains")
        GenerateGlow();        // neon light: needs the tiles to exist, so it comes last
    }

    // ───────────────────────── City generation ─────────────────────────
    //
    //   West (left)                                              East (right)
    //   water | waterfront road | block | street | block | ... | block   <- buildings touch the edge
    //
    // Blocks and streets come in different sizes. Each block is cut into lots, and each lot gets a
    // building: a plain rectangle, or an L, U or T shape (the cut-out part becomes a small plaza).
    //
    // North, east and south: buildings go right up to the edge of the map, and every street that
    // would leave the map is closed by a roadblock. West: the streets end at the waterfront.
    void GenerateCity(Random rng)
    {
        int waterWidth = Math.Min(WaterWidth, Width / 4);

        // 1) Everything starts as road, the sea is stamped on the west side.
        //    Blocks are drawn over the road, so what's left between them becomes the streets.
        Fill(new Rect(0, 0, Width, Height), Tile.Road);
        Fill(new Rect(0, 0, waterWidth, Height), Tile.Water);

        // The player starts on the waterfront road, halfway down the map
        SpawnX = waterWidth + RoadWidth / 2;
        SpawnY = Height / 2;

        // 2) Cut the map into columns and rows of blocks, with streets of varied widths in between.
        //    Columns start after the waterfront road; rows start at the very top of the map.
        int firstColumn = waterWidth + RoadWidth;
        var (columns, columnStreets) = LayOutBlocks(firstColumn, Width - firstColumn, rng);
        var (rows, rowStreets) = LayOutBlocks(0, Height, rng);

        buildings.Clear();
        foreach (var (blockX, blockW) in columns)
            foreach (var (blockY, blockH) in rows)
                BuildBlock(new Rect(blockX, blockY, blockW, blockH), rng);

        // Every building stands: now each one gets a door, then the neon signs and windows.
        // (Both need the finished city, to know which walls face a street.)
        PlaceDoors(rng);
        DecorateWalls(rng);

        // 3) Roadblocks where a street would leave the map.
        //    North-south streets: the waterfront road, then every street between two columns.
        var streetsX = new List<(int Start, int Size)> { (waterWidth, RoadWidth) };
        streetsX.AddRange(columnStreets);

        foreach (var (streetX, streetW) in streetsX)
        {
            Fill(new Rect(streetX, 0, streetW, RoadblockDepth), Tile.Roadblock);                         // north end
            Fill(new Rect(streetX, Height - RoadblockDepth, streetW, RoadblockDepth), Tile.Roadblock);   // south end
        }

        //    East-west streets: closed at the east end
        //    (their west end opens onto the waterfront road, so it needs nothing)
        foreach (var (streetY, streetH) in rowStreets)
            Fill(new Rect(Width - RoadblockDepth, streetY, RoadblockDepth, streetH), Tile.Roadblock);
    }

    // Cuts a length into blocks of random sizes, separated by streets of random widths, with no
    // leftover space at either end. Returns the blocks and the streets, each as (start, size).
    static (List<(int Start, int Size)> Blocks, List<(int Start, int Size)> Streets)
        LayOutBlocks(int origin, int length, Random rng)
    {
        var blocks = new List<(int Start, int Size)>();
        var streets = new List<(int Start, int Size)>();

        int position = origin;
        int end = origin + length;

        while (true)
        {
            int remaining = end - position;
            int size = rng.Next(MinBlock, MaxBlock + 1);
            int street = PickStreetWidth(rng);

            // If another block (and the street before it) wouldn't fit after this one,
            // this is the last block: it takes all the space that is left
            if (remaining < size + street + MinBlock)
            {
                blocks.Add((position, remaining));
                break;
            }

            blocks.Add((position, size));
            streets.Add((position + size, street));
            position += size + street;
        }

        return (blocks, streets);
    }

    // Most streets are 3 tiles wide, some are narrow alleys, some are wide avenues
    static int PickStreetWidth(Random rng)
    {
        double roll = rng.NextDouble();
        if (roll < NarrowStreetChance) return 2;
        if (roll < NarrowStreetChance + AvenueChance) return 5;
        return 3;
    }

    // Builds one city block: sidewalk, then either a tiny park or a set of buildings
    void BuildBlock(Rect block, Random rng)
    {
        Fill(block, Tile.Sidewalk);

        // A 1-tile ring of sidewalk surrounds the block, except on the sides that touch the
        // edge of the map: there the buildings go right up to the edge of the world.
        int left = 1;                                  // west side: always a street or the waterfront
        int right = block.Right < Width ? 1 : 0;
        int top = block.Y > 0 ? 1 : 0;
        int bottom = block.Bottom < Height ? 1 : 0;

        var inner = new Rect(block.X + left, block.Y + top,
                             block.W - left - right, block.H - top - bottom);
        if (inner.W < MinLot || inner.H < MinLot) return;   // too small for a building

        if (rng.NextDouble() < ParkChance)
        {
            Fill(inner, Tile.Grass);
            PlantTrees(inner, rng);
            return;
        }

        Subdivide(inner, rng);
    }

    // Cuts an area into lots (one building each) by splitting it in two, again and again
    void Subdivide(Rect area, Random rng)
    {
        bool canSplitX = area.W >= 2 * MinLot;
        bool canSplitY = area.H >= 2 * MinLot;
        bool smallEnough = area.W * area.H <= MaxLotArea;

        // Build here if the area can't be split any more, or (once it is small enough) by chance
        if ((!canSplitX && !canSplitY) || (smallEnough && rng.NextDouble() < StopSplitChance))
        {
            BuildLot(area, rng);
            return;
        }

        // Cut across the longer side (or the only side that can be cut), at a random position
        if (canSplitX && (!canSplitY || area.W >= area.H))
        {
            int cut = rng.Next(MinLot, area.W - MinLot + 1);
            Subdivide(new Rect(area.X, area.Y, cut, area.H), rng);
            Subdivide(new Rect(area.X + cut, area.Y, area.W - cut, area.H), rng);
        }
        else
        {
            int cut = rng.Next(MinLot, area.H - MinLot + 1);
            Subdivide(new Rect(area.X, area.Y, area.W, cut), rng);
            Subdivide(new Rect(area.X, area.Y + cut, area.W, area.H - cut), rng);
        }
    }

    // Builds one building on a lot. It fills the lot, or an L, U or T shape inside it.
    void BuildLot(Rect lot, Random rng)
    {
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

        // The colors currently active in the console (null = not chosen yet / the default background)
        Rgb? currentFg = null;
        Rgb? currentBg = null;

        for (int y = 0; y < viewH; y++)
        {
            frame.Append(LeftMargin);   // blank space between the window edge and the viewport

            for (int x = 0; x < viewW; x++)
            {
                // Screen position (x, y) -> world position (worldX, worldY)
                int worldX = camX + x;
                int worldY = camY + y;

                // How this tile looks, with the brightness shade of this spot applied
                TileStyle style = TileInfo.Look(tiles[worldY, worldX]);
                int shift = shade[worldY, worldX] * style.Variation;
                char glyph = style.Glyph;
                Rgb fg = style.Fg.Shift(shift);
                Rgb? bg = style.Bg?.Shift(shift);

                // Add the light cast by neon signs nearby
                Rgb light = glow[worldY, worldX];
                if (light != default)
                    bg = (bg ?? new Rgb(0, 0, 0)) + light;

                // The player is drawn on top of the tile (and keeps its background)
                if (worldX == playerX && worldY == playerY)
                {
                    glyph = '@';
                    fg = Palette.Player;
                }

                // Only emit a color code when a color actually changes
                if (fg != currentFg)
                {
                    frame.Append(Esc).Append("38;2;")
                         .Append(fg.R).Append(';').Append(fg.G).Append(';').Append(fg.B).Append('m');
                    currentFg = fg;
                }
                if (bg != currentBg)
                {
                    if (bg is Rgb b)
                        frame.Append(Esc).Append("48;2;")
                             .Append(b.R).Append(';').Append(b.G).Append(';').Append(b.B).Append('m');
                    else
                        frame.Append(Esc).Append("49m");   // back to the default background
                    currentBg = bg;
                }
                frame.Append(glyph);
            }

            // Back to the default background before the line break, so it can't spill over the margin
            if (currentBg != null)
            {
                frame.Append(Esc).Append("49m");
                currentBg = null;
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