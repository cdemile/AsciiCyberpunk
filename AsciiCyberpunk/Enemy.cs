
using System;

namespace AsciiCyberpunk;

abstract class Enemy : GameObject
{
    public int MaxHealth { get; }
    public int CurrentHealth { get; private set; }
    public int Damage { get; }

    public bool IsDead => CurrentHealth <= 0;

    protected Enemy(
        string name,
        char glyph,
        Rgb color,
        bool isSolid,
        int maxHealth,
        int damage)
        : base(name, ObjectCategory.Enemy, glyph, color, isSolid)
    {
        MaxHealth = maxHealth;
        CurrentHealth = maxHealth;
        Damage = damage;
    }

    public void TakeDamage(int amount)
    {
        CurrentHealth = Math.Max(0, CurrentHealth - amount);
    }
}

class NetRunner : Enemy
{
    public NetRunner()
        : base(
            "NetRunner",
            'N',
            new Rgb(245, 75, 40),
            true,
            maxHealth: 100,
            damage: 15)
    { }
}

class SecurityGuard : Enemy
{
    public SecurityGuard()
        : base(
            "Security Guard",
            'G',
            new Rgb(255, 0, 0),
            true,
            maxHealth: 150,
            damage: 20)
    { }
}
