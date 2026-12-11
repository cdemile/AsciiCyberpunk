using System;
using System.Collections.Generic;

namespace AsciiCyberpunk;

enum ObjectCategory : byte
{
    BasicLoot = 1,
    Ammo = 2,
    Item = 3,
    Key = 4,
    QuestObject = 5,
    Enemy = 6,
}

abstract class GameObject
{
    public string Name { get; }
    public ObjectCategory Category { get; }
    public char Glyph { get; }
    public Rgb Color { get; }
    public virtual bool IsSolid { get; set; }
    public virtual bool CanPickup => true;
    public virtual bool CanInteract => false;
    public virtual string Interact()
    {
        return $"{Name} cannot be interacted with.";
    }

    public int StackCount { get; private set; } = 1;

    public virtual int MaxStackSize => 1;

    public virtual bool CanStackWith(GameObject other)
    {
        return GetType() == other.GetType();
    }

    public int AddToStack(GameObject other)
    {
        if (!CanStackWith(other))
            return 0;

        int spaceAvailable = MaxStackSize - StackCount;
        int amountToAdd = Math.Min(spaceAvailable, other.StackCount);

        StackCount += amountToAdd;
        other.StackCount -= amountToAdd;

        return amountToAdd;
    }

    public int RemoveFromStack(int amount)
    {
        int removed = Math.Min(amount, StackCount);
        StackCount -= removed;
        return removed;
    }
    protected GameObject(
        string name,
        ObjectCategory category,
        char glyph,
        Rgb color,
        bool isSolid = false,
        int stackCount = 1)
    {
        Name = name;
        Category = category;
        Glyph = glyph;
        Color = color;
        IsSolid = isSolid;
        StackCount = stackCount;
    }
}

enum AmmoType : byte
{
    Light = 1,
    Medium = 2,
    Heavy = 3,
    Shells = 4,
    Energy = 5
}

static class AmmoTypeExtensions
{
    public static int GetDamage(this AmmoType ammoType)
    {
        return ammoType switch
        {
            AmmoType.Light => 25,
            AmmoType.Medium => 35,
            AmmoType.Heavy => 50,
            AmmoType.Shells => 70,
            AmmoType.Energy => 35,
            _ => 0
        };
    }
}

class Ammunition : GameObject
{
    public AmmoType AmmoType { get; }

    public override int MaxStackSize => 999;

    public override bool CanStackWith(GameObject other)
    {
        return other is Ammunition ammo &&
               AmmoType == ammo.AmmoType;
    }

    public Ammunition(AmmoType ammoType, int quantity)
        : base(
            ammoType + " Ammunition",
            ObjectCategory.Ammo,
            '"',
            new Rgb(195, 180, 90),
            stackCount: quantity)
    {
        AmmoType = ammoType;
    }
}

abstract class Weapon : GameObject
{
    public int MeleeDamage { get; }

    public virtual bool CanMeleeAttack => MeleeDamage > 0;
    public virtual bool IsPreferredMeleeWeapon => false;
    public virtual bool CanShoot => false;
    public virtual int Range => 0;
    public virtual int RangedDamage => 0;

    // Called when the player attempts a ranged attack.
    // Returns false if the weapon cannot be used.
    public virtual bool TryUseRangedAttack() => false;
    public virtual int TryUseMeleeAttack()
    {
        if (!CanMeleeAttack)
            return 0;

        return MeleeDamage;
    }

    // Called when the player reloads.
    public virtual int Reload(List<GameObject> inventory) => 0;
    public virtual bool NeedsReload => false;

    protected Weapon(
        string name,
        char glyph,
        Rgb color,
        int meleeDamage = 0)
        : base(name, ObjectCategory.Item, glyph, color)
    {
        MeleeDamage = meleeDamage;
    }
}

abstract class RangedWeapon : Weapon
{
    public int ReloadSpeed { get; }
    public int MagazineSize { get; }
    public int CurrentAmmo { get; set; }
    public AmmoType AmmoType { get; }

    public override bool CanShoot => CurrentAmmo > 0;
    public override int Range { get; }
    public override int RangedDamage => AmmoType.GetDamage();

    public override bool NeedsReload => CurrentAmmo < MagazineSize;

    protected RangedWeapon(
        string name,
        char glyph,
        Rgb color,
        int range,
        int reloadSpeed,
        int magazineSize,
        AmmoType ammoType,
        int meleeDamage = 0)
        : base(name, glyph, color, meleeDamage)
    {
        Range = range;
        ReloadSpeed = reloadSpeed;
        MagazineSize = magazineSize;
        AmmoType = ammoType;
        CurrentAmmo = magazineSize;
    }

