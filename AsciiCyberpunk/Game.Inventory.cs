
using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace AsciiCyberpunk;

partial class Game
{
    bool HandlePickupInput(ConsoleKey key, out bool needsRedraw)
    {
        needsRedraw = false;

        // TOGGLE CONTEXT PANEL
        if (key == ConsoleKey.Tab)
        {
            showInventoryPanel = !showInventoryPanel;
            needsRedraw = true;
            return true;
        }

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

        if (key == ConsoleKey.I)
        {
            List<GameObject> interactables =
                map.GetInteractableObjectsAt(playerX, playerY);

            if (interactables.Count > 0)
                needsRedraw = TryInteractWithObject(interactables[0]);
            else
                needsRedraw = TryUseSelectedItem();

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
                    AddMessage("You're already holding  " + player.inventory[player.SelectedInventoryIndex].Name + ".");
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

    bool TryUseSelectedItem()
    {
        if (player.inventory.Count == 0)
        {
            AddMessage("Your inventory is empty.");
            return true;
        }

        int index = player.SelectedInventoryIndex;
        GameObject item = player.inventory[index];

        // NEURAL FIREWALL
        if (item is NeuralFirewall)
        {
            if (player.HasNeuralFirewall)
            {
                AddMessage("Neural Firewall is already active.");
                return true;
            }

            if (!player.CanActivateNeuralFirewall)
            {
                AddMessage(
                    $"Neural Firewall recharging.");
                return true;
            }

            Wait(1);

            player.ApplyNeuralFirewall(10);

            AddMessage("Neural Firewall online.");
            return true;
        }

        // ICE BREAKER
        if (item is not IceShard)
        {
            AddMessage("You cannot use that item.");
            return true;
        }

        int interruptedHacks = 0;

        foreach (var (enemy, x, y) in map.GetEnemies())
        {
            if (!enemy.IsHacking)
                continue;

            enemy.InterruptHack();
            interruptedHacks++;
        }

        if (interruptedHacks == 0)
        {
            AddMessage("There are no active hacks to interrupt.");
            return true;
        }

        if (item.StackCount > 1)
            item.RemoveFromStack(1);
        else
            player.inventory.RemoveAt(index);

        Wait(1);

        AddMessage($"ICE shard activated! {interruptedHacks} hack(s) interrupted.");
        return true;
    }

    bool TryInteractWithObject(GameObject obj)
    {
        string message = obj.Interact();

        AddMessage(message);
        Wait(1);

        return true;
    }
}
