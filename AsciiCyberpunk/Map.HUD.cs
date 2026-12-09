using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AsciiCyberpunk;

partial class Map
{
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

    static readonly int[] ActiveHackerColors =
    {
    0xF54B28, // Red
    0xB56BFF, // Purple
    0x4D9EFF, // Blue
    0x45C78A, // Green
    0xF0B84B  // Yellow
};

    int GetActiveHackerColor(int index)
    {
        return ActiveHackerColors[index % ActiveHackerColors.Length];
    }

    void DrawPanel(int playerX, int playerY, Player player)
    {
        Tile tile = tiles[playerY, playerX];
        TileType here = tile.Type;

        // ─────────────── STANDING ON ───────────────

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0x808080);
        WritePanelLine(0, "STANDING ON");

        frame.Append(Esc).Append("0m");
        WritePanelLine(1, TileNames[here]);

        WritePanelLine(2, here is TileType.Elevator or TileType.Vent
            ? "W : up    s : down"
            : "");

        // ─────────────── PLAYER HEALTH ───────────────

        int healthPercent = (int)(
            (double)player.CurrentHealth / player.MaxHealth * 100);

        frame.Append(Esc).Append("0m");

        if (healthPercent <= 25)
            AppendColor(38, 0xBE3737);
        else if (healthPercent <= 50)
            AppendColor(38, 0xD6B45C);
        else
            AppendColor(38, 0x36B66A);

        WritePanelLine(3,
            $"HP: {player.CurrentHealth} / {player.MaxHealth}");

        // ─────────────── ACTIVE HACKS ───────────────

        List<Enemy> activeHackers = GetEnemies()
            .Where(e => e.Enemy.IsHacking)
            .Select(e => e.Enemy)
            .ToList();

        int hudOffset = activeHackers.Count > 0
            ? activeHackers.Count + 1
            : 0;

        if (activeHackers.Count > 0)
        {
            frame.Append(Esc).Append("0m");
            AppendColor(38, 0xBE3737);

            WritePanelLine(4, "!! ACTIVE HACKS !!");

            for (int i = 0; i < activeHackers.Count; i++)
            {
                Enemy enemy = activeHackers[i];

                int barWidth = 10;

                int filled = enemy.HackDuration > 0
                    ? (int)((double)enemy.HackProgress /
                        enemy.HackDuration * barWidth)
                    : 0;

                filled = Math.Clamp(filled, 0, barWidth);

                string bar =
                    new string('#', filled) +
                    new string('.', barWidth - filled);

                frame.Append(Esc).Append("0m");
                AppendColor(38, GetActiveHackerColor(i));

                WritePanelLine(
                    5 + i,
                    $"NetRunner [{bar}] {enemy.HackProgress}/{enemy.HackDuration}"
                );
            }
        }

