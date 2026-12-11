
using System;

namespace AsciiCyberpunk;

public readonly record struct GameMessage(
    int Turn,
    string Text,
    bool IsWarning
);

partial class Game
{
    Player player = new Player();
    int playerX;
    int playerY;
    int currentTurn = 0;

    const int FloorCount = 3;
    readonly Map?[] floors = new Map?[FloorCount];
    int floor = 0;

    // The floor the player is on
    Map map => floors[floor] ??= BuildFloor(floor);

    static Map BuildFloor(int index) => index switch
    {
        0 => new Map(Lobby.Layout),
        _ => new Map(80, 40, ElevatorHall.Block),
    };

    Random rng = new Random();

    bool showInventoryPanel = false;
    readonly List<GameMessage> messages = new();
    const int MaxMessageHistory = 50;

    public void Run()
    {
        playerX = map.SpawnX;
        playerY = map.SpawnY;

        Console.CursorVisible = false;
        Console.Clear();

        bool needsRedraw = true;

        while (true)
        {
            if (needsRedraw || player.IsDead)
            {
                map.UpdateVision(playerX, playerY);
                map.RefreshCameraVision();
                map.Draw(playerX, playerY, player, currentTurn, messages, showInventoryPanel);

                // Throw away key presses that piled up while drawing.
                while (Console.KeyAvailable)
                    Console.ReadKey(true);

                needsRedraw = false;
            }

            ConsoleKeyInfo info = Console.ReadKey(true);

            if (info.Key == ConsoleKey.Q)
                break;

            // Ignore all input after death.
            if (player.IsDead)
                continue;

            needsRedraw = HandleInput(info);
        }

        Console.CursorVisible = true;
    }

    void Wait(int turns)
    {
        if (turns <= 0 || player.IsDead)
            return;

        for (int i = 0; i < turns; i++)
        {
            if (player.IsDead)
                break;

            currentTurn++;

            player.AdvanceStatusEffects();
            UpdateEnemies();
            map.RefreshCameraVision();
            // Advance NPCs
            // Update environmental effects
        }
    }

    void AddMessage(string message)
    {
        bool isWarning = message.StartsWith(
            "WARNING:",
            StringComparison.OrdinalIgnoreCase);

        messages.Add(new GameMessage(
            currentTurn,
            message,
            isWarning
        ));

        if (messages.Count > MaxMessageHistory)
            messages.RemoveAt(0);
    }
}
