using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AsciiCyberpunk;

partial class Map
{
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

    void IndexDoors()
    {
        doorPositions.Clear();

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                foreach (GameObject obj in tiles[y, x].Objects)
                {
                    if (obj is Door door)
                    {
                        doorPositions[door] = (x, y);
                    }
                }
            }
        }
    }

    public Door? GetNearbyDoor(int playerX, int playerY)
    {
        foreach (var entry in doorPositions)
        {
            Door door = entry.Key;
            int doorX = entry.Value.X;
            int doorY = entry.Value.Y;

            // Distance from the original doorway
            int doorwayDistance =
                Math.Abs(playerX - door.X) +
                Math.Abs(playerY - door.Y);

            // Distance from the door's current position
            int doorDistance =
                Math.Abs(playerX - doorX) +
                Math.Abs(playerY - doorY);

            if (doorwayDistance == 1 || doorDistance == 1)
                return door;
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

        // Find the door's current position.
        if (!doorPositions.TryGetValue(door, out var oldPosition))
            return;

        int oldX = oldPosition.X;
        int oldY = oldPosition.Y;

        // Remove the door from its old tile.
        if (!tiles[oldY, oldX].Objects.Remove(door))
            return;

        // Move the door to its new tile.
        tiles[targetY, targetX].Objects.Add(door);

        // Update its recorded position.
        doorPositions[door] = (targetX, targetY);

        // Refresh both positions in the rendering cache.
        BakeCell(oldX, oldY);
        BakeCell(targetX, targetY);
    }

}
