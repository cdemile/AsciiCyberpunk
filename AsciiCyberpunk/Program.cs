// Entry point
Menu.Show();

// ───────────────────────── ASCII Art ─────────────────────────
static class Art
{
    // Transforms a block of text into a table of lines 
    public static string[] Lines(string text) => text.Replace("\r", "").Split('\n');

    public const string Start = @"                                                  
.s5SSSs.  .s5SSSSs. .s5SSSs.  .s5SSSs.  .s5SSSSs. 
      SS.    SSS          SS.       SS.    SSS    
sS    `:;    S%S    sS    S%S sS    S%S    S%S    
`:;;;;.      S%S    SSSs. S%S SS .sS;:'    S%S    
      ;;.    S%S    SS    S%S SS    ;,     S%S    
      `:;    `:;    SS    `:; SS    `:;    `:;    
.,;   ;,.    ;,.    SS    ;,. SS    ;,.    ;,.    
`:;;;;;:'    ;:'    :;    ;:' `:    ;:'    ;:'    
                                                  ";

    public const string Options = @"                                                                
.s5SSSs.  .s5SSSs.  .s5SSSSs. s.  .s5SSSs.  .s    s.  .s5SSSs.  
      SS.       SS.    SSS    SS.       SS.       SS.       SS. 
sS    S%S sS    S%S    S%S    S%S sS    S%S sSs.  S%S sS    `:; 
SS    S%S SS .sS::'    S%S    S%S SS    S%S SS `S.S%S `:;;;;.   
SS    S%S SS           S%S    S%S SS    S%S SS  `sS%S       ;;. 
SS    `:; SS           `:;    `:; SS    `:; SS    `:;       `:; 
SS    ;,. SS           ;,.    ;,. SS    ;,. SS    ;,. .,;   ;,. 
`:;;;;;:' `:           ;:'    ;:' `:;;;;;:' :;    ;:' `:;;;;;:' 
                                                                ";

    public const string Quit = @"                                  
.s5SSs.   .s    s.  s.  .s5SSSSs. 
     SS.        SS. SS.    SSS    
sS   S%S  sS    S%S S%S    S%S    
SS   S%S  SS    S%S S%S    S%S    
SS   S%S  SS    S%S S%S    S%S    
SS   `:;  SS    `:; `:;    `:;    
SS  `;,.  SS    ;,. ;,.    ;,.    
`:;;;;;;, `:;;;;;:' ;:'    ;:'    
                                  ";


    public const string Title = @".s5SSSs.  .s5SSSs.  .s5SSSs.  s.  s.          .s5SSSs.  .s    s.  .s    s.  .s    s.  
      SS.       SS.       SS. SS. SS.               SS.       SS.       SS.       SS. 
sS    S%S sS    `:; sS    `:; S%S S%S         sS    S%S sS    S%S sSs.  S%S sS    S%S 
SS    S%S SS        SS        S%S S%S         SS    S%S SS    S%S SS`S. S%S SS    S%S 
SSSs. S%S `:;;;;.   SS        S%S S%S         SS .sS::' SS    S%S SS `S.S%S SSSSs.S:' 
SS    S%S       ;;. SS        S%S S%S         SS        SS    S%S SS  `sS%S SS  'SS.  
SS    `:;       `:; SS        `:; `:;         SS        SS    `:; SS    `:; SS    `:; 
SS    ;,. .,;   ;,. SS    ;,. ;,. ;,.         SS        SS    ;,. SS    ;,. SS    ;,. 
:;    ;:' `:;;;;;:' `:;;;;;:' ;:' ;:'         `:        `:;;;;;:' :;    ;:' :;    ;:' ";

    public const string Divider = @"  .--.      .-'.      .--.      .--.      .--.      .--.      .`-.      .--.      .--.      .-'.      .--.      .--.      .--.      .--.      .`-.      .--.
:::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\::::::::.\
'      `--'      `.-'      `--'      `--'      `--'      `-.'      `--'      `--'      `.-'      `--'      `--'      `--'      `--'      `-.'      `--'";
}

// ───────────────────────── Menu ─────────────────────────
static class Menu
{
    // Réglages (nombre de lignes vides)
    const int SpaceBeforeLine = 1;   // between title and separator
    const int SpaceAfterLine = 1;    // between separator and first button
    const int ButtonGap = 1;         // between buttons

    static readonly string[] Title = Art.Lines(Art.Title);
    static readonly string[] Divider = Art.Lines(Art.Divider);

    static readonly (string[] Art, Action OnSelect)[] Buttons =
    {
        //(Art.Lines(Art.Start),   () => new Game().Run()),
        (Art.Lines(Art.Options), () => Console.WriteLine("Opening options...")),
        (Art.Lines(Art.Quit),    () => Environment.Exit(0)),
    };

    // Total height of the menu
    static int TotalHeight =>
        Title.Length + SpaceBeforeLine + Divider.Length + SpaceAfterLine
        + Buttons.Sum(b => b.Art.Length) + (Buttons.Length - 1) * ButtonGap + 2;

    public static void Show()
    {
        Console.Clear();
        Console.CursorVisible = false;
        int selected = 0;

        while (true)
        {
            // reposition cursor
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
            Console.WriteLine(CenterText("Use [Up/Down] arrows to move, [Enter] to select."));

            switch (Console.ReadKey(true).Key)
            {
                case ConsoleKey.UpArrow: selected = (selected - 1 + Buttons.Length) % Buttons.Length; break;
                case ConsoleKey.DownArrow: selected = (selected + 1) % Buttons.Length; break;
                case ConsoleKey.Enter:
                    Console.Clear();
                    Console.CursorVisible = true;
                    Buttons[selected].OnSelect();
                    return;
            }
        }
    }

    // Draws the main art block centered (title, separator...) in a given color
    static void DrawBlock(string[] lines, ConsoleColor color)
    {
        int width = lines.Max(l => l.Length);
        int pad = Math.Max(0, (Console.WindowWidth - width) / 2);

        Console.ForegroundColor = color;
        foreach (string line in lines)
            Console.WriteLine(new string(' ', pad) + line.PadRight(width)); // PadRight removes extras
        Console.ResetColor();
    }

    // Draws buttons centered ; " > " arrow appears if button is hovered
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

