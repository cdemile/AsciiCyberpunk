
using System;

namespace AsciiCyberpunk;

partial class Game
{
    // dx/dy = variation de position ; returns true if the player actually moved
    bool TryMove(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
            return false;

        int nx = playerX + dx;
        int ny = playerY + dy;

        if (!map.IsWalkable(nx, ny))
            return false;

        playerX = nx;
        playerY = ny;

        Wait(player.IsMovementSlowed ? 2 : 1);
        return true;
    }

    // Elevators and vents lead to the next floor.
    // direction: +1 = up, -1 = down.
    // Returns true if the player changed floor.
    bool TryChangeFloor(int direction)
    {
        TileType here = map.TileAt(playerX, playerY);

        if (here != TileType.Elevator && here != TileType.Vent)
            return false;

        int target = floor + direction;

        if (target < 0 || target >= FloorCount)
            return false;

        // Later, conditions can go here: a keycard for elevators, a tool for vents...

        floor = target;

        // Arrive on the same kind of tile as the one we took,
        // or at the floor's start if it has none.
        var arrival = map.FindTile(here, playerX, playerY)
                      ?? (map.SpawnX, map.SpawnY);

        playerX = arrival.X;
        playerY = arrival.Y;

        Console.Clear();
        map.Invalidate();

        return true;
    }

    Door? GetNearbyDoor() =>
        map.GetNearbyDoor(playerX, playerY);

    bool TryInteractDoor()
    {
        Door? door = GetNearbyDoor();

        if (door == null)
        {
            AddMessage("There's no door here.");
            return true;
        }

        // CLOSE DOOR
        if (door.IsOpen)
        {
            // Make sure the original doorway is available.
            if (map.IsDoorwayOccupied(door.X, door.Y))
            {
                AddMessage("Something seems to be blocking the door.");
                return true;
            }

            map.MoveDoor(door, door.X, door.Y);
            door.Close();
            AddMessage("You close the door.");
            Wait(1);

            return true;
        }

        // OPEN DOOR

        // Direction from the door toward the player.
        int dx = Math.Sign(playerX - door.X);
        int dy = Math.Sign(playerY - door.Y);

        // Direction away from the player.
        int awayX = -dx;
        int awayY = -dy;

        // Rotate 90 degrees clockwise.
        int rightX = -awayY;
        int rightY = awayX;

        // Calculate diagonal destination.
        int targetX = door.X + awayX + rightX;
        int targetY = door.Y + awayY + rightY;

        // Make sure the destination is available.
        if (!map.IsWalkable(targetX, targetY))
        {
            AddMessage("Something seems to be blocking the door.");
            return true;
        }

        if (map.TileHasObjects(targetX, targetY))
        {
            AddMessage("Something seems to be blocking the door.");
            return true;
        }

        if (door.keyType == KeyTypes.None)
        {
            map.MoveDoor(door, targetX, targetY);
            door.Open();
            AddMessage("You open the door.");
            Wait(1);

            return true;
        }

        bool hasDifferentKey = false;

        foreach (GameObject go in player.equipedItems)
        {
            if (go is Key key && key.KeyType == door.keyType)
            {
                map.MoveDoor(door, targetX, targetY);
                door.Open();
                AddMessage("You unlock and open the door.");
                Wait(1);

                return true;
            }
            else if (go is Key k && k.KeyType != door.keyType)
            {
                hasDifferentKey = true;
            }
        }

        // No matching key found.
        AddMessage(hasDifferentKey
            ? "The reader doesn't recognize this keycard."
            : "You don't have a keycard in your hand.");

        return true;
    }
}
