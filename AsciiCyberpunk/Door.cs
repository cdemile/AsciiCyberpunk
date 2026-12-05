
using System.Security.Cryptography.X509Certificates;

namespace AsciiCyberpunk;
public enum KeyTypes
{
    None,
    Elevator,
    ExecutiveOffice,
    Security,
    NetRunnerChamber,
    ServerRoom,
    PackageDeliveryArea,

}

class Door : GameObject
{
    // The doorway's original position
    public int X { get; }
    public int Y { get; }

    // Whether the door is currently open
    public bool IsOpen { get; private set; }
    public KeyTypes keyType {get; private set;}

    // Direction the door swings toward
    public int SwingX { get; private set; }
    public int SwingY { get; private set; }

    public override bool IsSolid => !IsOpen;
    public override bool CanPickup => false;


    public Door(int x, int y, KeyTypes type)
        : base("Door", ObjectCategory.Item, '+', new Rgb(150, 100, 60))
    {
        keyType = type;
        X = x;
        Y = y;
        IsOpen = false;
    }

    public void Open()
    {
        IsOpen = true;
    }

    public void Close()
    {
        IsOpen = false;
        SwingX = 0;
        SwingY = 0;
    }
}
