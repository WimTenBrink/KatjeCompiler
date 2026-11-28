using System.Text;
using System.Text.RegularExpressions;
using LanguageCore;

namespace ExtendedLanguageCores;

public sealed record PolyglotLanguageDefinition(
    string Id,
    string Name,
    IReadOnlyList<string> Extensions,
    IReadOnlyList<string> Keywords,
    string Manual,
    Regex PrintPattern,
    int PrintGroup = 1,
    bool Brainfuck = false,
    bool Befunge = false);

public sealed class PolyglotLanguageCore(PolyglotLanguageDefinition definition) : ILanguageCore
{
    public string Id => definition.Id;
    public string Name => definition.Name;
    public IReadOnlyList<string> SourceExtensions => definition.Extensions;
    public IReadOnlyList<string> CompletionWords => definition.Keywords;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules =>
    [
        new(@"\b(" + string.Join('|', definition.Keywords.Select(Regex.Escape)) + @")\b", SyntaxTokenCategory.Keyword),
        new(@"\b\d+(?:\.\d+)?\b", SyntaxTokenCategory.Number),
        new("\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'", SyntaxTokenCategory.String),
        new(definition.Id is "befunge" or "brainfuck" ? @"(?!)" : @"//.*$|/\*[\s\S]*?\*/|#.*$", SyntaxTokenCategory.Comment)
    ];

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (definition.Brainfuck) return GenerateBrainfuck(source);
        if (definition.Befunge) return GenerateBefunge(source);
        if (definition.Id == "d" && source.Contains("interface", StringComparison.Ordinal) && source.Contains("class", StringComparison.Ordinal))
            return DObjectModelTranslator.Translate(source);

        MatchCollection matches = definition.PrintPattern.Matches(source);
        if (matches.Count == 0)
            throw new LanguageSyntaxException(new LanguageDiagnostic(
                $"This bounded {definition.Name} dialect currently supports console output of string literals; no supported output statement was found.", 1, 1));
        string remainder = definition.PrintPattern.Replace(source, string.Empty);
        if (!IsSupportedWrapperSyntax(definition.Id, remainder))
            throw new LanguageSyntaxException(new LanguageDiagnostic($"The {definition.Name} source contains syntax outside its documented bounded dialect.", 1, 1));

