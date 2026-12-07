using System;

namespace AsciiCyberpunk;

// ───────────────────────── Game ─────────────────────────
class Game
{
    Player player = new Player();
    int playerX;
    int playerY;
    const int FloorCount = 3;
    readonly Map?[] floors = new Map?[FloorCount];   // created the first time each floor is visited
    int floor = 0;                                   // 0 = lobby

    // The floor the player is on
    Map map => floors[floor] ??= BuildFloor(floor);

    static Map BuildFloor(int index) => index switch
    {
        0 => new Map(Lobby.Layout),
        _ => new Map(80, 40, ElevatorHall.Block),
    };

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
                map.UpdateVision(playerX, playerY);
                map.Draw(playerX, playerY, player);

                // Throw away key presses that piled up while we were drawing
                while (Console.KeyAvailable) Console.ReadKey(true);
                needsRedraw = false;
            }

            ConsoleKeyInfo info = Console.ReadKey(true);
            ConsoleKey key = info.Key;
            if (key == ConsoleKey.Q) break;

            // ─────────────── PICKUP MODE ───────────────

            if (key == ConsoleKey.P && !player.IsPickingUp)
            {
                List<GameObject> items =
                    map.GetPickupableObjectsAt(playerX, playerY);

                if (items.Count > 0)
                {
                    player.BeginPickup();
                    AddMessage("Choose an item to pick up.");
                }
                else
                {
                    AddMessage("There is nothing to pick up.");
                }

                needsRedraw = true;
                continue;
            }

            if (player.IsPickingUp)
            {
                List<GameObject> items =
                    map.GetPickupableObjectsAt(playerX, playerY);

                if (key == ConsoleKey.Escape || key == ConsoleKey.P)
                {
                    player.EndPickup();
                    AddMessage("Cancelled pickup.");
                    needsRedraw = true;
                    continue;
                }

                if (key == ConsoleKey.UpArrow)
                {
                    player.CycleGroundItems(-1, items.Count);
                    needsRedraw = true;
                    continue;
                }

                if (key == ConsoleKey.DownArrow)
                {
                    player.CycleGroundItems(1, items.Count);
                    needsRedraw = true;
                    continue;
                }

                if (key == ConsoleKey.Enter)
                {
                    if (items.Count > 0)
                    {
                        GameObject selected =
                            items[player.SelectedGroundItemIndex];

                        if (map.RemoveObjectAt(playerX, playerY, selected))
                        {
                            player.AddToInventory(selected);
                            AddMessage($"You picked up {selected.Name}.");
                        }
                    }

                    player.EndPickup();
                    needsRedraw = true;
                    continue;
                }

                // Don't let other keys trigger movement while choosing an item.
                continue;
            }

            // ─────────────── FIRE ───────────────
            if (key == ConsoleKey.F && !player.IsFiring)
            {
                RangedWeapon? weapon = player.equipedItems
                    .OfType<RangedWeapon>()
                    .FirstOrDefault(w => w.CanShoot);

                if (weapon != null)
                {
                    if (weapon.CurrentAmmo > 0)
                    {
                        player.BeginFiring();
                        AddMessage("Choose a direction to fire in.");
                    }
                    else
                    {
                        AddMessage("You hear a click.");
                    }
                }
                else
                {
                    AddMessage("You're not holding a ranged weapon.");
                }

                needsRedraw = true;
                continue;
            }

            if (player.IsFiring)
            {
                if (key == ConsoleKey.Escape || key == ConsoleKey.F)
                {
                    player.EndFiring();
                    AddMessage("Cancelled firing.");
                    needsRedraw = true;
                    continue;
                }

                var (fx, fy) = GetDirection(key);

                if (fx == 0 && fy == 0)
                    continue;

                RangedWeapon? weapon = player.equipedItems
    .OfType<RangedWeapon>()
    .FirstOrDefault(w => w.CanShoot);

                if (weapon == null)
                {
                    player.EndFiring();
                    continue;
                }

                // Check ammunition
                if (weapon.CurrentAmmo <= 0)
                {
                    AddMessage("Click! Your weapon is empty.");
                    player.EndFiring();
                    needsRedraw = true;
                    continue;
                }

                // Consume one round
                weapon.CurrentAmmo--;

                int currentX = playerX;
                int currentY = playerY;

                bool hitSomething = false;
                bool wentOutOfBounds = false;

                // Trace the shot, up to the weapon's maximum range
                for (int i = 0; i < weapon.Range; i++)
                {
                    currentX += fx;
                    currentY += fy;

                    if (!map.InBounds(currentX, currentY))
                    {
                        wentOutOfBounds = true;
                        break;
                    }

                    if (!map.IsWalkable(currentX, currentY))
                    {
                        hitSomething = true;
                        break;
                    }
                }

                if (hitSomething)
                {
                    List<GameObject> objects = map.GetAllObjectsAt(currentX, currentY);

                    GameObject? target = objects.FirstOrDefault(
                        go => go.Category == ObjectCategory.Enemy
                    );

                    if (target != null)
                    {
                        AddMessage("You hit the " + target.Name + ".");

                        // Later: apply weapon.RangedDamage to the enemy.
                    }
                    else if (objects.Count == 0)
                    {
                        AddMessage("You hit the wall.");
                    }
                    else
                    {
                        AddMessage("Your shot hits an obstacle.");
                    }
                }
                else if (wentOutOfBounds)
                {
                    AddMessage("Your shot disappears into the distance.");
                }
                else
                {
                    AddMessage("Your shot falls short.");
                }

                player.EndFiring();
                needsRedraw = true;
                continue;
            }

            // ─────────────── MELEE ───────────────
            if (key == ConsoleKey.A && !player.IsAttacking)
            {
                Weapon? weapon = player.equipedItems
                    .OfType<Weapon>()
                    .FirstOrDefault(w => w.CanMeleeAttack);

                if (weapon != null)
                {
                    player.BeginAttacking();
                    AddMessage("Choose a direction to hit in.");
                }
                else
                {
                    AddMessage("You're not holding a weapon capable of melee attacks.");
                }

                needsRedraw = true;
                continue;
            }

            if (player.IsAttacking)
            {
                if (key == ConsoleKey.Escape || key == ConsoleKey.A)
                {
                    player.EndAttack();
                    AddMessage("Cancelled attack.");
                    needsRedraw = true;
                    continue;
                }

                var (fx, fy) = GetDirection(key);

                if (fx == 0 && fy == 0)
                    continue;

                Weapon? weapon = player.equipedItems
                    .OfType<Weapon>()
                    .FirstOrDefault(w => w.CanMeleeAttack);

                if (weapon == null)
                {
                    player.EndAttack();
                    continue;
                }

                int targetX = playerX + fx;
                int targetY = playerY + fy;

                if (!map.InBounds(targetX, targetY))
                {
                    AddMessage("You swing into the air.");
                }
                else
                {
                    List<GameObject> objects = map.GetAllObjectsAt(targetX, targetY);

                    GameObject? target = objects.FirstOrDefault(
                        go => go.Category == ObjectCategory.Enemy
                    );

                    if (target != null)
                    {
                        AddMessage("You hit the " + target.Name + ".");

                        // Later: apply weapon.MeleeDamage to the enemy.
                    }
                    else if (!map.IsWalkable(targetX, targetY))
                    {
                        AddMessage("You strike the wall.");
                    }
                    else
                    {
                        AddMessage("You swing at empty space.");
                    }
                }

                player.EndAttack();
                needsRedraw = true;
                continue;
            }

            // ─────────────── DROP ITEM ───────────────
            if (key == ConsoleKey.O)
            {
                GameObject? droppedItem = player.DropSelectedItem();

                if (droppedItem != null)
                {
                    map.AddObjectAt(playerX, playerY, droppedItem);
                    AddMessage($"You dropped {droppedItem.Name}.");
                }
                else
                {
                    AddMessage("You find nothing but dust in your pockets.");
                }

                needsRedraw = true;
                continue;
            }

            if (key == ConsoleKey.UpArrow)
            {
                player.CycleInventory(-1);
                needsRedraw = true;
                continue;
            }

            if (key == ConsoleKey.DownArrow)
            {
                player.CycleInventory(1);
                needsRedraw = true;
                continue;
            }

            if (key == ConsoleKey.E)
            {
                needsRedraw = TryEquipItem() || map.WindowResized;
                continue;
            }
            if (key == ConsoleKey.U)
            {
                needsRedraw = TryUnequipItem() || map.WindowResized;
                continue;
            }

            // Interact with nearby objects
            if (key == ConsoleKey.D)
            {
                needsRedraw = TryInteractDoor() || map.WindowResized;
                continue;
            }

            if (info.KeyChar == 'w' || info.KeyChar == 's')
            {
                needsRedraw = TryChangeFloor(info.KeyChar == 'w' ? 1 : -1) || map.WindowResized;
                continue;
            }

            // Chaque touche donne un déplacement (dx, dy)
            var (dx, dy) = GetDirection(key);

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

    bool TryEquipItem()
    {
        if (player.inventory.Count > 0)
        {
            if (player.inventory[player.SelectedInventoryIndex].Category != ObjectCategory.Item)
            {
                AddMessage("What do you think you're gonna do with this ?");
                return true;
            }
            else if (player.equipedItems.Count == 2)
            {
                AddMessage("Your hands are full.");
                return true;
            }
            else
            {
                if (player.EquipItem())
                {
                    AddMessage("You Equiped : " + player.inventory[player.SelectedInventoryIndex].Name + ".");
                    return true;
                }
                else
                {
                    AddMessage("You already have " + player.inventory[player.SelectedInventoryIndex].Name + " equipped.");
                    return true;
                }
            }
        }
        else
        {
            AddMessage("You look at your empty hands and shrug.");
            return true;
        }
    }

    bool TryUnequipItem()
    {
        if (player.inventory.Count > 0)
        {
            if (player.equipedItems.IndexOf(player.inventory[player.SelectedInventoryIndex]) == -1)
            {
                AddMessage("That's already in your bag.");
                return true;
            }
            else
            {
                AddMessage("You stored : " + player.inventory[player.SelectedInventoryIndex].Name + ".");
                player.UnequipItem();
                return true;
            }
        }
        else
        {
            AddMessage("You look at your empty hands and shrug.");
            return true;
        }
    }

    // Elevators and vents lead to the next floor. direction: +1 = up, -1 = down.
    // Returns true if the player changed floor.
    bool TryChangeFloor(int direction)
    {
        TileType here = map.TileAt(playerX, playerY);
        if (here != TileType.Elevator && here != TileType.Vent) return false;

        int target = floor + direction;
        if (target < 0 || target >= FloorCount) return false;

        // Later, conditions can go here: a keycard for elevators, a tool for vents...

        floor = target;   // "map" now means the new floor

        // Arrive on the same kind of tile as the one we took, or at the floor's start if it has none
        var arrival = map.FindTile(here, playerX, playerY) ?? (map.SpawnX, map.SpawnY);
        playerX = arrival.X;
        playerY = arrival.Y;

        Console.Clear();
        map.Invalidate();   // this map may remember an older screen: redraw everything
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

        // ─────────────── CLOSE DOOR ───────────────

        if (door.IsOpen)
        {
            // Make sure the original doorway is available
            if (map.IsDoorwayOccupied(door.X, door.Y))
            {
                AddMessage("Something seems to be blocking the door.");
                return true;
            }

            map.MoveDoor(door, door.X, door.Y);
            door.Close();
            AddMessage("You close the door.");
            return true;
        }

        // ─────────────── OPEN DOOR ───────────────

        // Direction from the door toward the player
        int dx = Math.Sign(playerX - door.X);
        int dy = Math.Sign(playerY - door.Y);

        // Direction away from the player
        int awayX = -dx;
        int awayY = -dy;

        // Rotate 90 degrees clockwise
        int rightX = -awayY;
        int rightY = awayX;

        // Calculate diagonal destination
        int targetX = door.X + awayX + rightX;
        int targetY = door.Y + awayY + rightY;

        // Make sure the destination is available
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
            // Move the door and update its state
            map.MoveDoor(door, targetX, targetY);
            door.Open();
            AddMessage("You open the door.");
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
                return true;
            }
            else if (go is Key k && k.KeyType != door.keyType)
            {
                hasDifferentKey = true;
            }
        }

        // No matching key found
        AddMessage(hasDifferentKey
    ? "The reader doesn't recognize this keycard."
    : "You don't have a keycard in your hand.");
        return true;
    }

    void AddMessage(string message)
    {
        map.lastMessage = message;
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