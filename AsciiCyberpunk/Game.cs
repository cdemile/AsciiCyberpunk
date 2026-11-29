using System;

namespace AsciiCyberpunk;

// ───────────────────────── Game ─────────────────────────
class Game
{
    int playerX ;
    int playerY ;
    readonly Map map = new(200, 100);   // <- keep the map size you were using

    public void Run()
    {
        playerX = map.SpawnX;
        playerY = map.SpawnY;
        
        Console.CursorVisible = false;
        Console.Clear();

        bool needsRedraw = true;   // draw once at the start

        while (true)
        {
            // Only draw when something changed: nothing to redraw if the player walked into a wall
            if (needsRedraw)
            {
                map.Draw(playerX, playerY);

                // Throw away key presses that piled up while we were drawing
                while (Console.KeyAvailable) Console.ReadKey(true);
                needsRedraw = false;
            }

            ConsoleKey key = Console.ReadKey(true).Key;
            if (key == ConsoleKey.Q) break;

            // Chaque touche donne un déplacement (dx, dy)
            var (dx, dy) = key switch
            {
                ConsoleKey.UpArrow or ConsoleKey.NumPad8 => (0, -1),
                ConsoleKey.DownArrow or ConsoleKey.NumPad2 => (0, 1),
                ConsoleKey.LeftArrow or ConsoleKey.NumPad4 => (-1, 0),
                ConsoleKey.RightArrow or ConsoleKey.NumPad6 => (1, 0),
                ConsoleKey.UpArrow or ConsoleKey.NumPad1 => (-1, 1),
                ConsoleKey.DownArrow or ConsoleKey.NumPad3 => (1, 1),
                ConsoleKey.LeftArrow or ConsoleKey.NumPad7 => (-1, -1),
                ConsoleKey.RightArrow or ConsoleKey.NumPad9 => (1, -1),
                _ => (0, 0)
            };

            // Redraw if the player moved, or if the window was resized in the meantime
            needsRedraw = TryMove(dx, dy) || map.WindowResized;
        }

        Console.CursorVisible = true;
    }

    // dx/dy = variation de position ; returns true if the player actually moved
    bool TryMove(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return false;   // not a movement key

        int nx = playerX + dx;
        int ny = playerY + dy;

        if (!map.IsWalkable(nx, ny)) return false;

        playerX = nx;
        playerY = ny;
        return true;
    }
}