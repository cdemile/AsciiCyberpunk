
using System;

namespace AsciiCyberpunk;

abstract class Enemy : GameObject
{
    public int MaxHealth { get; }
    public int CurrentHealth { get; private set; }
    public int Damage { get; }
    public int AttackRange { get; }
    public EnemyAttackType AttackType { get; }
    public int DetectionRadius { get; }

    public int HackDuration { get; }
    public int HackProgress { get; private set; }
    public bool IsHacking { get; private set; }
    public int HackCooldown { get; }
    public int HackCooldownRemaining { get; private set; }

    public bool HasDetectedPlayer { get; private set; }
    public int LastKnownPlayerX { get; private set; }
    public int LastKnownPlayerY { get; private set; }

    public bool IsDead => CurrentHealth <= 0;

    protected Enemy(string name, char glyph, Rgb color, bool isSolid,
    int maxHealth, int damage, int detectionRadius,
    int attackRange, EnemyAttackType attackType,
    int hackDuration = 0, int hackCooldown = 0)
        : base(name, ObjectCategory.Enemy, glyph, color, isSolid)
    {
        MaxHealth = maxHealth;
        CurrentHealth = maxHealth;
        Damage = damage;
        DetectionRadius = detectionRadius;
        AttackRange = attackRange;
        AttackType = attackType;
        HackDuration = hackDuration;
        HackCooldown = hackCooldown;
    }

    public void TakeDamage(int amount)
    {
        if (amount <= 0 || IsDead)
            return;

        // Getting hit interrupts an active hack.
        if (IsHacking)
        {
            IsHacking = false;
            HackProgress = 0;
            HackCooldownRemaining = HackCooldown;
        }

        CurrentHealth = Math.Max(0, CurrentHealth - amount);
    }

    public void Attack(Player player)
    {
        player.TakeDamage(Damage);
    }

    public bool CanAttack(Map map, int enemyX, int enemyY, int playerX, int playerY)
    {
        int distance = Math.Max(
            Math.Abs(playerX - enemyX),
            Math.Abs(playerY - enemyY));

        if (distance > AttackRange)
            return false;

        return AttackType switch
        {
            EnemyAttackType.Melee => distance <= 1,

            EnemyAttackType.Ranged => map.HasLineOfSight(
                enemyX, enemyY, playerX, playerY),

            EnemyAttackType.Hack => true,

            _ => false
        };
    }

    public void StartHack()
    {
        if (AttackType != EnemyAttackType.Hack ||
            IsHacking || HackCooldownRemaining > 0)
            return;

        IsHacking = true;
        HackProgress = 0;
    }

    public bool AdvanceHack()
    {
        if (!IsHacking)
            return false;

        HackProgress++;

        if (HackProgress >= HackDuration)
        {
            IsHacking = false;
            HackProgress = 0;
            return true;
        }

        return false;
    }

    public void CompleteHack()
    {
        IsHacking = false;
        HackProgress = 0;
        HackCooldownRemaining = HackCooldown;
    }

    public void AdvanceHackCooldown()
    {
        if (HackCooldownRemaining > 0)
            HackCooldownRemaining--;
    }

    public bool CanDetectPlayer(
    Map map,
    int enemyX,
    int enemyY,
    int playerX,
    int playerY)
    {
        int distance = Math.Max(
            Math.Abs(playerX - enemyX),
            Math.Abs(playerY - enemyY));

        if (distance > DetectionRadius)
            return false;

        // NetRunners detect the player through walls.
        if (AttackType == EnemyAttackType.Hack)
            return true;

        return map.HasLineOfSight(
            enemyX, enemyY, playerX, playerY);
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

enum EnemyAttackType
{
    Melee,
    Ranged,
    Hack
}

class NetRunner : Enemy
{
    public NetRunner()
        : base("NetRunner", 'N', new Rgb(245, 75, 40), true,
            maxHealth: 100, damage: 40, detectionRadius: 10,
            attackRange: 5, attackType: EnemyAttackType.Hack,
            hackDuration: 5, hackCooldown: 2)
    { }
}
class SecurityGuard : Enemy
{
    public SecurityGuard()
    : base("Security Guard", 'G', new Rgb(255, 0, 0), true,
    maxHealth: 150,
    damage: 20,
    detectionRadius: 7,
    attackRange: 1,
    attackType: EnemyAttackType.Melee)
    { }
}
