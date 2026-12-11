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

    readonly Dictionary<Enemy, int> activeHackerColorIndices = new();
    int nextActiveHackerColorIndex = 0;

    int GetActiveHackerColor(Enemy enemy)
    {
        if (!activeHackerColorIndices.TryGetValue(enemy, out int index))
        {
            index = nextActiveHackerColorIndex++;
            activeHackerColorIndices[enemy] = index;
        }

        return ActiveHackerColors[index % ActiveHackerColors.Length];
    }


    void DrawPanel(
        int playerX,
        int playerY,
        Player player,
        IReadOnlyList<GameMessage> messages,
        bool showInventoryPanel,
        int panelHeight)
    {
        if (panelHeight <= 0)
            return;

        // Helper: draw a line using a specific foreground color.
        void ColoredLine(int line, string text, int color)
        {
            if (line < 0 || line >= panelHeight)
                return;

            frame.Append(Esc).Append("0m");
            AppendColor(38, color);
            WritePanelLine(line, text);
        }

        // Clear the panel so old text never remains behind.
        for (int i = 0; i < panelHeight; i++)
            WritePanelLine(i, "");

        // ─────────────── PLAYER STATUS ───────────────

        Tile tile = tiles[playerY, playerX];

        ColoredLine(0, "PLAYER STATUS", 0x808080);
        ColoredLine(1, $"Standing on: {TileNames[tile.Type]}", 0xA0A0A0);

        int healthPercent = (int)(
            (double)player.CurrentHealth / player.MaxHealth * 100);

        int healthColor = healthPercent <= 25 ? 0xBE3737
                        : healthPercent <= 50 ? 0xD6B45C
                        : 0x36B66A;

        ColoredLine(
            2,
            $"HP: {player.CurrentHealth} / {player.MaxHealth}",
            healthColor);

        List<string> effects = new();

        if (player.IsMovementSlowed)
            effects.Add($"Slow ({player.MovementSlowDuration})");

        if (player.IsMeleeWeakened)
            effects.Add($"Weak melee ({player.MeleeWeaknessDuration})");

        if (player.AreWeaponsJammed)
            effects.Add($"Weapon jam ({player.WeaponJamDuration})");

        string effectText = effects.Count > 0
            ? "Effects: " + string.Join(", ", effects)
            : "Effects: None";

        ColoredLine(
            3,
            effectText,
            effects.Count > 0 ? 0xD6B45C : 0x808080);

        string firewallText = player.HasNeuralFirewall
        ? $"Neural Firewall ACTIVE ({player.NeuralFirewallDuration})"
        : !player.CanActivateNeuralFirewall
        ? $"Neural Firewall COOLDOWN ({player.NeuralFirewallCooldown})"
        : "";

        if (firewallText.Length > 0)
            ColoredLine(4, firewallText, 0x4DFFFF);

        // ─────────────── ACTIVE HACKS ───────────────

        List<Enemy> activeHackers = GetEnemies()
            .Where(e => e.Enemy.IsHacking)
            .Select(e => e.Enemy)
            .ToList();

        var nearbyInteractables = tiles[playerY, playerX].Objects
        .Where(obj => obj.CanInteract)
        .ToList();

        int interactableHeight = nearbyInteractables.Count > 0
            ? nearbyInteractables.Count + 1
            : 0;

        int recentSectionHeight = Math.Min(
            panelHeight,
            Math.Min(7, Math.Max(5, panelHeight / 4)));

        int recentStart = panelHeight - recentSectionHeight;

        ColoredLine(
            5,
            activeHackers.Count > 0
                ? $"!! ACTIVE HACKS ({activeHackers.Count}) !!"
                : "ACTIVE HACKS: None",
            activeHackers.Count > 0 ? 0xBE3737 : 0x808080);

        // Leave at least five lines for the context panel.
        int availableHackBars = Math.Max(0, recentStart - 6 - 5 - interactableHeight);

        int visibleHackers = Math.Min(
            activeHackers.Count,
            availableHackBars);

        for (int i = 0; i < visibleHackers; i++)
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

            ColoredLine(
            6 + i,
            $"{enemy.Name} [{bar}] {enemy.HackProgress}/{enemy.HackDuration}",
            GetActiveHackerColor(enemy));
        }

        // ─────────────── NEARBY INTERACTABLES ───────────────

        // ─────────────── NEARBY INTERACTABLES ───────────────

        int interactableStart = 6 + visibleHackers;

        if (nearbyInteractables.Count > 0)
        {
            ColoredLine(
                interactableStart,
                "NEARBY INTERACTABLES",
                0x4D9EFF);

            for (int i = 0; i < nearbyInteractables.Count; i++)
            {
                ColoredLine(
                    interactableStart + 1 + i,
                    $"I - {nearbyInteractables[i].Name}",
                    0xA0A0A0);
            }
        }

        // ─────────────── CONTEXT PANEL ───────────────

        int contextStart = interactableStart + interactableHeight;
        int contextSpace = Math.Max(0, recentStart - contextStart);

        if (contextSpace > 0)
        {
            string contextTitle = player.IsSelectingWeapon
                ? "SELECT WEAPON"
                : showInventoryPanel
                    ? "INVENTORY (TAB: Floor Items)"
                    : "FLOOR ITEMS (TAB: Inventory)";

            ColoredLine(contextStart, contextTitle, 0x808080);

            // Weapon selection takes priority over the context view.
            if (player.IsSelectingWeapon)
            {
                if (contextSpace > 1)
                {
                    ColoredLine(
                        contextStart + 1,
                        "UP/DOWN: Cycle   ENTER: Select",
                        0xA0A0A0);
                }

                int visibleWeapons = Math.Min(
                    player.AvailableWeapons.Count,
                    Math.Max(0, contextSpace - 2));

                for (int i = 0; i < visibleWeapons; i++)
                {
                    Weapon weapon = player.AvailableWeapons[i];

                    bool selected = i == player.SelectedWeaponIndex;

                    string marker = selected ? "> " : "- ";

                    string weaponInfo = weapon is RangedWeapon ranged
                        ? $" ({ranged.CurrentAmmo}/{ranged.MagazineSize})"
                        : $" ({weapon.MeleeDamage} dmg)";

                    ColoredLine(
                        contextStart + 2 + i,
                        marker + weapon.Name + weaponInfo,
                        selected ? 0xD6B45C : 0xA0A0A0);
                }
            }
            else if (showInventoryPanel)
            {
                if (contextSpace > 1)
                {
                    ColoredLine(
                        contextStart + 1,
                        "UP/DOWN: Cycle  O: Drop  E: Equip  U: Unequip  I: Use",
                        0xA0A0A0);
                }

                int visibleItems = Math.Max(0, contextSpace - 2);

                if (player.inventory.Count == 0)
                {
                    if (visibleItems > 0)
                        ColoredLine(contextStart + 2, "Inventory is empty.", 0xA0A0A0);
                }
                else
                {
                    for (int i = 0; i < Math.Min(visibleItems, player.inventory.Count); i++)
                    {
                        int itemIndex =
                            (player.SelectedInventoryIndex + i) %
                            player.inventory.Count;

                        GameObject item = player.inventory[itemIndex];

                        bool selected =
                            itemIndex == player.SelectedInventoryIndex;

                        bool equipped = player.equipedItems.Contains(item);

                        string marker = selected ? "> " : "  ";

                        string itemName = item.Name;

                        if (item.StackCount > 1)
                            itemName += $" x{item.StackCount}";

                        int color = equipped ? 0xBE3737
                                  : selected ? 0xD6B45C
                                  : 0xA0A0A0;

                        ColoredLine(
                            contextStart + 2 + i,
                            marker + itemName,
                            color);
                    }
                }
            }
            else
            {
                if (contextSpace > 1)
                {
                    ColoredLine(
                        contextStart + 1,
                        player.IsPickingUp
                            ? "UP/DOWN: Select   ENTER: Collect   ESC: Cancel"
                            : "P: Pick up items",
                        0xA0A0A0);
                }

                List<GameObject> displayedObjects = tile.Objects.Where(obj => obj.CanPickup).ToList();

                int visibleItems = Math.Max(0, contextSpace - 2);

                if (displayedObjects.Count == 0)
                {
                    if (visibleItems > 0)
                        ColoredLine(contextStart + 2, "Nothing here.", 0xA0A0A0);
                }
                else
                {
                    for (int i = 0; i < Math.Min(visibleItems, displayedObjects.Count); i++)
                    {
                        int objectIndex = player.IsPickingUp
                            ? (player.SelectedGroundItemIndex + i) % displayedObjects.Count
                            : i;

                        GameObject item = displayedObjects[objectIndex];

                        bool selected = player.IsPickingUp && i == 0;

                        string itemName = item.Name;

                        if (item.StackCount > 1)
                            itemName += $" x{item.StackCount}";

                        ColoredLine(
                            contextStart + 2 + i,
                            (selected ? "> " : "- ") + itemName,
                            selected ? 0xD6B45C : 0xA0A0A0);
                    }
                }
            }
        }

        // ─────────────── RECENT MESSAGES ───────────────

        ColoredLine(recentStart, "RECENT MESSAGES", 0x808080);

        int visibleMessages = Math.Min(
            messages.Count,
            Math.Max(0, recentSectionHeight - 1));

        int firstMessage = messages.Count - visibleMessages;

        for (int i = 0; i < visibleMessages; i++)
        {
            GameMessage message = messages[firstMessage + i];

            string text = $"[Turn {message.Turn}] {message.Text}";

            int messageColor = message.Text.Contains(
            "Neural Firewall",
            StringComparison.OrdinalIgnoreCase)
            ? 0x4DFFFF
            : message.IsWarning
            ? 0xE05A45
            : 0xA0A0A0;

            ColoredLine(
                recentStart + 1 + i,
                text,
                messageColor);
        }

        if (visibleMessages == 0 && recentSectionHeight > 1)
            ColoredLine(recentStart + 1, "No messages yet.", 0x808080);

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
