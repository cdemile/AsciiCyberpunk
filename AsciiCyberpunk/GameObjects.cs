using System;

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
            AmmoType.Light => 10,
            AmmoType.Medium => 20,
            AmmoType.Heavy => 40,
            AmmoType.Shells => 30,
            AmmoType.Energy => 25,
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

abstract class Enemy : GameObject
{
    protected Enemy(string name, char glyph, Rgb color, bool isSolid)
        : base(name, ObjectCategory.Enemy, glyph, color, isSolid) { }
}


abstract class Weapon : GameObject
{
    public int MeleeDamage { get; }

    public bool CanMeleeAttack => MeleeDamage > 0;

    public virtual bool CanShoot => false;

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
    public int Range { get; }
    public int ReloadSpeed { get; }
    public int MagazineSize { get; }
    public int CurrentAmmo { get; set; }
    public AmmoType AmmoType { get; }

    public override bool CanShoot => true;

    public int RangedDamage => AmmoType.GetDamage();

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
}

class Malorian : RangedWeapon
{
    public Malorian()
        : base(
            "Malorian Arms Heavy Flechette Pistol",
            ')',
            new Rgb(180, 180, 180),
            10,
            1,
            6,
            AmmoType.Heavy,
            meleeDamage: 3)
    {
    }
}
class NetRunner : Enemy
{
    public NetRunner()
        : base(
            "NetRunner",
            'N',
            new Rgb(245, 75, 40),
            true)
    { }
}

class SecurityGuard : Enemy
{
    public SecurityGuard()
        : base("Security Guard",
            'G',
            new Rgb(255, 0, 0),
             true)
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