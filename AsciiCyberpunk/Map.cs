using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Linq;

namespace AsciiCyberpunk;

// ───────────────────────── Map ─────────────────────────
class Map
{
    public int Width { get; }
    public int Height { get; }
    readonly Tile[,] tiles;   // [ligne, colonne] = [y, x]
    readonly sbyte[,] shade;  // brightness step of each spot (-ShadeLevels..+ShadeLevels): gives the "stains"
    readonly Rgb[,] glow;     // colored light that neon signs cast on the ground around them\
    readonly Fov fov;                    // what the player can see now, and what they have seen before
    readonly bool[,] lit;   // [y, x] true = this tile is lit: it can be seen from far away
    readonly Cell[] dimLook;             // the faded look of every tile, for remembered tiles
                                         // A hand-made block to stamp onto a generated floor, at (X, Y)
    public readonly record struct Prefab(string[] Rows, int X, int Y);
    readonly bool[,] reserved;   // [y, x] true = part of a stamped block: the generation leaves it alone
    readonly Prefab? prefab;     // the block to stamp (null = none)
    static readonly Cell Unseen = new(' ', 0, -1);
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

    // ── Vision tuning ──
    const int SightRadius = 10;                  // how far the player can see, in tiles
    const double RememberedBrightness = 0.35;    // how bright a remembered tile is drawn (0 = invisible, 1 = normal)
    const double LitRoomChance = 0.5;   // chance that a building is lit (otherwise only adjacent tiles are visible)
    const int DarkSightRadius = 2;      // how far the player sees in the dark, in tiles
    const bool DebugRevealMap = false;   // DEBUG: true = the whole map is remembered from the start

    // ── City tuning: play with these numbers ──
    const double ShareWallChance = 0.5;   // chance, per side, that the next room shares this room's wall (otherwise a 1-tile alley is left)
    const int SmallLot = 4;               // smallest building in the gap-filling pass (2x2 floor inside)
    const int EdgeWidth = 1;         // width of the wall on the sides
    const int HallWidth = 3;           // width of the left side hall
    const int AvenueWidth = 3;         // width of the long main halls
    const int MaxBlockDepth = 5;      // no land is farther than this from a hall (lower = more halls, smaller blocks)
    const double ThroughHallChance = 0.45;   // extra halls: chance to cross to another hall (otherwise: a dead end)
    const int MaxBranches = 400;       // safety limit on the number of extra halls
    const int MinLot = 6;              // smallest building (walls included)
    const int MaxLotSide = 14;         // usual largest building side (a building can end up a bit bigger, see PackBuildings)
    const double ShapedChance = 0.7;   // chance that a big enough lot gets an L, U or T shape
    const double NeonChance = 0.06;    // chance that a hall-facing wall tile is a neon sign
    const double InternalDoorChance = 0.4;   // chance that a wall shared by two rooms gets a door between them
    const double WindowChance = 0.15;  // chance that a hall-facing wall tile is a lit window

    // ── Look tuning ──
    const int ShadeScale = 6;          // size of the brightness patches, in tiles (bigger = larger, softer patches)
    const int ShadeLevels = 3;         // brightness steps each way (0 = no variation at all)
    const int GlowRadius = 2;          // how far neon light reaches, in tiles (walls stop it)
    const double GlowStrength = 0.30;  // light right next to a neon sign (0.0 to 1.0); it fades with distance

    // Viewport layout: size relative to the window, and space around it
    const double ViewWidthPercent = 0.60;    // viewport width  = 60% of the window width
    const double ViewHeightPercent = 0.80;   // viewport height = 80% of the window height
    int PanelStart;                       // column where the left panel starts
    const int PanelPadding = 4;
    const int PanelWidth = 50;                        // width of the left panel, in columns
    const int MarginLeft = 4;                    // the viewport starts on the left
    const int MarginTop = 2;                 // empty rows between the window top and the viewport
    const int HudLines = 2;                  // lines of text shown under the viewport
    public string lastMessage;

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

    public Map(string[] layout) : this(layout[0].Length, layout.Length, layout) { }
    public Map(int width, int height, Prefab prefab) : this(width, height, null, prefab) { }

