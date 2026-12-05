using System;

namespace AsciiCyberpunk;

enum ObjectCategory : byte
{
    BasicLoot = 1,
    Item = 2,
    QuestObject = 3
}

abstract class GameObject
{
    public string Name { get; }
    public ObjectCategory Category { get; }

    public char Glyph { get; }
    public Rgb Color { get; }
    public virtual bool IsSolid { get; }
    public virtual bool CanPickup => true;
    protected GameObject(
        string name,
        ObjectCategory category,
        char glyph,
        Rgb color,
        bool isSolid = false)
    {
        Name = name;
        Category = category;
        Glyph = glyph;
        Color = color;
        IsSolid = isSolid;
    }
}

class Scrap : GameObject
{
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
    public Key()
        : base(
            "Key to open locked doors",
            ObjectCategory.QuestObject,
            '?',
            new Rgb(210, 175, 15))
    {
    }
}