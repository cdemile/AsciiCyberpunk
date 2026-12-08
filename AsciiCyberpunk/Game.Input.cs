
using System;

namespace AsciiCyberpunk;

partial class Game
{
    bool HandleInput(ConsoleKeyInfo info)
    {
        ConsoleKey key = info.Key;

        // PICKUP
        if (HandlePickupInput(key, out bool pickupRedraw))
            return pickupRedraw;

        // RELOAD
        if (key == ConsoleKey.R)
        {
            int reloadTurns = player.ReloadWeapon();

            if (reloadTurns > 0)
            {
                AddMessage("You reload your weapon.");
                Wait(reloadTurns);
            }
            else
            {
                AddMessage("You cannot reload right now.");
            }

            return true;
        }

        // COMBAT
        if (HandleCombatInput(key, out bool combatRedraw))
            return combatRedraw;

        // INVENTORY
        if (HandleInventoryInput(key, out bool inventoryRedraw))
            return inventoryRedraw;

        // DOORS
        if (key == ConsoleKey.D)
            return TryInteractDoor() || map.WindowResized;

        // FLOOR TRANSITIONS
        if (info.KeyChar == 'w' || info.KeyChar == 's')
        {
            return TryChangeFloor(info.KeyChar == 'w' ? 1 : -1)
                   || map.WindowResized;
        }

        // MOVEMENT
        var (dx, dy) = GetDirection(key);

        return TryMove(dx, dy) || map.WindowResized;
    }

    (int dx, int dy) GetDirection(ConsoleKey key)
    {
        return key switch
        {
            ConsoleKey.NumPad7 => (-1, -1),
            ConsoleKey.NumPad8 => (0, -1),
            ConsoleKey.NumPad9 => (1, -1),
            ConsoleKey.NumPad4 => (-1, 0),
            ConsoleKey.NumPad6 => (1, 0),
            ConsoleKey.NumPad1 => (-1, 1),
            ConsoleKey.NumPad2 => (0, 1),
            ConsoleKey.NumPad3 => (1, 1),
            _ => (0, 0)
        };
    }
}