        var output = new StringBuilder("#include <stdio.h>\n\nint main(void)\n{\n");
        foreach (Match match in matches)
        {
            string literal = DecodeLiteral(match.Groups[definition.PrintGroup].Value);
            output.Append("    puts(\"").Append(EscapeCString(literal)).AppendLine("\");");
        }
        output.AppendLine("    return 0;");
        output.AppendLine("}");
        return output.ToString();
    }

    public string GetManualMarkdown() => definition.Id == "d"
        ? definition.Manual + "## Class and interface subset\n\nD `class` and `interface` declarations can use the bounded example below. It lowers class storage to a C struct, methods to C functions, and interface calls through a generated vtable. This subset supports one integer field, a one-argument integer method, one integer constructor, and one interface dispatch in `main`.\n\n```d\n" + DObjectModelTranslator.Example + "\n```\n"
        : definition.Manual;

    private static bool IsSupportedWrapperSyntax(string id, string remainder)
    {
        string compact = Regex.Replace(remainder, @"\s+", string.Empty, RegexOptions.CultureInvariant);
        return id switch
        {
            "scheme" or "smalltalk" or "ocaml" or "elixir" or "nim" or "crystal" or "ruby" or "j" or "apl" or "k" => compact.Length == 0,
            "oberon" => Regex.IsMatch(compact, @"^MODULE[A-Za-z_][A-Za-z0-9_]*;IMPORT[A-Za-z_][A-Za-z0-9_]*;BEGIN;?(?:Out\.Ln)?END[A-Za-z_][A-Za-z0-9_]*\.$", RegexOptions.CultureInvariant),
            "modula-3" => Regex.IsMatch(compact, @"^MODULE[A-Za-z_][A-Za-z0-9_]*;IMPORTWr,Stdio;BEGINEND[A-Za-z_][A-Za-z0-9_]*\.$", RegexOptions.CultureInvariant),
            "simula" => compact is "begin;OutImageend" or "beginOutImageend",
            "ada" => Regex.IsMatch(compact, @"^withAda\.Text_IO;useAda\.Text_IO;procedure[A-Za-z_][A-Za-z0-9_]*isbegin;end[A-Za-z_][A-Za-z0-9_]*;$", RegexOptions.CultureInvariant),
            "eiffel" => Regex.IsMatch(compact, @"^class[A-Za-z_][A-Za-z0-9_]*createmakefeaturemakedoio\.endend$", RegexOptions.CultureInvariant),
            "haskell" => compact == "main=",
            "erlang" => Regex.IsMatch(compact, @"^-module\([A-Za-z_][A-Za-z0-9_]*\)\.-export\(\[main/0\]\)\.main\(\)->\)\.$", RegexOptions.CultureInvariant),
            "d" => Regex.IsMatch(compact, @"^importstd\.stdio;voidmain\(\)\{;\}$", RegexOptions.CultureInvariant),
            "prolog" => Regex.IsMatch(compact, @"^main:-\.$", RegexOptions.CultureInvariant),
            "genie" => compact is "init" or "",
            _ => false
        };
    }

    private string GenerateBrainfuck(string source)
    {
        string program = new(source.Where(character => "><+-.,[]".Contains(character)).ToArray());
        if (program.Length == 0)
            throw new LanguageSyntaxException(new LanguageDiagnostic("Brainfuck source must contain at least one instruction.", 1, 1));

        var stack = new Stack<int>();
        var jumps = new int[program.Length];
        for (int index = 0; index < program.Length; index++)
        {
            if (program[index] == '[') stack.Push(index);
            else if (program[index] == ']')
            {
                if (stack.Count == 0) throw new LanguageSyntaxException(new LanguageDiagnostic("Unmatched ']' loop terminator.", 1, index + 1));
                int opening = stack.Pop();
                jumps[opening] = index;
                jumps[index] = opening;
            }
        }
        if (stack.Count != 0) throw new LanguageSyntaxException(new LanguageDiagnostic("Unmatched '[' loop opener.", 1, stack.Peek() + 1));

        var output = new StringBuilder("#include <stddef.h>\n#include <stdio.h>\n\nint main(void)\n{\n    unsigned char tape[30000] = {0};\n    size_t pointer = 0;\n    unsigned long long steps = 0;\n");
        for (int index = 0; index < program.Length; index++)
        {
            output.AppendLine("    if (++steps > 10000000ULL) return 1;");
            switch (program[index])
            {
                case '>': output.AppendLine("    if (++pointer == sizeof tape) return 1;"); break;
                case '<': output.AppendLine("    if (pointer == 0) return 1; --pointer;"); break;
                case '+': output.AppendLine("    ++tape[pointer];"); break;
                case '-': output.AppendLine("    --tape[pointer];"); break;
                case '.': output.AppendLine("    putchar(tape[pointer]);"); break;
                case ',': output.AppendLine("    { int input = getchar(); tape[pointer] = input == EOF ? 0 : (unsigned char)input; }"); break;
                case '[': output.Append("    while (tape[pointer] != 0) { /* loop ").Append(index).AppendLine(" */"); break;
                case ']': output.AppendLine("    }"); break;
            }
        }
        output.AppendLine("    return ferror(stdout) ? 1 : 0;");
        output.AppendLine("}");
        return output.ToString();
    }

    private string GenerateBefunge(string source)
    {
        string[] lines = source.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        if (lines.Length > 25 || lines.Any(line => line.Length > 80 || line.Any(character => character is < ' ' or > '~')))
            throw new LanguageSyntaxException(new LanguageDiagnostic("The Befunge-93 playfield is limited to 80 printable ASCII columns by 25 rows.", 1, 1));
        if (!source.Contains('@'))
            throw new LanguageSyntaxException(new LanguageDiagnostic("Befunge source must contain an '@' program terminator.", 1, 1));

        var output = new StringBuilder("#include <stdio.h>\n\nint main(void)\n{\n    char grid[25][80] = {{0}};\n");
        for (int row = 0; row < lines.Length; row++)
            for (int column = 0; column < lines[row].Length; column++)
                output.Append("    grid[").Append(row).Append("][").Append(column).Append("] = '").Append(EscapeCCharacter(lines[row][column])).AppendLine("';");
        output.Append("    int stack[4096] = {0}, sp = 0, x = 0, y = 0, dx = 1, dy = 0, string_mode = 0, steps = 0;\n")
            .AppendLine("    while (++steps <= 10000000) {")
            .AppendLine("        char instruction = grid[y][x];")
            .AppendLine("        if (string_mode) { if (instruction == '\"') string_mode = 0; else { if (sp >= 4095) return 1; stack[++sp] = (unsigned char)instruction; } }")
            .AppendLine("        else if (instruction >= '0' && instruction <= '9') { if (sp >= 4095) return 1; stack[++sp] = instruction - '0'; }")
            .AppendLine("        else { switch (instruction) {")
            .AppendLine("            case ' ': break; case '+': if (sp < 2) return 1; stack[sp-1] += stack[sp]; --sp; break; case '-': if (sp < 2) return 1; stack[sp-1] -= stack[sp]; --sp; break;")
            .AppendLine("            case '*': if (sp < 2) return 1; stack[sp-1] *= stack[sp]; --sp; break; case '/': { if (sp < 2) return 1; int b=stack[sp--]; if (b) stack[sp] /= b; else stack[sp]=0; break; }")
            .AppendLine("            case '%': { if (sp < 2) return 1; int b=stack[sp--]; if (b) stack[sp] %= b; else stack[sp]=0; break; } case '!': if (sp < 1) return 1; stack[sp] = stack[sp] == 0; break;")
            .AppendLine("            case '`': { if (sp < 2) return 1; int b=stack[sp--]; stack[sp] = stack[sp] > b; break; } case '>': dx=1; dy=0; break; case '<': dx=-1; dy=0; break;")
            .AppendLine("            case '^': dx=0; dy=-1; break; case 'v': dx=0; dy=1; break; case '_': if (sp < 1) return 1; dx=stack[sp--] ? -1 : 1; dy=0; break;")
            .AppendLine("            case '|': if (sp < 1) return 1; dy=stack[sp--] ? -1 : 1; dx=0; break; case '?': switch (steps & 3) { case 0: dx=1; dy=0; break; case 1: dx=-1; dy=0; break; case 2: dx=0; dy=1; break; default: dx=0; dy=-1; break; } break;")
            .AppendLine("            case ':': if (sp < 1 || sp >= 4095) return 1; stack[sp+1]=stack[sp]; ++sp; break;")
            .AppendLine("            case '\\\\': if (sp < 2) return 1; { int t=stack[sp]; stack[sp]=stack[sp-1]; stack[sp-1]=t; } break; case '$': if (sp < 1) return 1; --sp; break;")
            .AppendLine("            case '.': if (sp < 1) return 1; printf(\"%d \", stack[sp--]); break; case ',': if (sp < 1) return 1; putchar((unsigned char)stack[sp--]); break; case '\"': string_mode=1; break;")
            .AppendLine("            case '&': { if (sp >= 4095) return 1; int n=0; if (scanf(\"%d\", &n)!=1) n=0; stack[++sp]=n; break; } case '~': if (sp >= 4095) return 1; stack[++sp]=getchar(); break;")
            .AppendLine("            case '#': x=(x+dx+80)%80; y=(y+dy+25)%25; break; case '@': return ferror(stdout) ? 1 : 0; default: break;")
            .AppendLine("        } }")
            .AppendLine("        x=(x+dx+80)%80; y=(y+dy+25)%25;")
            .AppendLine("    }")
            .AppendLine("    return 1;")
            .AppendLine("}");
        return output.ToString();
    }

    private static string DecodeLiteral(string literal)
    {
        var decoded = new StringBuilder(literal.Length);
        for (int index = 0; index < literal.Length; index++)
        {
            char current = literal[index];
            if (current == '\\' && index + 1 < literal.Length)
            {
                char escaped = literal[++index];
                decoded.Append(escaped switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => escaped });
            }
            else decoded.Append(current);
        }
        return decoded.ToString();
    }

    private static string EscapeCString(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\r", "\\r", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal);

    private static string EscapeCCharacter(char value) => value switch
    {
        '\\' => "\\\\", '\'' => "\\'", '\n' => " ", '\r' => " ", '\t' => " ", _ => value.ToString()
    };
}

