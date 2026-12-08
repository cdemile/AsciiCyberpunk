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

            bool canSeePlayer =
                enemy.CanSeePlayer(map, x, y, playerX, playerY);

            if (canSeePlayer)
            {
                if (!enemy.HasDetectedPlayer)
                    enemy.DetectPlayer(playerX, playerY);
                else
                    enemy.RememberPlayerPosition(playerX, playerY);
            }

            if (!enemy.HasDetectedPlayer)
                continue;

            // Move toward the player's last known position.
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

        // Already adjacent to the target.
        if (Math.Max(
            Math.Abs(startX - targetX),
            Math.Abs(startY - targetY)) <= 1)
            return false;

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
                if (!map.IsWalkable(x, y) ||
                    (x == playerX && y == playerY))
                    continue;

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

        // No available path.
        return false;
    }
}