    public override bool TryUseRangedAttack()
    {
        if (CurrentAmmo <= 0)
            return false;

        CurrentAmmo--;
        return true;
    }

    public override int Reload(List<GameObject> inventory)
    {
        int ammoNeeded = MagazineSize - CurrentAmmo;

        if (ammoNeeded <= 0)
            return 0;

        for (int i = 0; i < inventory.Count; i++)
        {
            if (inventory[i] is Ammunition ammo &&
                ammo.AmmoType == AmmoType)
            {
                int ammoToLoad = Math.Min(ammoNeeded, ammo.StackCount);

                ammo.RemoveFromStack(ammoToLoad);
                CurrentAmmo += ammoToLoad;

                if (ammo.StackCount == 0)
                    inventory.RemoveAt(i);

                return ReloadSpeed;
            }
        }

        return 0;
    }
}

class Malorian : RangedWeapon
{
    public Malorian()
        : base(
            "Malorian Arms Heavy Flechette Pistol",
            ')',
            new Rgb(180, 180, 180),
            12,
            1,
            6,
            AmmoType.Medium,
            meleeDamage: 10)
    {
    }
}

class SpringKnife : Weapon
{
    public override bool IsPreferredMeleeWeapon => true;

    public bool IsThrown { get; private set; }

    public override bool CanShoot => !IsThrown;
    public override bool CanMeleeAttack => !IsThrown;

    public override int Range => 8;
    public override int RangedDamage => 25;

    public override bool NeedsReload => IsThrown;

    public SpringKnife()
        : base(
            "Mystic Technologies Spring Knife",
            ')',
            new Rgb(180, 180, 180),
            meleeDamage: 25)
    {
    }

    public override bool TryUseRangedAttack()
    {
        if (IsThrown)
            return false;

        IsThrown = true;
        return true;
    }

    public override int Reload(List<GameObject> inventory)
    {
        if (!IsThrown)
            return 0;

        IsThrown = false;
        return 1;
    }
}

class Sternmeyer : RangedWeapon
{
    public Sternmeyer()
        : base(
            "Sternmeyer Stakeout 10",
            ')',
            new Rgb(180, 180, 180),
            4,
            2,
            2,
            AmmoType.Shells,
            meleeDamage: 15)
    {
    }
}

class Hurricane : RangedWeapon
{
    public Hurricane()
        : base(
            "Constitution Arms Hurricane",
            ')',
            new Rgb(180, 180, 180),
            8,
            2,
            10,
            AmmoType.Heavy,
            meleeDamage: 0)
    {
    }
}

class Scrap : GameObject
{
    public override int MaxStackSize => 99;

    public Scrap()
        : base(
            "Scrap",
            ObjectCategory.BasicLoot,
            '$',
            new Rgb(105, 170, 105))
    {
    }
}

class Flashlight : GameObject
{
    public Flashlight()
        : base(
            "Flashlight",
            ObjectCategory.Item,
            '!',
            new Rgb(255, 50, 50))
    {
    }
}

class Key : GameObject
{
    public KeyTypes KeyType { get; }

    public override int MaxStackSize => 99;

    public override bool CanStackWith(GameObject other)
    {
        return other is Key key && KeyType == key.KeyType;
    }

    public Key(KeyTypes keyType)
        : base("Key", ObjectCategory.Item, 'k', new Rgb(255, 180, 0))
    {
        KeyType = keyType;
    }
}

class IceShard : GameObject
{
    public IceShard()
        : base(
            "ICE Shard",
            ObjectCategory.Item,
            '*',
            new Rgb(100, 200, 255))
    {
    }
}

class NeuralFirewall : GameObject
{
    public NeuralFirewall()
        : base(
            "Neural Firewall",
            ObjectCategory.Item,
            'F',
            new Rgb(80, 180, 255))
    {
    }
}

class SecurityCamera : GameObject
{
    public int VisionRadius { get; }

    public SecurityCamera(int visionRadius = 8)
        : base(
            "Security Camera",
            ObjectCategory.Item,
            'C',
            new Rgb(80, 200, 255))
    {
        VisionRadius = visionRadius;
    }

    public override bool CanPickup => false;
    public override bool CanInteract => true;

    public bool IsActive { get; private set; } = true;

    public override string Interact()
    {
        IsActive = !IsActive;

        return IsActive
            ? "Security Camera activated."
            : "Security Camera deactivated.";
    }
}