using System.Collections.Generic;

namespace AsciiCyberpunk;

class Player
{
    public List<GameObject> inventory = new List<GameObject>();
    public List<GameObject> equipedItems = new List<GameObject>();

    public int SelectedInventoryIndex { get; private set; } = 0;

    public void CycleInventory(int direction)
    {
        if (inventory.Count == 0)
            return;

        SelectedInventoryIndex += direction;

        // Wrap around when reaching either end
        if (SelectedInventoryIndex < 0)
            SelectedInventoryIndex = inventory.Count - 1;

        if (SelectedInventoryIndex >= inventory.Count)
            SelectedInventoryIndex = 0;
    }

    public bool EquipItem()
    {
        int itemIndex = equipedItems.IndexOf(inventory[SelectedInventoryIndex]);
        if (itemIndex == -1)
        {
            equipedItems.Add(inventory[SelectedInventoryIndex]);
            return true;
        }
        else { return false; }
    }

    public void UnequipItem()
    {
        int itemIndex = equipedItems.IndexOf(inventory[SelectedInventoryIndex]);
        if (itemIndex != -1)
        {
            equipedItems.RemoveAt(itemIndex);
        }
    }

    public bool IsPickingUp { get; private set; } = false;
    public bool IsFiring { get; private set; } = false;
    public bool IsAttacking { get; private set; } = false;

    public int SelectedGroundItemIndex { get; private set; } = 0;

    public void BeginPickup()
    {
        IsPickingUp = true;
        SelectedGroundItemIndex = 0;
    }

    public void BeginFiring()
    {
        IsFiring = true;

    }
    public void BeginAttacking()
    {
        IsAttacking = true;

    }

    public void CycleGroundItems(int direction, int itemCount)
    {
        if (!IsPickingUp || itemCount == 0)
            return;

        SelectedGroundItemIndex += direction;

        if (SelectedGroundItemIndex < 0)
            SelectedGroundItemIndex = itemCount - 1;

        if (SelectedGroundItemIndex >= itemCount)
            SelectedGroundItemIndex = 0;
    }

    public void EndPickup()
    {
        IsPickingUp = false;
        SelectedGroundItemIndex = 0;
    }

    public void EndFiring()
    {
        IsFiring = false;
    }
    public void EndAttack()
    {
        IsAttacking = false;
    }

    public void AddToInventory(GameObject item)
    {
        foreach (GameObject existingItem in inventory)
        {
            if (existingItem.StackCount >= existingItem.MaxStackSize)
                continue;

            existingItem.AddToStack(item);

            if (item.StackCount == 0)
                return;
        }

        // If the item could not fit entirely into an existing stack,
        // keep the remaining quantity in a new inventory slot.
        inventory.Add(item);
    }

    public GameObject? DropSelectedItem()
    {
        if (inventory.Count == 0)
            return null;

        GameObject item = inventory[SelectedInventoryIndex];

        int itemIndex = equipedItems.IndexOf(inventory[SelectedInventoryIndex]);
        if (itemIndex != -1)
        {
            equipedItems.RemoveAt(itemIndex);
        }

        inventory.RemoveAt(SelectedInventoryIndex);


        // Keep the selected index within the inventory bounds.
        if (SelectedInventoryIndex >= inventory.Count)
        {
            SelectedInventoryIndex = Math.Max(0, inventory.Count - 1);
        }

        return item;
    }
}