        // ─────────────── OBJECTS ───────────────

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0x808080);

        WritePanelLine(4 + hudOffset, player.IsPickingUp
            ? "PICK UP - ENTER TO COLLECT"
            : "OBJECTS - Press P to pickup");

        List<GameObject> displayedObjects = player.IsPickingUp
            ? tile.Objects.Where(obj => obj.CanPickup).ToList()
            : tile.Objects;

        int visibleObjects = 5;
        int selectedIndex = player.SelectedGroundItemIndex;

        for (int i = 0; i < visibleObjects; i++)
        {
            if (i >= displayedObjects.Count)
            {
                WritePanelLine(5 + i + hudOffset, "");
                continue;
            }

            int objectIndex = (selectedIndex + i) % displayedObjects.Count;

            bool selected = player.IsPickingUp && i == 0;

            frame.Append(Esc).Append("0m");

            if (selected)
                AppendColor(38, 0xD6B45C);
            else
                AppendColor(38, 0xA0A0A0);

            string marker = selected ? "> " : "- ";

            GameObject item = displayedObjects[objectIndex];

            string itemName = item.Name;

            if (item.StackCount > 1)
                itemName += $" x{item.StackCount}";

            WritePanelLine(5 + i + hudOffset, marker + itemName);
        }

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0xA0A0A0);

        WritePanelLine(10 + hudOffset,
            displayedObjects.Count > visibleObjects
                ? $"+ {displayedObjects.Count - visibleObjects} other items"
                : "");

        // ─────────────── WEAPON SELECTION / DOOR / AMMO ───────────────

        if (player.IsSelectingWeapon)
        {
            frame.Append(Esc).Append("0m");
            AppendColor(38, 0x808080);

            string selectionType = player.SelectingMeleeWeapon
                ? "MELEE"
                : "RANGED";

            WritePanelLine(12 + hudOffset,
                $"SELECT {selectionType} WEAPON (UP/DOWN, ENTER)");

            int visibleWeapons = 3;

            for (int i = 0; i < visibleWeapons; i++)
            {
                if (i >= player.AvailableWeapons.Count)
                {
                    WritePanelLine(13 + i + hudOffset, "");
                    continue;
                }

                Weapon weapon = player.AvailableWeapons[i];

                bool selected = i == player.SelectedWeaponIndex;

                frame.Append(Esc).Append("0m");

                if (selected)
                    AppendColor(38, 0xD6B45C);
                else
                    AppendColor(38, 0xA0A0A0);

                string marker = selected ? "> " : "- ";

                string weaponInfo = weapon is RangedWeapon ranged
                    ? $" ({ranged.CurrentAmmo}/{ranged.MagazineSize})"
                    : $" ({weapon.MeleeDamage} dmg)";

                WritePanelLine(13 + i + hudOffset,
                    marker + weapon.Name + weaponInfo);
            }

            frame.Append(Esc).Append("0m");
            AppendColor(38, 0xA0A0A0);

            int remainingWeapons =
                player.AvailableWeapons.Count - visibleWeapons;

            WritePanelLine(16 + hudOffset,
                remainingWeapons > 0
                    ? $"+ {remainingWeapons} more weapons"
                    : "ENTER: Select   ESC: Cancel");
        }
        else
        {
            WritePanelLine(14 + hudOffset, "");
            WritePanelLine(16 + hudOffset, "");

            // DOOR INTERACTION

            Door? nearbyDoor = GetNearbyDoor(playerX, playerY);

            if (nearbyDoor != null)
            {
                frame.Append(Esc).Append("0m");
                AppendColor(38, 0xD6B45C);

                WritePanelLine(
                    12 + hudOffset,
                    nearbyDoor.IsOpen
                        ? "D - Close door"
                        : "D - Open door"
                );
            }
            else
            {
                WritePanelLine(12 + hudOffset, "");
            }

            // AMMUNITION

            RangedWeapon? rangedWeapon = player.equipedItems
                .OfType<RangedWeapon>()
                .FirstOrDefault();

            if (rangedWeapon != null)
            {
                frame.Append(Esc).Append("0m");
                AppendColor(38, 0x808080);

                WritePanelLine(12 + hudOffset,
                    rangedWeapon.Name + " Magazine");

                frame.Append(Esc).Append("0m");

                if (rangedWeapon.CurrentAmmo == 0)
                    AppendColor(38, 0xBE3737);
                else
                    AppendColor(38, 0xA0A0A0);

                WritePanelLine(
                    13 + hudOffset,
                    $"{rangedWeapon.CurrentAmmo} / {rangedWeapon.MagazineSize}"
                );
            }
            else
            {
                WritePanelLine(12 + hudOffset, "");
                WritePanelLine(13 + hudOffset, "");
            }
        }

        // ─────────────── LAST MESSAGE ───────────────

        if (lastMessage != null && !player.IsSelectingWeapon)
        {
            frame.Append(Esc).Append("0m");
            AppendColor(38, 0xA0A0A0);

            WritePanelLine(15 + hudOffset, lastMessage);
        }
        else
        {
            WritePanelLine(15 + hudOffset, "");
        }

        // ─────────────── INVENTORY ───────────────

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0x808080);

        WritePanelLine(17 + hudOffset, "INVENTORY");
        WritePanelLine(18 + hudOffset, "UP/DOWN: Cycle   O: Drop");
        WritePanelLine(19 + hudOffset, "E: Equip   U: Unequip");

        int visibleItems = 5;
        int inventoryCount = player.inventory.Count;
        int selectedInventoryIndex = player.SelectedInventoryIndex;
        List<GameObject> equipedItems = player.equipedItems;

        if (inventoryCount > 0)
        {
            for (int i = 0; i < visibleItems; i++)
            {
                if (i >= inventoryCount)
                {
                    WritePanelLine(20 + i + hudOffset, "");
                    continue;
                }

                int itemIndex =
                    (selectedInventoryIndex + i) % inventoryCount;

                GameObject item = player.inventory[itemIndex];

                bool selected = itemIndex == selectedInventoryIndex;
                bool equiped = equipedItems.Contains(item);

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
                    itemName += $" x{item.StackCount}";

                WritePanelLine(20 + i + hudOffset, marker + itemName);
            }
        }
        else
        {
            for (int i = 0; i < visibleItems; i++)
                WritePanelLine(20 + i + hudOffset, "");
        }

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0xA0A0A0);

        WritePanelLine(25 + hudOffset,
            inventoryCount > visibleItems
                ? $"+ {inventoryCount - visibleItems} other items"
                : "");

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

}
