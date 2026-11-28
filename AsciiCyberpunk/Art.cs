using System;

namespace AsciiCyberpunk;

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