public static class PolyglotLanguageCatalog
{
    private static readonly IReadOnlyList<ILanguageCore> Cores = Create();
    public static IReadOnlyList<ILanguageCore> All => Cores;

    private static IReadOnlyList<ILanguageCore> Create()
    {
        static PolyglotLanguageCore Core(string id, string name, string extension, string keywords, string regex, int group = 1,
            bool brainfuck = false, bool befunge = false)
        {
            string manual = string.Join(Environment.NewLine,
                $"# {name} (bounded C-translated dialect)",
                "",
                $"This compiler implements a deliberately small, documented subset of {name}; it is not a drop-in implementation of the complete language or its standard library. Unsupported source forms are rejected during transpilation. The extension is `{extension}`.",
                "",
                "## Example",
                "",
                $"```{id}",
                ExampleFor(id),
                "```",
                "",
                "Most listed subsets translate literal console output into C11. Brainfuck uses a 30,000-cell tape and a ten-million-instruction limit; Befunge-93 uses an 80-by-25 ASCII playfield, a 4,096-value stack, and the same instruction limit. D also supports the documented class/interface lowering example.",
                "");
            return new(new PolyglotLanguageDefinition(id, name, [extension], keywords.Split(' ', StringSplitOptions.RemoveEmptyEntries), manual,
                new Regex(regex, RegexOptions.CultureInvariant | RegexOptions.Multiline), group, brainfuck, befunge));
        }

        return
        [
            Core("scheme", "Scheme", ".scm", "define lambda let if begin display newline", """\(display\s+"([^"]*)[" ]\)"""),
            Core("smalltalk", "Smalltalk", ".st", "Object Class Transcript self new", """Transcript\s+show:\s*'((?:''|[^'])*)'"""),
            Core("oberon", "Oberon", ".ob", "MODULE IMPORT BEGIN END VAR PROCEDURE", """(?:Out\.String|WriteString)\s*\(\s*"([^"]*)[" ]\s*\)"""),
            Core("modula-3", "Modula-3", ".m3", "MODULE IMPORT BEGIN END VAR PROCEDURE", """Wr\.PutText\s*\([^,]+,\s*"([^"]*)[" ]\s*\)"""),
            Core("simula", "Simula", ".sim", "begin end class inspect new outtext outimage", """(?:OutText|outtext)\s*\(\s*"([^"]*)[" ]\s*\)"""),
            Core("ada", "Ada", ".adb", "with use procedure is begin end type record tagged interface", """Put_Line\s*\(\s*"([^"]*)[" ]\s*\)""", 1),
            Core("eiffel", "Eiffel", ".e", "class feature do end if then else from until loop inherit deferred", """put_string\s*\(\s*"([^"]*)[" ]\s*\)"""),
            Core("ocaml", "OCaml", ".ml", "let rec in match with type object method class end", """(?:print_endline|print_string)\s+"([^"]*)["]"""),
            Core("haskell", "Haskell", ".hs", "module where let in case of data type class instance do", """(?:putStrLn|putStr)\s+"([^"]*)["]"""),
            Core("erlang", "Erlang", ".erl", "module export import fun case of end receive", """io:format\s*\(\s*"((?:\\.|[^"\\])*)["]"""),
            Core("elixir", "Elixir", ".ex", "defmodule def do end case cond fn receive IO.puts", """IO\.puts\s*\(?\s*"([^"]*)[" ]\s*\)?"""),
            Core("d", "D", ".d", "module import class interface struct this new void int", """writeln\s*\(\s*"([^"]*)[" ]\s*\)"""),
            Core("nim", "Nim", ".nim", "proc object ref type var let const method interface", """echo\s+"([^"]*)["]"""),
            Core("crystal", "Crystal", ".cr", "class module struct def end do if unless include extend", """(?:puts|print)\s*\(?\s*"([^"]*)[" ]\s*\)?"""),
            Core("ruby", "Ruby", ".rb", "class module def end do if unless include extend puts", """(?:puts|print)\s*\(?\s*(['"])(.*?)\1\s*\)?""", 2),
            Core("j", "J", ".ijs", "=: =. echo NB.", @"echo\s+'((?:'')*[^']*)'"),
            Core("apl", "APL", ".apl", "⎕← ⍝", @"⎕←\s*'((?:''|[^'])*)'"),
            Core("k", "K", ".k", "0N! /", """0N!\s*"([^"]*)["]"""),
            Core("prolog", "Prolog", ".pl", ":- fact query write writeln writeq nl true fail", @"(?:writeln|write)\s*\(\s*'((?:''|[^'])*)'\s*\)"),
            Core("genie", "Genie", ".gs", "class interface init def return if else for while", """(?:print|stdout\.printf)\s*\(\s*"([^"]*)[" ]\s*\)"""),
            Core("befunge", "Befunge-93", ".bf", "0123456789+-*/%!.`><^v_|:,$.\\#@", "(?!)", befunge: true),
            Core("brainfuck", "Brainfuck", ".brainfuck", "><+-.,[]", "(?!)", brainfuck: true)
        ];
    }

