using System;
 
namespace AsciiCyberpunk;
 
// ───────────────────────── Tile ─────────────────────────
// Every cell of the world is a Tile instead of a raw char.
// To add a new kind of tile: add a name here, then one line in Look() and (if it blocks) in IsSolid().
enum Tile : byte
{
    Empty,
    Grass,
    Tree,
    Wall,
    Water,

}
 
static class TileInfo
{
    // What a tile looks like: its character and its color
    public static (char Glyph, ConsoleColor Color) Look(Tile tile) => tile switch
    {
        Tile.Empty => (' ', ConsoleColor.Black),
        Tile.Grass => ('"', ConsoleColor.Green),
        Tile.Tree  => ('T', ConsoleColor.DarkYellow),
        Tile.Wall  => ('#', ConsoleColor.DarkRed),
        Tile.Water => ('~', ConsoleColor.DarkCyan),
        _          => ('?', ConsoleColor.Magenta)   // unknown tile: easy to spot while testing
    };
 
    // Solid tiles block the player
    public static bool IsSolid(Tile tile) => tile is Tile.Wall or Tile.Tree or Tile.Water;
}
 