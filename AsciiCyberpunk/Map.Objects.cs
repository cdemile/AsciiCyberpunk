using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AsciiCyberpunk;

partial class Map
{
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

    public List<GameObject> GetInteractableObjectsAt(int x, int y)
    {
        return tiles[y, x].Objects
            .Where(obj => obj.CanInteract)
            .ToList();
    }

    public List<GameObject> GetAllObjectsAt(int x, int y)
    {
        if (!InBounds(x, y))
            return new List<GameObject>();

        return tiles[y, x].Objects;
    }

    public List<(Enemy Enemy, int X, int Y)> GetEnemies()
    {
        List<(Enemy Enemy, int X, int Y)> enemies = new();

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                foreach (Enemy enemy in tiles[y, x].Objects.OfType<Enemy>())
                {
                    enemies.Add((enemy, x, y));
                }
            }
        }

        return enemies;
    }

    public List<(SecurityCamera Camera, int X, int Y)> GetCameras()
    {
        List<(SecurityCamera Camera, int X, int Y)> cameras = new();

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                foreach (SecurityCamera camera in
                    tiles[y, x].Objects.OfType<SecurityCamera>())
                {
                    cameras.Add((camera, x, y));
                }
            }
        }

        return cameras;
    }

    public bool RemoveObjectAt(int x, int y, GameObject obj)
    {
        if (!InBounds(x, y))
            return false;

        if (!tiles[y, x].Objects.Remove(obj))
            return false;
        if (obj is Door door)
            doorPositions.Remove(door);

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

            if (obj is Door door)
            {
                doorPositions[door] = (x, y);
            }
        }

        BakeCell(x, y);
    }
}
