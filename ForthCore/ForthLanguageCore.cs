namespace ForthCore;

public sealed class ForthLanguageCore : ILanguageCore
{
    private static readonly string[] Words = ["CONSTANT", ":", ";", "DUP", "DROP", "SWAP", "OVER", "+", "-", "*", "/", "MOD", ".", "CR", "IF", "ELSE", "THEN", "BEGIN", "UNTIL", "=", "<", ">"];
    private static readonly SyntaxHighlightingRule[] Rules = [new(@"\b(CONSTANT|DUP|DROP|SWAP|OVER|IF|ELSE|THEN|BEGIN|UNTIL|CR|MOD)\b", SyntaxTokenCategory.Keyword), new(@"\b-?\d+\b", SyntaxTokenCategory.Number), new(@"\\.*$|\([^)]*\)", SyntaxTokenCategory.Comment)];
    public string Id => "compact-forth-79"; public string Name => "CompactForth79"; public IReadOnlyList<string> SourceExtensions => [".4th", ".forth"]; public IReadOnlyList<string> CompletionWords => Words; public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;
    public string GenerateC(string source) { ArgumentNullException.ThrowIfNull(source); try { var program = new ForthCore.Parsing.Parser().Parse(source); return new ForthCore.CodeGen.CEmitter().Emit(program); } catch (ForthCore.Syntax.ForthSyntaxException e) { throw new LanguageSyntaxException(new LanguageDiagnostic(e.Message, e.Line, e.Column)); } catch (ForthCore.Lexing.ForthLexException e) { throw new LanguageSyntaxException(new LanguageDiagnostic(e.Message, e.Line, e.Column)); } }
    public string GetManualMarkdown() { using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ForthCore.Manual.md") ?? throw new InvalidOperationException("ForthCore manual is missing."); using var r = new StreamReader(s, Encoding.UTF8); return r.ReadToEnd(); }
}
