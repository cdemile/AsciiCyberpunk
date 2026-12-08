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

        int visibleObjects = 5;
        int selectedIndex = player.SelectedGroundItemIndex;

        for (int i = 0; i < visibleObjects; i++)
        {
            if (i >= displayedObjects.Count)
            {
                WritePanelLine(5 + i, "");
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

            WritePanelLine(5 + i, marker + itemName);
        }

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0xA0A0A0);

        WritePanelLine(10, displayedObjects.Count > visibleObjects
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

            WritePanelLine(12, $"SELECT {selectionType} WEAPON (UP/DOWN, ENTER)");

            int visibleWeapons = 3;

            for (int i = 0; i < visibleWeapons; i++)
            {
                if (i >= player.AvailableWeapons.Count)
                {
                    WritePanelLine(13 + i, "");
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

                WritePanelLine(13 + i, marker + weapon.Name + weaponInfo);
            }

            frame.Append(Esc).Append("0m");
            AppendColor(38, 0xA0A0A0);

            int remainingWeapons = player.AvailableWeapons.Count - visibleWeapons;

            WritePanelLine(16, remainingWeapons > 0
                ? $"+ {remainingWeapons} more weapons"
                : "ENTER: Select   ESC: Cancel");
        }
        else
        {

            WritePanelLine(14, "");
            WritePanelLine(16, "");
            // DOOR INTERACTION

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

            // AMMUNITION

            RangedWeapon? rangedWeapon = player.equipedItems
                .OfType<RangedWeapon>()
                .FirstOrDefault();

            if (rangedWeapon != null)
            {
                frame.Append(Esc).Append("0m");
                AppendColor(38, 0x808080);

                WritePanelLine(12, rangedWeapon.Name + " Magazine");

                frame.Append(Esc).Append("0m");

                if (rangedWeapon.CurrentAmmo == 0)
                    AppendColor(38, 0xBE3737);
                else
                    AppendColor(38, 0xA0A0A0);

                WritePanelLine(
                    13,
                    $"{rangedWeapon.CurrentAmmo} / {rangedWeapon.MagazineSize}"
                );
            }
            else
            {
                WritePanelLine(12, "");
                WritePanelLine(13, "");
            }
        }

        // ─────────────── LAST MESSAGE ───────────────

        if (lastMessage != null && !player.IsSelectingWeapon)
        {
            frame.Append(Esc).Append("0m");
            AppendColor(38, 0xA0A0A0);

            WritePanelLine(15, lastMessage);
        }
        else
        {
            WritePanelLine(15, "");
        }

        // ─────────────── INVENTORY ───────────────

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0x808080);
        WritePanelLine(17, "INVENTORY");
        WritePanelLine(18, "UP/DOWN: Cycle   O: Drop");
        WritePanelLine(19, "E: Equip   U: Unequip");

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
                    WritePanelLine(20 + i, "");
                    continue;
                }

                int itemIndex = (selectedInventoryIndex + i) % inventoryCount;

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

                WritePanelLine(20 + i, marker + itemName);
            }
        }
        else
        {
            for (int i = 0; i < visibleItems; i++)
                WritePanelLine(20 + i, "");
        }

        frame.Append(Esc).Append("0m");
        AppendColor(38, 0xA0A0A0);

        WritePanelLine(25, inventoryCount > visibleItems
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
