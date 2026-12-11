using System.Collections.Generic;

namespace AsciiCyberpunk;

partial class Game
{
    void UpdateEnemies()
    {
        var enemies = map.GetEnemies();

        foreach (var (enemy, x, y) in enemies)
        {
            if (enemy.IsDead)
                continue;

            bool canDetectPlayer =
                enemy.CanDetectPlayer(map, x, y, playerX, playerY);

            if (canDetectPlayer)
            {
                if (!enemy.HasDetectedPlayer)
                    enemy.DetectPlayer(playerX, playerY);
                else
                    enemy.RememberPlayerPosition(playerX, playerY);
            }

            if (!enemy.HasDetectedPlayer)
                continue;

            // ─────────────── HACKING ───────────────
            if (enemy.AttackType == EnemyAttackType.Hack)
            {
                if (enemy.IsHacking)
                {
                    // NEURAL FIREWALL RESISTANCE
                    if (player.HasNeuralFirewall &&
                        Random.Shared.Next(100) < 25)
                    {
                        enemy.ResetHackProgress();

                        AddMessage(
                            $"Neural Firewall disrupted {enemy.Name}'s hack.");

                        continue;
                    }

                    if (enemy.AdvanceHack())
                    {
                        enemy.CompleteHack();

                        switch (enemy.CurrentHackEffect)
                        {
                            case HackEffect.Damage:
                                enemy.Attack(player);
                                AddMessage(
                                    $"{enemy.Name} completes its hack.");
                                break;

                            case HackEffect.SlowMovement:
                                player.ApplyMovementSlow(8);
                                AddMessage(
                                    $"{enemy.Name} disrupts your motor functions.");
                                break;

                            case HackEffect.WeakenMelee:
                                player.ApplyMeleeWeakness(8);
                                AddMessage(
                                    $"{enemy.Name} weakens your melee systems.");
                                break;

                            case HackEffect.JamWeapons:
                                player.ApplyWeaponJam(8);
                                AddMessage(
                                    $"{enemy.Name} jams your weapon systems.");
                                break;
                        }

                        if (player.IsDead)
                        {
                            AddMessage("YOU DIED - Press Q to quit");
                            break;
                        }
                    }

                    continue;
                }

                if (enemy.HackCooldownRemaining > 0)
                {
                    enemy.AdvanceHackCooldown();
                    continue;
                }

                if (canDetectPlayer &&
                    enemy.CanAttack(map, x, y, playerX, playerY))
                {
                    enemy.StartHack();

                    string warning = enemy.CurrentHackEffect switch
                    {
                        HackEffect.Damage =>
                            $"{enemy.Name} is targeting your neural functions.",

                        HackEffect.SlowMovement =>
                            $"{enemy.Name} is targeting your motor functions.",

                        HackEffect.WeakenMelee =>
                            $"{enemy.Name} is targeting your melee systems.",

                        HackEffect.JamWeapons =>
                            $"{enemy.Name} is targeting your weapon systems.",

                        HackEffect.ReduceVision =>
                            $"{enemy.Name} is targeting your visual sensors.",

                        HackEffect.SensorDisruption =>
                            $"{enemy.Name} is disrupting your sensors.",

                        _ => $"{enemy.Name} has started hacking you."
                    };

                    AddMessage($"WARNING: {warning}");
                }

                continue;
            }

            // Check whether the enemy can attack the player.
            if (canDetectPlayer)
            {
                if (enemy.CanAttack(map, x, y, playerX, playerY))
                {
                    enemy.Attack(player);

                    if (player.IsDead)
                    {
                        AddMessage("YOU DIED - Press Q to quit");
                        break;
                    }

                    AddMessage($"{enemy.Name} attacks you.");
                    continue;
                }
            }

            // Otherwise, move toward the player's last known position.
            if (TryGetNextStep(
                x,
                y,
                enemy.LastKnownPlayerX,
                enemy.LastKnownPlayerY,
                out int nextX,
                out int nextY))
            {
                map.RemoveObjectAt(x, y, enemy);
                map.AddObjectAt(nextX, nextY, enemy);
            }
        }
    }

    bool TryGetNextStep(
    int startX,
    int startY,
    int targetX,
    int targetY,
    out int nextX,
    out int nextY)
    {
        nextX = startX;
        nextY = startY;

        Queue<(int X, int Y)> queue = new();

        bool[,] visited = new bool[map.Height, map.Width];

        int[,] firstStepX = new int[map.Height, map.Width];
        int[,] firstStepY = new int[map.Height, map.Width];

        queue.Enqueue((startX, startY));
        visited[startY, startX] = true;

        // Eight possible movement directions.
        int[] dx = { -1, 0, 1, -1, 1, -1, 0, 1 };
        int[] dy = { -1, -1, -1, 0, 0, 1, 1, 1 };

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            for (int i = 0; i < 8; i++)
            {
                int x = current.X + dx[i];
                int y = current.Y + dy[i];

                if (!map.InBounds(x, y))
                    continue;

                if (visited[y, x])
                    continue;

                // Enemies cannot walk through solid objects
                // or occupy the player's current position.
                if (!map.IsWalkable(x, y))
                {
                    continue;
                }

                if (x == playerX && y == playerY)
                {
                    continue;
                }

                visited[y, x] = true;

                // Remember the first tile in this route.
                if (current.X == startX && current.Y == startY)
                {
                    firstStepX[y, x] = x;
                    firstStepY[y, x] = y;
                }
                else
                {
                    firstStepX[y, x] = firstStepX[current.Y, current.X];
                    firstStepY[y, x] = firstStepY[current.Y, current.X];
                }

                // Stop once we reach a tile adjacent to the target.
                int distance = Math.Max(
                    Math.Abs(x - targetX),
                    Math.Abs(y - targetY));

                if (distance <= 1)
                {
                    nextX = firstStepX[y, x];
                    nextY = firstStepY[y, x];
                    return true;
                }

                queue.Enqueue((x, y));
            }
        }

        return false;
    }
}