using System;
using System.Collections.Generic;
using System.Linq;

namespace AsciiCyberpunk;

// ───────────────────────── Colors ─────────────────────────
// A color: red, green and blue, each from 0 to 255 (true color, 16.7 million possibilities)
readonly record struct Rgb(byte R, byte G, byte B)
{
    // The three values in one number (0xRRGGBB): handy to compare or store colors quickly
    public int Packed => (R << 16) | (G << 8) | B;

    // Brighter (positive amount) or darker (negative): adds the same amount to red, green and blue
    public Rgb Shift(int amount) =>
        new Rgb(ClampToByte(R + amount), ClampToByte(G + amount), ClampToByte(B + amount));

    // Multiplies the brightness: 0.5 = half as bright, 0.0 = black
    public Rgb Dim(double factor) =>
        new Rgb(ClampToByte(R * factor), ClampToByte(G * factor), ClampToByte(B * factor));

    // Adds two colors (used to mix light on top of a background)
    public static Rgb operator +(Rgb a, Rgb b) =>
        new Rgb(ClampToByte(a.R + b.R), ClampToByte(a.G + b.G), ClampToByte(a.B + b.B));

    static byte ClampToByte(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);
}

// Every color of the game map lives here. To change the look of a tile, change its line:
// no other file needs to be touched.
// Some cyberpunk ideas to try: neon pink (255, 40, 160), electric cyan (0, 230, 255),
// amber window (255, 170, 40), asphalt (35, 35, 45), deep water (10, 40, 90), purple wall (60, 40, 110).
static class Palette
{
    // Nature
    public static readonly Rgb Grass = new(145, 170, 90);
    public static readonly Rgb Tree = new(135, 110, 46);
    public static readonly Rgb Water = new(25, 55, 105);
    public static readonly Rgb Ground = new(165, 125, 105);     // bare ground

    // City
    public static readonly Rgb Road = new(35, 35, 45);
    public static readonly Rgb Sidewalk = new(75, 75, 65);
    public static readonly Rgb Wall = new(120, 115, 100);
    public static readonly Rgb Floor = new(165, 125, 105);
    public static readonly Rgb Door = new(185, 185, 185);
    public static readonly Rgb LockedDoor = new(230, 75, 85);
    public static readonly Rgb NeonPink = new(180, 0, 158);
    public static readonly Rgb NeonYellow = new(249, 241, 165);
    public static readonly Rgb NeonCyan = new(28, 186, 255);
    public static readonly Rgb NeonPurple = new(157, 0, 189);
    public static readonly Rgb Window = new(255, 190, 70);      // lit window
    public static readonly Rgb Vent = new(75, 70, 65);
    public static readonly Rgb Elevator = new(35, 20, 120);

    // Other
    public static readonly Rgb Player = new(242, 242, 242);
    public static readonly Rgb Unknown = new(180, 0, 158);     // tile with no entry in Look(): easy to spot
}

// ───────────────────────── Tile ─────────────────────────
// Every cell of the world is a Tile instead of a raw char.
class Tile
{
    public TileType Type { get; set; }

    public List<GameObject> Objects { get; } = new();

    public Tile(TileType type)
    {
        Type = type;
    }

    public GameObject? MostImportantObject
    {
        get
        {
            GameObject? result = null;
            foreach (GameObject obj in Objects)
            {
                if (result == null || obj.Category > result.Category)
                {
                    result = obj;
                }
            }
            return result;
        }
    }
}

// To add a new kind of tile: add a name here, a color in Palette, then one line in Look() and (if it blocks) in IsSolid().
enum TileType : byte
{
    Empty,      // bare ground

    // City
    HallFloor,
    Wall,
    Counter,
    Floor,      // inside a room
    Door,
    LockedDoor,
    NeonPink,   // glowing signs on building walls (they also light up the ground around them)
    NeonYellow,
    NeonCyan,
    NeonPurple,
    Window,      // lit window on a building wall
    Vent,
    Elevator,
}

// How a tile is drawn:
//   Glyph     the character
//   Fg        the color of the character
//   Bg        the color behind the character (null = the console's own background, black)
//   Variation how strongly the brightness may change from one spot to another (0 = always identical).
//             The map gives each spot a "shade" from -3 to +3, so the brightness shifts by shade * Variation.
readonly record struct TileStyle(char Glyph, Rgb Fg, Rgb? Bg = null, int Variation = 0);

static class TileInfo
{
    // Lit things (neon, windows) have a dim version of their own color behind them, so they look like they glow
    const double LitBackground = 0.35;

    public static TileStyle Look(Tile tile)
    {
        // Check whether the tile contains objects
        if (tile.MostImportantObject is GameObject obj)
        {
            return new TileStyle(
                obj.Glyph,
                obj.Color
            );
        }

        // Otherwise, display the terrain
        return Look(tile.Type);
    }

    public static TileStyle Look(TileType tile) => tile switch
    {
        TileType.Empty => new TileStyle(' ', Palette.Ground, Variation: 5),

        TileType.HallFloor => new TileStyle('.', Palette.Road, Variation: 3),
        TileType.Wall => new TileStyle('#', Palette.Wall, Variation: 5),
        TileType.Counter => new TileStyle('#', Palette.Wall),
        TileType.Floor => new TileStyle('.', Palette.Floor, Variation: 3),
        TileType.Door => new TileStyle('+', Palette.Door),
        TileType.LockedDoor => new TileStyle('+', Palette.LockedDoor),

        // Same character as a wall, so buildings keep their shape, but bright and glowing
        TileType.Window => new TileStyle('#', Palette.Window, Palette.Window.Dim(LitBackground)),
        TileType.Vent => new TileStyle('#', Palette.Vent),
        TileType.Elevator => new TileStyle('E', Palette.Elevator, Palette.Elevator.Dim(LitBackground)),

        TileType.NeonPink => new TileStyle('=', Palette.NeonPink, Palette.NeonPink.Dim(LitBackground)),
        TileType.NeonYellow => new TileStyle('=', Palette.NeonYellow, Palette.NeonYellow.Dim(LitBackground)),
        TileType.NeonCyan => new TileStyle('=', Palette.NeonCyan, Palette.NeonCyan.Dim(LitBackground)),
        TileType.NeonPurple => new TileStyle('=', Palette.NeonPurple, Palette.NeonPurple.Dim(LitBackground)),

        _ => new TileStyle('?', Palette.Unknown)
    };

    // Solid tiles block the player
    public static bool IsSolid(TileType tile) =>
        tile is TileType.Wall or TileType.Window /*or (Tile.LockedDoor && Player.hasKey == true)*/ or TileType.Counter || IsLightSource(tile);

    public static bool IsSolid(Tile tile) =>
    IsSolid(tile.Type) || tile.Objects.Any(obj => obj.IsSolid);

    // Tiles that cast colored light on the ground around them (the four neon colors)
    public static bool IsLightSource(TileType tile) =>
        tile is TileType.NeonPink or TileType.NeonYellow or TileType.NeonCyan or TileType.NeonPurple;

    // Tiles that stop light: building walls, windows and signs.
    // (so light can enter a building through its door, but never through its walls)
    public static bool BlocksLight(TileType tile) =>
        tile is TileType.Wall or TileType.Window or TileType.LockedDoor || IsLightSource(tile);

    // Walls, neon signs and closed doors block sight. Windows do not.
    public static bool BlocksSight(TileType tile) =>
        (BlocksLight(tile) && tile != TileType.Window) || tile == TileType.Door || tile == TileType.LockedDoor;
}