    Map(int width, int height, string[]? layout, Prefab? prefab = null)
    {
        this.prefab = prefab;
        reserved = new bool[height, width];

        Width = width;
        Height = height;
        tiles = new Tile[height, width];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                tiles[y, x] = new Tile(TileType.Empty);
            }
        }

        shade = new sbyte[height, width];
        glow = new Rgb[height, width];
        look = new Cell[width * height];
        dimLook = new Cell[width * height];
        lit = new bool[height, width];
        fov = new Fov(width, height);

        if (layout == null)
        {
            var rng = new Random();
            GenerateFloor(rng);
            GenerateShades(rng);
        }
        else
        {
            LoadLayout(layout);
            GenerateShades(new Random(1));   // fixed seed: the same brightness stains every run
        }

        GenerateGlow();
        MarkGlowLit();
        BakeLook();

        // ─────────────── TEST OBJECTS ───────────────

        tiles[16, 25].Objects.Add(new Ammunition(AmmoType.Heavy, 15));

        tiles[18, 25].Objects.Add(new Ammunition(AmmoType.Heavy, 10));
        tiles[18, 25].Objects.Add(new Malorian());

        tiles[18, 27].Objects.Add(new Key(KeyTypes.Elevator));

        tiles[19, 70].Objects.Add(new NetRunner());

        // Refresh affected cells
        BakeCell(25, 16);
        BakeCell(25, 18);
        BakeCell(27, 18);
        BakeCell(70, 19);
    }


    // Builds the world from rows of text (see Lobby.cs for the legend)
    void LoadLayout(string[] layout)
    {
        for (int y = 0; y < Height; y++)
        {
            if (layout[y].Length != Width)
                throw new InvalidOperationException($"Layout row {y} has {layout[y].Length} characters, expected {Width}");

            for (int x = 0; x < Width; x++)
            {
                char c = layout[y][x];
                if (c == '@') { SpawnX = x; SpawnY = y; }

                tiles[y, x] = c switch
                {
                    '#' => new Tile(TileType.Wall),
                    'C' => new Tile(TileType.Counter),
                    '[' => new Tile(TileType.NetRunningChair),
                    'W' => new Tile(TileType.Window),
                    'E' => new Tile(TileType.Elevator),
                    'V' => new Tile(TileType.Vent),

                    '+' => CreateDoorTile(x, y, KeyTypes.None),

                    'e' => CreateDoorTile(x, y, KeyTypes.Elevator),

                    'o' => CreateDoorTile(x, y, KeyTypes.ExecutiveOffice),

                    'd' => CreateDoorTile(x, y, KeyTypes.PackageDeliveryArea),

                    'n' => CreateDoorTile(x, y, KeyTypes.NetRunnerChamber),

                    '.' or '@' => new Tile(TileType.HallFloor),
                    ',' => new Tile(TileType.Floor),
                    'p' => new Tile(TileType.NeonPink),
                    'c' => new Tile(TileType.NeonCyan),
                    'y' => new Tile(TileType.NeonYellow),
                    'v' => new Tile(TileType.NeonPurple),

                    _ => throw new InvalidOperationException($"Unknown layout character '{c}'")
                };

                lit[y, x] = true;   // the whole lobby is lit for now
            }
        }
    }

    // Draws a hand-made block before the city is generated. Its tiles are reserved: halls,
    // rooms, doors and decorations leave them alone. It is lit, like the lobby.
    void StampPrefab(Prefab block)
    {
        for (int ry = 0; ry < block.Rows.Length; ry++)
            for (int rx = 0; rx < block.Rows[ry].Length; rx++)
            {
                int x = block.X + rx, y = block.Y + ry;
                tiles[y, x] = TileFromChar(block.Rows[ry][rx], x, y);
                reserved[y, x] = true;
                lit[y, x] = true;
            }
    }
    static Tile TileFromChar(char c, int x, int y) => c switch
    {
        '#' => new Tile(TileType.Wall),
        'C' => new Tile(TileType.Counter),
        '[' => new Tile(TileType.NetRunningChair),
        'W' => new Tile(TileType.Window),
        'E' => new Tile(TileType.Elevator),
        'V' => new Tile(TileType.Vent),

        '+' => CreateDoorTile(x, y, KeyTypes.None),

        'e' => CreateDoorTile(x, y, KeyTypes.Elevator),

        'o' => CreateDoorTile(x, y, KeyTypes.ExecutiveOffice),

        'd' => CreateDoorTile(x, y, KeyTypes.PackageDeliveryArea),

        'n' => CreateDoorTile(x, y, KeyTypes.NetRunnerChamber),

        '.' or '@' => new Tile(TileType.HallFloor),
        ',' => new Tile(TileType.Floor),
        'p' => new Tile(TileType.NeonPink),
        'c' => new Tile(TileType.NeonCyan),
        'y' => new Tile(TileType.NeonYellow),
        'v' => new Tile(TileType.NeonPurple),

        _ => throw new InvalidOperationException($"Unknown layout character '{c}'")
    };

    static Tile CreateDoorTile(int x, int y, KeyTypes type)
    {
        Tile tile = new Tile(TileType.Floor);
        tile.Objects.Add(new Door(x, y, type));
        return tile;
    }

    // Digs a hall, 3 tiles wide, straight down from (centerX, startY) until it meets a hall of the city
    void ConnectPrefab(int centerX, int startY)
    {
        for (int y = startY; y < Height - EdgeWidth; y++)
        {
            bool met = false;
            for (int x = centerX - 1; x <= centerX + 1; x++)
            {
                if (reserved[y, x]) continue;
                if (tiles[y, x].Type == TileType.HallFloor) met = true;
                tiles[y, x].Type = TileType.HallFloor;
            }
            if (met) return;
        }
    }

    // ───────────────────────── Floor generation ─────────────────────────
    //
    //  1. Halls come first: A few long halls that bend, then extra halls in between
    //     wherever a big stretch of land is still far from any hall. Some of those cross all the way
    //     to another hall, others stop short: dead ends.
    //  3. The land that is left is packed with rooms of all sizes.
    //  4. Doors, neon signs and windows.
    //
    void GenerateFloor(Random rng)
    {
        int edgeWidth = Math.Min(EdgeWidth, Width / 4);

        // All the land starts as bare ground (Empty); the wall is stamped on all sides
        Fill(new Rect(0, 0, Width, Height), TileType.Empty);
        Fill(new Rect(0, 0, edgeWidth, Height), TileType.Wall);                      // west
        Fill(new Rect(Width - edgeWidth, 0, edgeWidth, Height), TileType.Wall);      // east
        Fill(new Rect(0, 0, Width, edgeWidth), TileType.Wall);                       // north
        Fill(new Rect(0, Height - edgeWidth, Width, edgeWidth), TileType.Wall);      // south


        // The player starts on the left side hall, halfway down the map
        SpawnX = edgeWidth + HallWidth / 2;
        SpawnY = Height / 2;

        if (prefab != null) StampPrefab(prefab.Value);   // before the halls: they go around it

        BuildFloor(edgeWidth, rng);

        if (prefab != null)   // the hall in front of the block must lead to the rest of the city
            ConnectPrefab(prefab.Value.X + prefab.Value.Rows[0].Length / 2,
                          prefab.Value.Y + prefab.Value.Rows.Length);

        buildings.Clear();
        PackRooms(rng, MinLot, false);     // main pass: normal rooms, some separated by alleys
        PackRooms(rng, SmallLot, true);    // second pass: small rooms in the leftover gaps

        // Every room is built: now each one gets a door, then the neon signs and windows.
        // (Both need the finished city, to know which walls face a hall.)
        PlaceDoors(rng);
        PlaceInternalDoors(rng);
        DecorateWalls(rng);
    }

    // ── halls ──

    void BuildFloor(int edgeWidth, Random rng)
    {
        int firstColumn = edgeWidth + HallWidth;

        // The edge hall, along the wall
        PaintHall(new Rect(edgeWidth, 0, HallWidth, Height));

        // Two long east-west avenues and two long north-south avenues. They bend: now and then
        // they shift sideways by a few tiles, which makes a turn.
        foreach (double fraction in new[] { 0.30, 0.70 })
        {
            int across = (int)(Height * fraction) + rng.Next(-6, 7);
            PaintHalls(true, firstColumn, Width, across, AvenueWidth, 0.8, 8, 4, Height - 4, rng);
        }
        foreach (double fraction in new[] { 0.38, 0.72 })
        {
            int across = firstColumn + (int)((Width - firstColumn) * fraction) + rng.Next(-8, 9);
            PaintHalls(false, 0, Height, across, AvenueWidth, 0.8, 8, firstColumn + 4, Width - 4, rng);
        }

        // Extra halls into the places that are still too far from any hall
        FillDeepPockets(rng);
    }

    // Paints a hall along one axis, from start to end, as straight pieces 14 to 32 tiles long.
    // Between two pieces the hall may "jog": it shifts sideways by a few tiles, making a turn.
    //   horizontal  true = runs east-west (start/end are x positions), false = north-south (y positions)
    //   across      where the hall starts on the other axis (its top row, or its left column)
    //   minAcross / maxAcross   the hall never leaves this range on the other axis
    void PaintHalls(bool horizontal, int start, int end, int across, int width,
                     double jogChance, int jogMax, int minAcross, int maxAcross, Random rng)
    {
        int limit = Math.Max(minAcross, maxAcross - width);
        int position = start;
        int offset = Math.Clamp(across, minAcross, limit);

        while (position < end)
        {
            int length = Math.Min(end - position, rng.Next(14, 33));
            PaintHall(horizontal ? new Rect(position, offset, length, width)
                                 : new Rect(offset, position, width, length));
            position += length;
            if (position >= end) break;

            if (rng.NextDouble() < jogChance)
            {
                int newOffset = Math.Clamp(offset + rng.Next(-jogMax, jogMax + 1), minAcross, limit);

                // A short crosswise piece joins the old position to the new one
                int low = Math.Min(offset, newOffset);
                int span = Math.Abs(newOffset - offset) + width;
                PaintHall(horizontal ? new Rect(position, low, width, span)
                                     : new Rect(low, position, span, width));
                offset = newOffset;
            }
        }
    }

    // Paints hall on a rectangle, but never over the outer wall or outside the map
    void PaintHall(Rect area)
    {
        for (int y = Math.Max(EdgeWidth, area.Y); y < Math.Min(Height - EdgeWidth, area.Bottom); y++)
            for (int x = Math.Max(EdgeWidth, area.X); x < Math.Min(Width - EdgeWidth, area.Right); x++)
                if (!reserved[y, x]) tiles[y, x].Type = TileType.HallFloor;
    }

    // While some land is more than MaxBlockDepth tiles away from every hall, add a hall into it.
    // The hall starts at the nearest hall and runs in a straight line to that far point.
    // It then either carries on until it meets another hall (a through hall)
    // or stops a few tiles after the far point (a dead end).
    void FillDeepPockets(Random rng)
    {
        var ignored = new bool[Height, Width];   // pockets we couldn't connect: we don't try them again

        for (int attempt = 0; attempt < MaxBranches; attempt++)
        {
            int[,] distance = DistanceToHall();

            // The land tile that is farthest from any street (walls don't count as land)
            int best = 0, deepX = -1, deepY = -1;
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    if (!ignored[y, x] && tiles[y, x].Type != TileType.Wall
                        && distance[y, x] != int.MaxValue && distance[y, x] > best)
                    {
                        best = distance[y, x];
                        deepX = x;
                        deepY = y;
                    }

            if (best <= MaxBlockDepth) return;   // every part of the city is close enough to a hall

            // The nearest hall in a straight line from there, looking in each of the 4 directions
            int nearest = int.MaxValue, dirX = 0, dirY = 0;
            foreach (var (dx, dy) in Directions)
            {
                int steps = StepsToHall(deepX, deepY, dx, dy);
                if (steps >= 0 && steps < nearest)
                {
                    nearest = steps;
                    dirX = dx;
                    dirY = dy;
                }
            }

            if (nearest == int.MaxValue)
            {
                // No straight way to a hall from here: leave this pocket as it is
                for (int y = deepY - MaxBlockDepth; y <= deepY + MaxBlockDepth; y++)
                    for (int x = deepX - MaxBlockDepth; x <= deepX + MaxBlockDepth; x++)
                        if (InBounds(x, y)) ignored[y, x] = true;
                continue;
            }

            int width = rng.Next(2, 4);        // 2 or 3 tiles wide
            bool horizontal = dirY == 0;       // the hall runs towards the hall we found

            // Where the new hall ends
            int endX, endY;
            if (rng.NextDouble() < ThroughHallChance)
            {
                // Through hall: carry on past the far point, until another hall or the map edge
                int x = deepX, y = deepY;
                while (InBounds(x - dirX, y - dirY)
                       && tiles[y - dirY, x - dirX].Type != TileType.HallFloor)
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

            // The hall goes from the hall we found (hallX, hallY) to its end
            int hallX = deepX + dirX * nearest;
            int hallY = deepY + dirY * nearest;
            int x0 = Math.Min(hallX, endX), x1 = Math.Max(hallX, endX);
            int y0 = Math.Min(hallY, endY), y1 = Math.Max(hallY, endY);

            if (horizontal)
                PaintHalls(true, x0, x1 + 1, deepY - width / 2, width, 0.5, 3, 1, Height - 1, rng);
            else
                PaintHalls(false, y0, y1 + 1, deepX - width / 2, width, 0.5, 3, 1, Width - 1, rng);
        }
    }

    // Number of steps from (x, y) to the first hall in a straight line, or -1 if the edge of the map
    // or the edge of the map comes first
    int StepsToHall(int x, int y, int dx, int dy)
    {
        int steps = 0;
        while (InBounds(x, y) && tiles[y, x].Type != TileType.HallFloor)
        {
            if (reserved[y, x]) return -1;   // a wall of a stamped block: not a way through
            x += dx;
            y += dy;
            steps++;
        }
        return InBounds(x, y) && tiles[y, x].Type == TileType.HallFloor ? steps : -1;
    }

    // For every land tile: how many steps to the nearest hall (int.MaxValue for the edge of the map)
    int[,] DistanceToHall()
    {
        var distance = new int[Height, Width];
        var queue = new Queue<(int X, int Y)>();

        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (tiles[y, x].Type == TileType.HallFloor)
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
                if (!InBounds(nx, ny)) continue;
                if (distance[ny, nx] <= distance[cy, cx] + 1) continue;

                distance[ny, nx] = distance[cy, cx] + 1;
                queue.Enqueue((nx, ny));
            }
        }

        return distance;
    }

    bool InBounds(int x, int y) => x >= 0 && x < Width && y >= 0 && y < Height;

    // ── Rooms ──

    // Packs the free land (bare ground left between the halls) with rooms.
    // Going through the map row by row, the first free tile found becomes the top-left corner of a lot
    // of random size, as big as the free space allows. Because every lot is placed against the ones
    // before it, the buildings fit together tightly, whatever the shape of the land.
    // Strips of land too narrow for a building stay bare ground.
    void PackRooms(Random rng, int minLot, bool fillGaps)
    {
        var free = new bool[Height, Width];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                free[y, x] = tiles[y, x].Type == TileType.Empty || IsBorderWall(x, y)
                             || (fillGaps && tiles[y, x].Type == TileType.Wall);   // gap pass: may share any existing wall

        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (!free[y, x]) continue;

                int availableW = RunRight(free, x, y);
                if (availableW < minLot) { free[y, x] = false; continue; }

                int w = rng.Next(minLot, Math.Min(MaxLotSide, availableW) + 1);
                if (availableW - w < minLot) w = availableW;

                int availableH = AvailableHeight(free, x, y, w);
                while (availableH < minLot && w > minLot)
                {
                    w--;
                    availableH = AvailableHeight(free, x, y, w);
                }
                if (availableH < minLot) { free[y, x] = false; continue; }

                int h = rng.Next(minLot, Math.Min(MaxLotSide, availableH) + 1);
                if (availableH - h < minLot) h = availableH;

                for (int j = y; j < y + h; j++)
                    for (int i = x; i < x + w; i++)
                        free[j, i] = false;

                BuildLot(new Rect(x, y, w, h), rng);

                // Right side: share the wall with the next room, or leave a one-tile alley
                if (fillGaps || rng.NextDouble() < ShareWallChance)
                {
                    for (int j = y; j < y + h; j++)
                        if (tiles[j, x + w - 1].Type == TileType.Wall) free[j, x + w - 1] = true;
                }
                else
                {
                    for (int j = y; j < y + h; j++)
                        if (x + w < Width) free[j, x + w] = false;
                }

                // Bottom side: same
                if (fillGaps || rng.NextDouble() < ShareWallChance)
                {
                    for (int i = x; i < x + w; i++)
                        if (tiles[y + h - 1, i].Type == TileType.Wall) free[y + h - 1, i] = true;
                }
                else
                {
                    for (int i = x; i <= x + w; i++)
                        if (y + h < Height && i < Width) free[y + h, i] = false;
                }
            }
    }

    // The innermost layer of the surrounding wall. Buildings may use it as their own outer wall.
    bool IsBorderWall(int x, int y) =>
        tiles[y, x].Type == TileType.Wall
        && x >= EdgeWidth - 1 && x <= Width - EdgeWidth
        && y >= EdgeWidth - 1 && y <= Height - EdgeWidth;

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
        bool isLit = rng.NextDouble() < LitRoomChance;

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
                    // Keep a wall shared with a neighbouring building; otherwise it's a small plaza
                    if (tiles[worldY, worldX].Type != TileType.Wall)
                        tiles[worldY, worldX].Type = TileType.HallFloor;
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

                tiles[worldY, worldX].Type = isWall ? TileType.Wall : TileType.Floor;
                if (isLit) lit[worldY, worldX] = true;   // never reset: a wall shared with a lit room stays lit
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
    static readonly TileType[] NeonTiles = { TileType.NeonPink, TileType.NeonYellow, TileType.NeonCyan, TileType.NeonPurple };

    // Gives every building a door on a wall that faces ground the player can walk to.
    // A building with no such wall (for example one surrounded by other buildings) stays sealed.
    void PlaceDoors(Random rng)
    {
        bool[,] reachable = FindReachableGround();

        // Open ground outside that the player can really get to (not an enclosed courtyard)
        bool IsReachableHall(int x, int y) => IsHall(x, y) && reachable[y, x];

        foreach (var walls in buildings)
        {
            var candidates = new List<(int X, int Y)>();
            foreach (var (x, y) in walls)
            {
                if (reserved[y, x]) continue;

                if (IsFlatWallFacing(x, y, IsReachableHall) && HasFloorBehind(x, y, IsReachableHall))
                    candidates.Add((x, y));
            }
            if (candidates.Count == 0) continue;

            var (doorX, doorY) = candidates[rng.Next(candidates.Count)];
            tiles[doorY, doorX].Type = TileType.Floor;
            tiles[doorY, doorX].Objects.Add(new Door(doorX, doorY, KeyTypes.None));
        }
    }

    // True if, on the side of this wall tile that faces open ground, the 3 tiles on the opposite
    // (inside) side are all room floor: the door will open into a real room, not into another wall
    bool HasFloorBehind(int x, int y, Func<int, int, bool> isOpen)
    {
        foreach (var (dx, dy) in Directions)
        {
            if (!isOpen(x + dx, y + dy)) continue;   // this is not the side facing the outside

            // (px, py) runs along the wall
            int px = dy, py = dx;
            bool allFloor = true;
            for (int d = 0; d <= 0; d++)   // was -1 to 1: only the tile right behind the door
            {
                int ix = x - dx + px * d, iy = y - dy + py * d;
                if (!InBounds(ix, iy) || tiles[iy, ix].Type != TileType.Floor) allFloor = false;
            }
            if (allFloor) return true;
        }
        return false;
    }

    // Gives some of the walls shared by two rooms a door, so those rooms are linked.
    // A shared wall is a wall tile with room floor on both opposite sides. Each stretch of
    // shared wall (a run of such tiles along one wall) is rolled ONCE: it gets at most one door.
    void PlaceInternalDoors(Random rng)
    {
        // Horizontal walls: floor above and below, wall left and right. Scan each row, left to right.
        for (int y = 1; y < Height - 1; y++)
        {
            var run = new List<(int X, int Y)>();
            for (int x = 1; x <= Width - 1; x++)
            {
                bool shared = x < Width - 1
                    && tiles[y, x].Type == TileType.Wall
                    && tiles[y - 1, x].Type == TileType.Floor && tiles[y + 1, x].Type == TileType.Floor
                    && IsWall(x - 1, y) && IsWall(x + 1, y);

                if (shared) { run.Add((x, y)); continue; }
                DoorOnRun(run, true, rng);   // the stretch ended: roll for it
            }
        }

        // Vertical walls: floor left and right, wall above and below. Scan each column, top to bottom.
        for (int x = 1; x < Width - 1; x++)
        {
            var run = new List<(int X, int Y)>();
            for (int y = 1; y <= Height - 1; y++)
            {
                bool shared = y < Height - 1
                    && tiles[y, x].Type == TileType.Wall
                    && tiles[y, x - 1].Type == TileType.Floor && tiles[y, x + 1].Type == TileType.Floor
                    && IsWall(x, y - 1) && IsWall(x, y + 1);

                if (shared) { run.Add((x, y)); continue; }
                DoorOnRun(run, false, rng);
            }
        }
    }

    // Maybe puts one door on a tile of a stretch of shared wall, then empties the stretch.
    // Only tiles with open floor all along both sides are allowed (no doors at junctions or corners).
    void DoorOnRun(List<(int X, int Y)> run, bool horizontal, Random rng)
    {
        if (run.Count > 0)
        {
            if (rng.NextDouble() < InternalDoorChance)
            {
                // Prefer a tile with open floor all along both sides; otherwise any tile of the shared wall
                var spots = new List<(int X, int Y)>();
                foreach (var (x, y) in run)
                    if (IsClearDoorSpot(x, y, horizontal))
                        spots.Add((x, y));
                if (spots.Count == 0) spots = run;

                var (dx, dy) = spots[rng.Next(spots.Count)];
                tiles[dy, dx].Type = TileType.Floor;
                tiles[dy, dx].Objects.Add(new Door(dx, dy, KeyTypes.None));
            }
        }
        run.Clear();
    }

    // True if the 3 tiles on each side of the wall tile (diagonals included) are all room floor
    bool IsClearDoorSpot(int x, int y, bool horizontal)
    {
        for (int d = -1; d <= 1; d++)
        {
            if (horizontal)
            {
                if (tiles[y - 1, x + d].Type != TileType.Floor || tiles[y + 1, x + d].Type != TileType.Floor) return false;
            }
            else
            {
                if (tiles[y + d, x - 1].Type != TileType.Floor || tiles[y + d, x + 1].Type != TileType.Floor) return false;
            }
        }
        return true;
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
                if (reserved[y, x]) continue;
                if (tiles[y, x].Type != TileType.Wall) continue;
                if (!IsFlatWallFacing(x, y, IsHall)) continue;

                double roll = rng.NextDouble();
                if (roll < NeonChance)
                    tiles[y, x].Type = NeonTiles[rng.Next(NeonTiles.Length)];
                else if (roll < NeonChance + WindowChance)
                    tiles[y, x].Type = TileType.Window;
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
    bool IsWall(int x, int y) => TileInfo.BlocksLight(tiles[y, x].Type);

    // Open ground outside the buildings
    bool IsHall(int x, int y) =>
        tiles[y, x].Type is TileType.HallFloor or TileType.Empty;

    // Fills a rectangle with one tile type
    void Fill(Rect area, TileType tile)
    {
        for (int y = area.Y; y < area.Bottom; y++)
            for (int x = area.X; x < area.Right; x++)
                tiles[y, x].Type = tile;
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
    public void Draw(int playerX, int playerY, Player player)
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
                current[y * viewW + x] = fov.Visible[wy, wx] ? look[index]
                                       : fov.Seen[wy, wx] ? dimLook[index]
                                       : Unseen;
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

        DrawPanel(playerX, playerY, player);

        AppendMove(MarginLeft, MarginTop + viewH);
        frame.Append($"Position: ({playerX}, {playerY})").Append(Esc).Append('K');

        AppendMove(MarginLeft, MarginTop + viewH + 1);
        frame.Append("Move: numpad   Quit: Q");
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

    public TileType TileAt(int x, int y) => tiles[y, x].Type;

    // The tile of this kind nearest to (nearX, nearY), or null if the floor has none
    public (int X, int Y)? FindTile(TileType kind, int nearX, int nearY)
    {
        (int X, int Y)? best = null;
        int bestDistance = int.MaxValue;

        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (tiles[y, x].Type != kind) continue;

                int distance = Math.Abs(x - nearX) + Math.Abs(y - nearY);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = (x, y);
                }
            }

        return best;
    }

    public Door? GetNearbyDoor(int playerX, int playerY)
    {
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                foreach (GameObject obj in tiles[y, x].Objects)
                {
                    if (obj is not Door door)
                        continue;

                    // Distance from the original doorway
                    int doorwayDistance =
                        Math.Abs(playerX - door.X) +
                        Math.Abs(playerY - door.Y);

                    // Distance from the door's current position
                    int doorDistance =
                        Math.Abs(playerX - x) +
                        Math.Abs(playerY - y);

                    if (doorwayDistance == 1 || doorDistance == 1)
                        return door;
                }
            }
        }

        return null;
    }

    public bool IsDoorwayOccupied(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return true;

        return tiles[y, x].Objects.Any(obj => obj is not Door);
    }

    public void MoveDoor(Door door, int targetX, int targetY)
    {
        if (!InBounds(targetX, targetY))
            return;

        // Find the door's current position
        int oldX = -1;
        int oldY = -1;

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (tiles[y, x].Objects.Remove(door))
                {
                    oldX = x;
                    oldY = y;
                    break;
                }
            }

            if (oldX != -1)
                break;
        }

        if (oldX == -1)
            return;

        // Move the door to its new tile
        tiles[targetY, targetX].Objects.Add(door);

        // Refresh both positions in the rendering cache
        BakeCell(oldX, oldY);
        BakeCell(targetX, targetY);
    }

    // How each tile type is written in the HUD
    static readonly Dictionary<TileType, string> TileNames = BuildTileNames();

    static Dictionary<TileType, string> BuildTileNames()
    {
        var names = new Dictionary<TileType, string>();
        foreach (TileType tile in Enum.GetValues<TileType>())
            names[tile] = Humanize(tile.ToString());

        names[TileType.Empty] = "Bare ground";   // rename any tile here
        return names;
    }

    // "HallFloor" -> "Hall floor"
    static string Humanize(string name)
    {
        var text = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i])) text.Append(' ').Append(char.ToLower(name[i]));
            else text.Append(name[i]);
        }
        return text.ToString();
    }

    // The left panel: what the player is standing on

    void DrawPanel(int playerX, int playerY, Player player)
    {
        Tile tile = tiles[playerY, playerX];
        TileType here = tile.Type;

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0x808080);
        WritePanelLine(0, "STANDING ON");

        frame.Append(Esc).Append("0m");
        WritePanelLine(1, TileNames[here]);

        // A hint when the tile can be used
        WritePanelLine(2, here is TileType.Elevator or TileType.Vent
            ? "W : up    s : down"
            : "");

        // ─────────────── OBJECTS ───────────────

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0x808080);

        WritePanelLine(4, player.IsPickingUp
            ? "PICK UP - ENTER TO COLLECT"
            : "OBJECTS - Press P to pickup");

        List<GameObject> displayedObjects = player.IsPickingUp
            ? tile.Objects.Where(obj => obj.CanPickup).ToList()
            : tile.Objects;

        for (int i = 0; i < 5; i++)
        {
            if (i < displayedObjects.Count)
            {
                bool selected = player.IsPickingUp &&
                    i == player.SelectedGroundItemIndex;

                frame.Append(Esc).Append("0m");

                if (selected)
                    AppendColor(38, 0xD6B45C);
                else
                    AppendColor(38, 0xA0A0A0);

                string marker = selected ? "> " : "- ";

                GameObject item = displayedObjects[i];

                string itemName = item.Name;

                if (item.StackCount > 1)
                {
                    itemName += $" x{item.StackCount}";
                }

                WritePanelLine(
                    5 + i,
                    marker + itemName
                );
            }
            else
            {
                WritePanelLine(5 + i, "");
            }
        }

        WritePanelLine(10, displayedObjects.Count > 5
            ? $"+ {displayedObjects.Count - 5} more"
            : "");

        // ─────────────── DOOR INTERACTION ───────────────

        Door? nearbyDoor = GetNearbyDoor(playerX, playerY);

        if (nearbyDoor != null)
        {
            frame.Append(Esc).Append("0m");
            AppendColor(38, 0xD6B45C);

            WritePanelLine(
                12,
                nearbyDoor.IsOpen
                    ? "D - Close door"
                    : "D - Open door"
            );
        }
        else
        {
            WritePanelLine(12, "");
        }

        // ─────────────── LAST MESSAGE ───────────────

        if (lastMessage != null)
        {
            frame.Append(Esc).Append("0m");
            AppendColor(38, 0xA0A0A0);

            WritePanelLine(15, lastMessage);
        }

        // ─────────────── INVENTORY ───────────────

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0x808080);
        WritePanelLine(17, "INVENTORY");
        WritePanelLine(18, "UP/DOWN: Cycle   O: Drop");
        WritePanelLine(19, "E: Equip   U: Unequip");

        int visibleItems = 5;
        int inventoryCount = player.inventory.Count;
        int selectedIndex = player.SelectedInventoryIndex;
        List<GameObject> equipedItems = player.equipedItems;

        // Determine which 5 items to display
        int startIndex = Math.Max(0, selectedIndex - 2);

        if (startIndex + visibleItems > inventoryCount)
            startIndex = Math.Max(0, inventoryCount - visibleItems);

        for (int i = 0; i < visibleItems; i++)
        {
            int itemIndex = startIndex + i;

            if (itemIndex >= inventoryCount)
            {
                WritePanelLine(20 + i, "");
                continue;
            }

            GameObject item = player.inventory[itemIndex];

            bool selected = itemIndex == selectedIndex;
            bool equiped = false;

            if (equipedItems.IndexOf(item) != -1)
            {
                equiped = true;
            }
            else
            {
                equiped = false;
            }

            frame.Append(Esc).Append("0m");

            if (equiped)
                AppendColor(38, 0xBE3737);
            else if (selected)
                AppendColor(38, 0xD6B45C);
            else
                AppendColor(38, 0xA0A0A0);

            string marker = selected ? "> " : "  ";

            string itemName = item.Name;

            if (item.StackCount > 1)
            {
                itemName += $" x{item.StackCount}";
            }

            WritePanelLine(20 + i, marker + itemName);
        }

        frame.Append(Esc).Append("0m");

    }

    // One line of the panel, padded to the panel width so it fully overwrites the previous text.
    // (Plain ASCII only: the frame is sent as ASCII.)
    public void WritePanelLine(int line, string text)
    {
        AppendMove(PanelStart, MarginTop + line);
        if (text.Length > PanelWidth) text = text[..PanelWidth];
        frame.Append(text.PadRight(PanelWidth));
    }

    public bool TileHasObjects(int x, int y)
    {
        return !InBounds(x, y) || tiles[y, x].Objects.Count > 0;
    }

    public List<GameObject> GetPickupableObjectsAt(int x, int y)
    {
        if (!InBounds(x, y))
            return new List<GameObject>();

        return tiles[y, x].Objects
            .Where(obj => obj.CanPickup)
            .ToList();
    }

    public List<GameObject> GetAllObjectsAt(int x, int y)
    {
        if (!InBounds(x, y))
            return new List<GameObject>();

        return tiles[y, x].Objects;
    }

    public bool RemoveObjectAt(int x, int y, GameObject obj)
    {
        if (!InBounds(x, y))
            return false;

        if (!tiles[y, x].Objects.Remove(obj))
            return false;

        BakeCell(x, y);
        return true;
    }

    public void AddObjectAt(int x, int y, GameObject obj)
    {
        if (!InBounds(x, y))
            return;

        Tile tile = tiles[y, x];

        // Try merging with existing stacks.
        foreach (GameObject existing in tile.Objects)
        {
            if (obj.StackCount <= 0)
                break;

            if (existing.StackCount >= existing.MaxStackSize)
                continue;

            existing.AddToStack(obj);
        }

        // If some items remain, create a new stack.
        if (obj.StackCount > 0)
        {
            tile.Objects.Add(obj);
        }

        BakeCell(x, y);
    }
}