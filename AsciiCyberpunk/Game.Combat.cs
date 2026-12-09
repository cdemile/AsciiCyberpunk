
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.VisualBasic;

namespace AsciiCyberpunk;

partial class Game
{
    bool HandleCombatInput(ConsoleKey key, out bool needsRedraw)
    {
        needsRedraw = false;

        // WEAPON SELECTION MODE
        if (player.IsSelectingWeapon)
        {
            if (key == ConsoleKey.Escape)
            {
                player.CancelWeaponSelection();
                AddMessage("Cancelled weapon selection.");
            }
            else if (key == ConsoleKey.UpArrow)
            {
                player.CycleWeapons(-1);
            }
            else if (key == ConsoleKey.DownArrow)
            {
                player.CycleWeapons(1);
            }
            else if (key == ConsoleKey.Enter)
            {
                bool melee = player.SelectingMeleeWeapon;

                player.ConfirmWeaponSelection();

                if (melee)
                {
                    player.BeginAttacking();
                    AddMessage("Choose a direction to hit in.");
                }
                else
                {
                    player.BeginFiring();
                    AddMessage("Choose a direction to fire in.");
                }
            }
            else
            {
                return true;
            }

            needsRedraw = true;
            return true;
        }

        // START FIRING
        if (key == ConsoleKey.F && !player.IsFiring)
        {
            if (player.AreWeaponsJammed)
            {
                AddMessage("Your weapon systems are jammed!");
                return true;
            }

            List<Weapon> weapons = GetRangedWeapons();

            if (weapons.Count == 0)
            {
                AddMessage("You're not holding a ranged weapon.");
            }
            else
            {
                StartWeaponUse(weapons, false);
            }

            needsRedraw = true;
            return true;
        }

        // FIRING MODE
        if (player.IsFiring)
        {
            if (key == ConsoleKey.Escape || key == ConsoleKey.F)
            {
                player.EndFiring();
                AddMessage("Cancelled firing.");
                needsRedraw = true;
                return true;
            }

            var (fx, fy) = GetDirection(key);

            if (fx == 0 && fy == 0)
                return true;

            Weapon? weapon = player.ActiveWeapon;

            if (weapon == null)
            {
                player.EndFiring();
                return true;
            }

            // Let the weapon handle its own preparation:
            // firearms consume ammunition, Spring Knives get thrown, etc.
            if (!weapon.TryUseRangedAttack())
            {
                AddMessage("You cannot use that weapon right now.");
                player.EndFiring();
                Wait(1);
                needsRedraw = true;
                return true;
            }

            int currentX = playerX;
            int currentY = playerY;

            bool hitSomething = false;
            bool wentOutOfBounds = false;

            // Trace the attack, up to the weapon's maximum range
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
                List<GameObject> objects =
                    map.GetAllObjectsAt(currentX, currentY);

                GameObject? target = objects.FirstOrDefault(
                    go => go.Category == ObjectCategory.Enemy
                );

                if (target is Enemy enemy)
                {
                    DamageEnemy(enemy, weapon.RangedDamage, currentX, currentY);
                }
                else if (objects.Count == 0)
                {
                    AddMessage("You hit the wall.");
                }
                else
                {
                    AddMessage("Your attack hits an obstacle.");
                }
            }
            else if (wentOutOfBounds)
            {
                AddMessage("Your attack disappears into the distance.");
            }
            else
            {
                AddMessage("Your attack falls short.");
            }

            player.EndFiring();
            Wait(1);

            needsRedraw = true;
            return true;
        }

        // START MELEE
        if (key == ConsoleKey.A && !player.IsAttacking)
        {
            List<Weapon> weapons = GetMeleeWeapons();

            if (weapons.Count == 0)
            {
                AddMessage("You're not holding a weapon capable of melee attacks.");
            }
            else
            {
                StartWeaponUse(weapons, true);
            }

            needsRedraw = true;
            return true;
        }

        // MELEE MODE
        if (player.IsAttacking)
        {
            if (key == ConsoleKey.Escape || key == ConsoleKey.A)
            {
                player.EndAttack();
                AddMessage("Cancelled attack.");
                needsRedraw = true;
                return true;
            }

            var (fx, fy) = GetDirection(key);

            if (fx == 0 && fy == 0)
                return true;

            Weapon? weapon = player.ActiveWeapon;

            if (weapon == null)
            {
                player.EndAttack();
                return true;
            }

            int targetX = playerX + fx;
            int targetY = playerY + fy;

            if (!map.InBounds(targetX, targetY))
            {
                AddMessage("You swing into the air.");
                Wait(1);
            }
            else
            {
                List<GameObject> objects =
                    map.GetAllObjectsAt(targetX, targetY);

                GameObject? target = objects.FirstOrDefault(
                    go => go.Category == ObjectCategory.Enemy
                );

                if (target is Enemy enemy)
                {
                    int damage = weapon.TryUseMeleeAttack();

                    if (player.IsMeleeWeakened)
                        damage = (int)Math.Floor(damage * 0.75);

                    if (damage > 0)
                        DamageEnemy(enemy, damage, targetX, targetY);

                    Wait(1);
                }
                else if (!map.IsWalkable(targetX, targetY))
                {
                    AddMessage("You strike the wall.");
                    Wait(1);
                }
                else
                {
                    AddMessage("You swing at empty space.");
                    Wait(1);
                }
            }

            player.EndAttack();
            needsRedraw = true;
            return true;
        }

        return false;
    }

    List<Weapon> GetRangedWeapons()
    {
        return player.equipedItems
            .OfType<Weapon>()
            .Where(w => w.CanShoot)
            .ToList();
    }

    List<Weapon> GetMeleeWeapons()
    {
        List<Weapon> weapons = player.equipedItems
            .OfType<Weapon>()
            .Where(w => w.CanMeleeAttack)
            .ToList();

        List<Weapon> preferredWeapons = weapons
            .Where(w => w.IsPreferredMeleeWeapon)
            .ToList();

        return preferredWeapons.Count > 0
            ? preferredWeapons
            : weapons;
    }

    void StartWeaponUse(List<Weapon> weapons, bool melee)
    {
        player.BeginWeaponSelection(weapons, melee);

        if (weapons.Count == 1)
        {
            player.ConfirmWeaponSelection();

            if (melee)
            {
                player.BeginAttacking();
                AddMessage("Choose a direction to hit in.");
            }
            else
            {
                player.BeginFiring();
                AddMessage("Choose a direction to fire in.");
            }
        }
        else
        {
            AddMessage("Choose a weapon. Use up/down and Enter.");
        }
    }

    void DamageEnemy(Enemy enemy, int damage, int x, int y)
    {
        enemy.TakeDamage(damage);

        if (enemy.IsDead)
        {
            map.RemoveObjectAt(x, y, enemy);

            var rng = new Random();
            int msg = rng.Next(1, 4);

            switch (msg)
            {
                case 1:
                    AddMessage("You killed the " + enemy.Name + "!");
                    break;

                case 2:
                    AddMessage("The " + enemy.Name + " collapses!");
                    break;

                case 3:
                    AddMessage("The " + enemy.Name + " bleeds out!");
                    break;
            }
        }
        else
        {
            AddMessage($"You hit the {enemy.Name}.");
        }
    }
}
