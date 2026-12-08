
using System;
using System.Collections.Generic;

namespace AsciiCyberpunk;

partial class Game
{
    bool HandlePickupInput(ConsoleKey key, out bool needsRedraw)
    {
        needsRedraw = false;

        // START PICKUP MODE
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
            return true;
        }

        // PICKUP MODE
        if (player.IsPickingUp)
        {
            List<GameObject> items =
                map.GetPickupableObjectsAt(playerX, playerY);

            if (key == ConsoleKey.Escape || key == ConsoleKey.P)
            {
                player.EndPickup();
                AddMessage("Cancelled pickup.");
                needsRedraw = true;
                return true;
            }

            if (key == ConsoleKey.UpArrow)
            {
                player.CycleGroundItems(-1, items.Count);
                needsRedraw = true;
                return true;
            }

            if (key == ConsoleKey.DownArrow)
            {
                player.CycleGroundItems(1, items.Count);
                needsRedraw = true;
                return true;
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
                        Wait(1);
                    }
                }

                player.EndPickup();
                needsRedraw = true;
                return true;
            }

            // Don't let other keys trigger movement while choosing an item.
            return true;
        }

        return false;
    }

    bool HandleInventoryInput(ConsoleKey key, out bool needsRedraw)
    {
        needsRedraw = false;

        // DROP ITEM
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
            return true;
        }

        if (key == ConsoleKey.UpArrow)
        {
            player.CycleInventory(-1);
            needsRedraw = true;
            return true;
        }

        if (key == ConsoleKey.DownArrow)
        {
            player.CycleInventory(1);
            needsRedraw = true;
            return true;
        }

        if (key == ConsoleKey.E)
        {
            needsRedraw = TryEquipItem() || map.WindowResized;
            return true;
        }

        if (key == ConsoleKey.U)
        {
            needsRedraw = TryUnequipItem() || map.WindowResized;
            return true;
        }

        return false;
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
                    Wait(1);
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
            AddMessage("You look at your empty bag and shrug.");
            Wait(1);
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
                Wait(1);
                return true;
            }
        }
        else
        {
            AddMessage("You look at your empty hands and shrug.");
            Wait(1);
            return true;
        }
    }
}
