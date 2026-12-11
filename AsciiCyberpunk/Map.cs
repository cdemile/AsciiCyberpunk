using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Linq;

namespace AsciiCyberpunk;

// ───────────────────────── Map ─────────────────────────
partial class Map
{
    public int Width { get; }
    public int Height { get; }
    readonly Tile[,] tiles;   // [ligne, colonne] = [y, x]
    readonly sbyte[,] shade;  // brightness step of each spot (-ShadeLevels..+ShadeLevels): gives the "stains"
    readonly Rgb[,] glow;     // colored light that neon signs cast on the ground around them\
    readonly Fov fov;                    // what the player can see now, and what they have seen before
    readonly Fov cameraFov;
    readonly bool[,] lit;   // [y, x] true = this tile is lit: it can be seen from far away
    readonly bool[,] cameraVisible; // Camera surveillance
    readonly bool[,] cameraSeen;
    readonly Cell[] dimLook;             // the faded look of every tile, for remembered tiles
                                         // A hand-made block to stamp onto a generated floor, at (X, Y)
    public readonly record struct Prefab(string[] Rows, int X, int Y);
    readonly bool[,] reserved;   // [y, x] true = part of a stamped block: the generation leaves it alone
    readonly Prefab? prefab;     // the block to stamp (null = none)
    static readonly Cell Unseen = new(' ', 0, -1);
    int lastWindowW, lastWindowH;

    // The wall tiles of every building (one list per building), used to give each one a door
    readonly List<List<(int X, int Y)>> rooms = new();
    // Tracks every door and its current position on the map.
    readonly Dictionary<Door, (int X, int Y)> doorPositions = new();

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
    int PanelWidth => Math.Max(0, Console.WindowWidth - PanelStart + 1);                       // width of the left panel, in columns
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
        cameraFov = new Fov(width, height);

        cameraVisible = new bool[height, width];
        cameraSeen = new bool[height, width];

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

        // Record all doors created during map generation.
        IndexDoors();

        GenerateGlow();
        MarkGlowLit();
        BakeLook();

        // ─────────────── TEST OBJECTS ───────────────

        tiles[16, 25].Objects.Add(new Ammunition(AmmoType.Heavy, 15));
        tiles[16, 25].Objects.Add(new SpringKnife());
        tiles[16, 25].Objects.Add(new Hurricane());
        tiles[16, 25].Objects.Add(new Ammunition(AmmoType.Medium, 15));

        tiles[16, 25].Objects.Add(new Scrap());
        tiles[16, 25].Objects.Add(new Flashlight());
        tiles[16, 25].Objects.Add(new Key(KeyTypes.NetRunnerChamber));

        tiles[18, 25].Objects.Add(new Ammunition(AmmoType.Heavy, 10));
        tiles[18, 25].Objects.Add(new Malorian());

        tiles[18, 27].Objects.Add(new Key(KeyTypes.Elevator));

        tiles[18, 28].Objects.Add(new NeuralFirewall());

        tiles[19, 70].Objects.Add(new Saboteur());
        tiles[19, 69].Objects.Add(new Saboteur());
        tiles[19, 71].Objects.Add(new Saboteur());

        tiles[19, 73].Objects.Add(new SecurityCamera());
        tiles[30, 73].Objects.Add(new SecurityCamera());
        tiles[19, 5].Objects.Add(new SecurityCamera());

        tiles[29, 70].Objects.Add(new SecurityGuard());

        // Refresh affected cells
        BakeCell(25, 16);
        BakeCell(25, 18);
        BakeCell(27, 18);
        BakeCell(69, 19);
        BakeCell(70, 19);
        BakeCell(71, 19);
        BakeCell(70, 29);
        BakeCell(73, 19);
        BakeCell(73, 30);
        BakeCell(5, 19);
        BakeCell(28, 18);
    }


}
