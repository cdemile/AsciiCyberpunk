using System.Collections.Generic;

namespace AsciiCyberpunk;

class Player
{
    // Inventory
    public List<GameObject> inventory = new List<GameObject>();
    public List<GameObject> equipedItems = new List<GameObject>();
    public int SelectedInventoryIndex { get; private set; } = 0;

    // Weapon selection
    private List<Weapon> availableWeapons = new List<Weapon>();
    public int SelectedWeaponIndex { get; private set; } = 0;
    public bool IsSelectingWeapon { get; private set; } = false;
    public Weapon? SelectedWeapon =>
        availableWeapons.Count > 0
            ? availableWeapons[SelectedWeaponIndex]
            : null;
    public IReadOnlyList<Weapon> AvailableWeapons => availableWeapons;
    public Weapon? ActiveWeapon { get; private set; }
    public bool SelectingMeleeWeapon { get; private set; }

    // Hacking
    public int MovementSlowDuration { get; private set; }
    public bool IsMovementSlowed => MovementSlowDuration > 0;
    public int MeleeWeaknessDuration { get; private set; }
    public bool IsMeleeWeakened => MeleeWeaknessDuration > 0;
    public int WeaponJamDuration { get; private set; }
    public bool AreWeaponsJammed => WeaponJamDuration > 0;
    public int NeuralFirewallDuration { get; private set; }
    public bool HasNeuralFirewall => NeuralFirewallDuration > 0;
    public int NeuralFirewallCooldown { get; private set; }
    public bool CanActivateNeuralFirewall => NeuralFirewallCooldown <= 0;

    // Health
    public int MaxHealth { get; } = 100;
    public int CurrentHealth { get; private set; } = 100;
    public bool IsDead => CurrentHealth <= 0;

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

    public void BeginWeaponSelection(List<Weapon> weapons, bool melee)
    {
        availableWeapons = weapons;
        SelectedWeaponIndex = 0;
        SelectingMeleeWeapon = melee;
        IsSelectingWeapon = true;
    }

    public void ConfirmWeaponSelection()
    {
        ActiveWeapon = SelectedWeapon;
        EndWeaponSelection();
    }

    public void CancelWeaponSelection()
    {
        ActiveWeapon = null;
        EndWeaponSelection();
    }

    public void CycleWeapons(int direction)
    {
        if (!IsSelectingWeapon || availableWeapons.Count <= 1)
            return;

        SelectedWeaponIndex += direction;

        if (SelectedWeaponIndex < 0)
            SelectedWeaponIndex = availableWeapons.Count - 1;

        if (SelectedWeaponIndex >= availableWeapons.Count)
            SelectedWeaponIndex = 0;
    }

    public void EndWeaponSelection()
    {
        IsSelectingWeapon = false;
        availableWeapons.Clear();
        SelectedWeaponIndex = 0;
    }

    public int ReloadWeapon()
    {
        Weapon? weapon = equipedItems
            .OfType<Weapon>()
            .FirstOrDefault(w => w.NeedsReload);

        if (weapon == null)
            return 0;

        return weapon.Reload(inventory);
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
        ActiveWeapon = null;
    }

    public void EndAttack()
    {
        IsAttacking = false;
        ActiveWeapon = null;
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

    public void TakeDamage(int amount)
    {
        if (amount <= 0 || IsDead)
            return;

        CurrentHealth = Math.Max(0, CurrentHealth - amount);
    }

    public void ApplyMovementSlow(int duration)
    {
        MovementSlowDuration = Math.Max(MovementSlowDuration, duration);
    }
    public void ApplyMeleeWeakness(int duration)
    {
        MeleeWeaknessDuration = Math.Max(MeleeWeaknessDuration, duration);
    }
    public void ApplyWeaponJam(int duration)
    {
        WeaponJamDuration = Math.Max(WeaponJamDuration, duration);
    }

    public void ApplyNeuralFirewall(int duration)
    {
        NeuralFirewallDuration = Math.Max(NeuralFirewallDuration, duration);
    }

    public void StartNeuralFirewallCooldown(int duration)
    {
        NeuralFirewallCooldown = duration;
    }

    public void AdvanceStatusEffects()
    {
        if (MovementSlowDuration > 0)
            MovementSlowDuration--;

        if (MeleeWeaknessDuration > 0)
            MeleeWeaknessDuration--;

        if (WeaponJamDuration > 0)
            WeaponJamDuration--;

        if (NeuralFirewallDuration > 0)
        {
            NeuralFirewallDuration--;

            if (NeuralFirewallDuration == 0)
                StartNeuralFirewallCooldown(15);
        }
        else if (NeuralFirewallCooldown > 0)
        {
            NeuralFirewallCooldown--;
        }
    }
}
