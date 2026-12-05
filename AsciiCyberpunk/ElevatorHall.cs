namespace AsciiCyberpunk;

// The elevator hall of the lobby, to stamp onto a generated floor (same legend as Lobby.cs).
// 32 wide, 8 tall: the hall itself (rows 0-4) and a plaza in front of its doors (rows 5-7).
static class ElevatorHall
{
    static readonly string[] Rows =
    {
        "################################",
        "#....#E#...#E#....#E#...#E#....#",
        "#..............................#",
        "#..............................#",
        "######e#####e######e#####e######",
        "#..............................#",
    };

    // Placed at x = 17, y = 0: the same spot as in the lobby, so the elevators pair up exactly
        public static readonly Map.Prefab Block = new(Rows, 24, 0);
}