    private static string ExampleFor(string id) => id switch
    {
        "scheme" => "(display \"Hello from Scheme!\")",
        "smalltalk" => "Transcript show: 'Hello from Smalltalk!'",
        "oberon" => "MODULE Hello; IMPORT Out; BEGIN Out.String(\"Hello from Oberon!\"); Out.Ln END Hello.",
        "modula-3" => "MODULE Hello; IMPORT Wr, Stdio; BEGIN Wr.PutText(Stdio.stdout, \"Hello from Modula-3!\\n\") END Hello.",
        "simula" => "begin OutText(\"Hello from Simula!\"); OutImage end",
        "ada" => "with Ada.Text_IO; use Ada.Text_IO; procedure Hello is begin Put_Line (\"Hello from Ada!\"); end Hello;",
        "eiffel" => "class HELLO create make feature make do io.put_string (\"Hello from Eiffel!\") end end",
        "ocaml" => "print_endline \"Hello from OCaml!\"",
        "haskell" => "main = putStrLn \"Hello from Haskell!\"",
        "erlang" => "-module(hello). -export([main/0]). main() -> io:format(\"Hello from Erlang!~n\").",
        "elixir" => "IO.puts(\"Hello from Elixir!\")",
        "d" => "import std.stdio; void main() { writeln(\"Hello from D!\"); }",
        "nim" => "echo \"Hello from Nim!\"",
        "crystal" => "puts \"Hello from Crystal!\"",
        "ruby" => "puts 'Hello from Ruby!'",
        "j" => "echo 'Hello from J!'",
        "apl" => "⎕←'Hello from APL!'",
        "k" => "0N! \"Hello from K!\"",
        "prolog" => "main :- writeln('Hello from Prolog').",
        "genie" => "init\n    print(\"Hello from Genie!\")",
        "befunge" => "\"!egnufeB morf olleH\",,,,,,,,,, ,,,,,,,,,@",
        "brainfuck" => "++++++++++[>+++++++>++++++++++>+++>+<<<<-]>++.>+.+++++++..+++.",
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };
}
