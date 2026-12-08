
using System;

namespace AsciiCyberpunk;

abstract class Enemy : GameObject
{
    public int MaxHealth { get; }
    public int CurrentHealth { get; private set; }
    public int Damage { get; }
    public int DetectionRadius { get; }
    public bool HasDetectedPlayer { get; private set; }
    public int LastKnownPlayerX { get; private set; }
    public int LastKnownPlayerY { get; private set; }

    public bool IsDead => CurrentHealth <= 0;

    protected Enemy(
    string name,
    char glyph,
    Rgb color,
    bool isSolid,
    int maxHealth,
    int damage,
    int detectionRadius)
        : base(name, ObjectCategory.Enemy, glyph, color, isSolid)
    {
        MaxHealth = maxHealth;
        CurrentHealth = maxHealth;
        Damage = damage;
        DetectionRadius = detectionRadius;
    }

    public void TakeDamage(int amount)
    {
        CurrentHealth = Math.Max(0, CurrentHealth - amount);
    }

    public bool CanSeePlayer(Map map, int enemyX, int enemyY, int playerX, int playerY)
    {
        int distance = Math.Max(
            Math.Abs(playerX - enemyX),
            Math.Abs(playerY - enemyY)
        );

        if (distance > DetectionRadius)
            return false;

        return map.HasLineOfSight(enemyX, enemyY, playerX, playerY);
    }

    public void DetectPlayer(int playerX, int playerY)
    {
        HasDetectedPlayer = true;
        RememberPlayerPosition(playerX, playerY);
    }

    public void RememberPlayerPosition(int playerX, int playerY)
    {
        LastKnownPlayerX = playerX;
        LastKnownPlayerY = playerY;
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
        damage: 15,
        detectionRadius: 10)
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
        damage: 20,
        detectionRadius: 7)
    { }
}
