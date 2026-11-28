using System;
using System.Linq;

namespace AsciiCyberpunk;

// ───────────────────────── Menu ─────────────────────────
static class Menu
{
    // Réglages (nombre de lignes vides) : change-les à ta guise
    const int SpaceBeforeLine = 1;   // entre le titre et le séparateur
    const int SpaceAfterLine = 1;    // entre le séparateur et le premier bouton
    const int ButtonGap = 1;         // entre deux boutons

    const string Controls = "Use [Up/Down] arrows to move, [Enter] to select.";

    static readonly string[] Title = Art.Lines(Art.Title);
    static readonly string[] Divider = Art.Lines(Art.Divider);

    // Chaque bouton = son art + l'action associée. Pour ajouter un bouton : une seule ligne ici.
    static readonly (string[] Art, Action OnSelect)[] Buttons =
    {
        (Art.Lines(Art.Start),   () => new Game().Run()),
        (Art.Lines(Art.Options), () => Console.WriteLine("Opening options...")),
        (Art.Lines(Art.Quit),    () => Environment.Exit(0)),
    };

    // Hauteur totale du menu : titre + séparateur + boutons + espaces + 2 lignes de contrôles
    static int TotalHeight =>
        Title.Length + SpaceBeforeLine + Divider.Length + SpaceAfterLine
        + Buttons.Sum(b => b.Art.Length) + (Buttons.Length - 1) * ButtonGap + 2;

    // ── Taille minimale de fenêtre ──
    // Calculée à partir de l'art lui-même : si tu changes l'art, ça s'ajuste tout seul.
    // Le +1 évite que la dernière colonne / ligne fasse défiler ou retourner à la ligne l'affichage.
    static int RequiredWidth =>
        new[]
        {
            Title.Max(l => l.Length),
            Divider.Max(l => l.Length),
            Controls.Length
        }
        .Concat(Buttons.Select(b => b.Art.Max(l => l.Length) + 3))   // +3 = place pour la flèche " > "
        .Max() + 1;

    static int RequiredHeight => TotalHeight + 1;

    static bool WindowTooSmall() =>
        Console.WindowWidth < RequiredWidth || Console.WindowHeight < RequiredHeight;

    // Affiche un message tant que la fenêtre est trop petite ; le joueur agrandit la fenêtre puis appuie sur une touche
    static void WaitForBiggerWindow()
    {
        Console.Clear();
        Console.WriteLine($"Window too small ({Console.WindowWidth}x{Console.WindowHeight}). Needed: at least {RequiredWidth}x{RequiredHeight}.");
        Console.WriteLine("Enlarge the window (or zoom out with Ctrl + mouse wheel), then press any key.");
        Console.ReadKey(true);
        Console.Clear();
    }

    public static void Show()
    {
        Console.Clear();
        Console.CursorVisible = false;
        int selected = 0;
        int lastWidth = Console.WindowWidth, lastHeight = Console.WindowHeight;

        while (true)
        {
            // 1) Fenêtre trop petite ? On attend qu'elle soit agrandie avant de dessiner
            if (WindowTooSmall())
            {
                WaitForBiggerWindow();
                lastWidth = Console.WindowWidth;
                lastHeight = Console.WindowHeight;
                continue;
            }

            // 2) Fenêtre redimensionnée ? On efface une fois pour retirer les restes de l'ancien affichage
            if (Console.WindowWidth != lastWidth || Console.WindowHeight != lastHeight)
            {
                Console.Clear();
                lastWidth = Console.WindowWidth;
                lastHeight = Console.WindowHeight;
            }

            // On repositionne le curseur au lieu d'effacer l'écran : pas de clignotement
            Console.SetCursorPosition(0, Math.Max(0, (Console.WindowHeight - TotalHeight) / 2));

            DrawBlock(Title, ConsoleColor.DarkMagenta);
            BlankLines(SpaceBeforeLine);
            DrawBlock(Divider, ConsoleColor.DarkMagenta);
            BlankLines(SpaceAfterLine);

            for (int i = 0; i < Buttons.Length; i++)
            {
                DrawButton(Buttons[i].Art, i == selected);
                if (i < Buttons.Length - 1) BlankLines(ButtonGap);
            }

            Console.WriteLine();
            Console.WriteLine(CenterText(Controls));

            switch (Console.ReadKey(true).Key)
            {
                // Le modulo gère le retour au début / à la fin de la liste
                case ConsoleKey.UpArrow:   selected = (selected - 1 + Buttons.Length) % Buttons.Length; break;
                case ConsoleKey.DownArrow: selected = (selected + 1) % Buttons.Length; break;
                case ConsoleKey.Enter:
                    Console.Clear();
                    Console.CursorVisible = true;
                    Buttons[selected].OnSelect();
                    return;
            }
        }
    }

    // Dessine un bloc d'art centré (titre, séparateur...) dans une couleur donnée
    static void DrawBlock(string[] lines, ConsoleColor color)
    {
        int width = lines.Max(l => l.Length);
        int pad = Math.Max(0, (Console.WindowWidth - width) / 2);

        Console.ForegroundColor = color;
        foreach (string line in lines)
            Console.WriteLine(new string(' ', pad) + line.PadRight(width)); // PadRight efface les restes
        Console.ResetColor();
    }

    // Dessine un bouton centré ; la flèche " > " apparaît sur la ligne du milieu s'il est sélectionné
    static void DrawButton(string[] lines, bool isSelected)
    {
        int width = lines.Max(l => l.Length);
        int leftPad = Math.Max(3, (Console.WindowWidth - width) / 2); // 3 = place pour la flèche
        int middle = lines.Length / 2;

        Console.ForegroundColor = isSelected ? ConsoleColor.Magenta : ConsoleColor.DarkGray;
        for (int i = 0; i < lines.Length; i++)
        {
            string arrow = (isSelected && i == middle) ? " > " : "   ";
            Console.WriteLine(new string(' ', leftPad - 3) + arrow + lines[i].PadRight(width));
        }
        Console.ResetColor();
    }

    static void BlankLines(int count)
    {
        for (int i = 0; i < count; i++) Console.WriteLine();
    }

    static string CenterText(string text) =>
        new string(' ', Math.Max(0, (Console.WindowWidth - text.Length) / 2)) + text;
}