namespace PascalCore;

public sealed class PascalLanguageCore : ILanguageCore
{
    private static readonly string[] Words = [
        "program", "const", "type", "record", "var", "begin", "end", "integer", "shortint", "smallint", "longint", "int64", "byte", "word", "cardinal", "longword", "qword", "uint64", "single", "real", "double", "extended", "boolean", "char", "string", "true", "false", "if", "then", "else", "for", "to", "downto", "do", "while", "repeat", "until", "write", "writeln", "read", "readln", "halt", "exit", "procedure", "function", "div", "mod", "and", "or", "not", "sin", "cos", "tan", "arctan", "arcsin", "arccos", "sqrt", "sqr", "power", "pow", "ln", "log", "exp", "abs", "floor", "ceil", "round", "trunc", "pi", "ParamCount", "ParamStr", "JsonLoad", "JsonGet", "JsonEncode", "JsonWrite", "DateTimeNow", "DateTimeFormat", "Sha1", "Sha256", "Base64Encode", "Base64Decode", "HexEncode", "HexDecode", "Crc32", "RandomSeed", "RandomUInt32", "RandomRange", "RandomReal", "AudioBeep", "AudioPlayMidi", "AudioMidiBegin", "AudioMidiNote", "AudioMidiSave", "AudioMidiCancel", "AudioClose", "Utf8Valid", "SysInfoOS", "SysInfoOSVersion", "SysInfoHostName", "SysInfoCpuCount", "SysInfoTotalMemory", "SysInfoAvailableMemory", "SysInfoNetworkCount", "SysInfoNetworkName", "SysInfoNetworkAddress", "SysInfoDiskCount", "SysInfoDiskRoot", "SysInfoDiskTotalBytes", "SysInfoDiskFreeBytes", "DiskRootCount", "DiskRoot", "DiskFindFirst", "DiskFindNext", "DiskFindName", "DiskFindAttributes", "DiskFindSize", "DiskFindClose", "NetOpen", "NetListen", "NetAccept", "NetTimeout", "NetWrite", "NetRead", "NetClose", "NetError", "NetworkEventWatch", "NetworkEventBind", "NetworkEventBindLine", "NetworkEventUnbind", "NetworkEventPoll", "NetworkEventPollLine", "NetworkEventCurrentCode", "NetworkEventClient", "NetworkEventText", "SerialPortCount", "SerialPort", "SerialOpen", "SerialTimeout", "SerialWrite", "SerialRead", "SerialClose", "SerialError", "SerialEventBind", "SerialEventUnbind", "SerialEventPoll", "SerialEventCurrentHandle", "SerialEventText", "ThreadStart", "ThreadJoin", "ThreadIsRunning", "ThreadSetAffinity", "ThreadCpuCount", "ThreadPostEvent", "ThreadPollEvent", "ThreadEventCode", "ThreadEventValue", "SqliteOpen", "SqliteExec", "SqliteQuery", "SqliteClose", "SqlitePrepare", "SqliteBindInt", "SqliteBindDouble", "SqliteBindText", "SqliteStep", "SqliteColumnInt", "SqliteColumnDouble", "SqliteColumnText", "SqliteFinalize", "SqliteLastError", "SqliteLastInsertRowId", "SQLITE_OK", "SQLITE_ROW", "SQLITE_DONE", "EXIT_SUCCESS", "EXIT_FAILURE"


    ];
    private static readonly SyntaxHighlightingRule[] Rules = [
        new(@"\b(program|const|type|record|var|begin|end|if|then|else|for|to|downto|do|while|repeat|until|procedure|function|halt|exit|div|mod|and|or|not)\b", SyntaxTokenCategory.Keyword),
        new(@"\b(integer|shortint|smallint|longint|int64|byte|word|cardinal|longword|qword|uint64|single|real|double|extended|boolean|char|string)\b", SyntaxTokenCategory.Type),
        new(@"\b(sin|cos|tan|arctan|arcsin|arccos|atan|asin|acos|sqrt|sqr|power|pow|ln|log|exp|abs|floor|ceil|round|trunc|write|writeln|read|readln|RandomSeed|RandomUInt32|RandomRange|RandomReal|AudioBeep|AudioPlayMidi|AudioMidiBegin|AudioMidiNote|AudioMidiSave|AudioMidiCancel|AudioClose|Utf8Valid)\b", SyntaxTokenCategory.Function),
        new(@"\b[0-9]+(\.[0-9]*)?([eE][+-]?[0-9]+)?\b", SyntaxTokenCategory.Number),
        new("'(?:''|[^'])*'|\"(?:\"\"|[^\"])*\"", SyntaxTokenCategory.String),
        new(@"\{[^}]*\}|\(\*[\s\S]*?\*\)|//.*", SyntaxTokenCategory.Comment)
    ];

    public string Id => "pascal";
    public string Name => "Classic Pascal";
    public IReadOnlyList<string> SourceExtensions => [".pas"];
    public IReadOnlyList<string> CompletionWords => Words;
    public IReadOnlyList<SyntaxHighlightingRule> HighlightingRules => Rules;

    public string GenerateC(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new Translator(source).Translate();
    }

    public string GetManualMarkdown()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PascalCore.Manual.md")
            ?? throw new InvalidOperationException("The Classic Pascal language manual resource is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private enum TokenKind { Identifier, Number, String, Symbol, Directive, End }
    private readonly record struct Token(TokenKind Kind, string Text, int Line, int Column);
    private readonly record struct Expression(string Code, bool IsString = false, bool IsRoutine = false, string? RecordTypeName = null);
    private sealed record Variable(string Name, string Type, bool IsString, string? RecordTypeName = null);
    private sealed record DatabaseOptions(string TableName, string? PrimaryKey, string? ForeignKeyField, string? ReferencedTable, string? ReferencedColumn);
    private sealed record RecordType(string SourceName, string Name, IReadOnlyDictionary<string, Variable> Fields, DatabaseOptions? Database);
    private sealed record Routine(string Name, bool IsProcedure, string ReturnType, IReadOnlyList<Variable> Parameters);

    private sealed class Translator
    {
        private readonly string _source;
        private readonly List<Token> _tokens = [];
        private List<Variable> _variables = [];
        private List<Variable> _globalVariables = [];
        private HashSet<string> _variableNames = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _constants = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _constantDefinitions = [];
        private readonly Dictionary<string, RecordType> _recordTypes = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _typeDefinitions = [];
        private readonly Dictionary<string, Routine> _routines = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<string>> _routineGlobalReferences = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _threadRoutines = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _routinePrototypes = [];
        private readonly StringBuilder _routineDefinitions = new();
        private readonly HashSet<string> _requiredHeaders = new(StringComparer.Ordinal);
        private StringBuilder _body = new();
        private string? _currentFunctionName;
        private string? _currentFunctionReturnType;
        private string? _currentRoutineName;
        private int _position;
        private int _indent = 1;
        private int _temporaryIndex;
        private bool _usesConcat;
        private bool _usesPi;

        public Translator(string source)
        {
            _source = source;
            Scan();
        }

        public string Translate()
        {
            if (MatchWord("program"))
            {
                Consume(TokenKind.Identifier, "Expected a program name after PROGRAM.");
                ConsumeSymbol(";", "Expected ';' after the program heading.");
            }
            ParseConstants();
            ParseTypes();
            ParseVariables();
            _globalVariables = _variables.ToList();
            ParseRoutines();
            ConsumeWord("begin", "Expected BEGIN to start the program body.");
            ParseStatementList("end");
            ConsumeWord("end", "Expected END to close the program body.");
            ConsumeSymbol(".", "Expected '.' after the program's final END.");
            if (Current.Kind != TokenKind.End) Error("Unexpected text after the final period.", Current);
            foreach (string workerName in _threadRoutines)
                if (_routineGlobalReferences.TryGetValue(workerName, out HashSet<string>? references) && references.Count > 0)
                    throw new LanguageSyntaxException(new LanguageDiagnostic($"Thread worker '{workerName}' cannot reference program-global variable(s): {string.Join(", ", references)}. Declare worker state in its local VAR section and communicate through ThreadPostEvent.", 1, 1));

            var output = new StringBuilder();
            output.AppendLine("/* Generated by the KatjeCompiler Classic Pascal translator. */");
            _requiredHeaders.Add("stdlib.h");
            foreach (string header in new[] { "stdio.h", "stdlib.h", "errno.h", "string.h", "stdint.h" })
                if (_requiredHeaders.Contains(header)) output.AppendLine($"#include <{header}>");
            if (_usesPi) output.AppendLine("#define PASCAL_PI 3.14159265358979323846");
            foreach (string typeDefinition in _typeDefinitions) output.AppendLine(typeDefinition);
            foreach (string constantDefinition in _constantDefinitions) output.AppendLine(constantDefinition);
            foreach (Variable variable in _variables)
                output.AppendLine(variable.IsString ? $"static char {variable.Name}[1024] = {{0}};" : variable.RecordTypeName is not null
                    ? $"static {variable.Type} {variable.Name} = {{0}};" : $"static {variable.Type} {variable.Name} = 0;");
            if (_usesConcat)
            {
                output.AppendLine("static char __pascal_concat_buffers[16][4096];");
                output.AppendLine("static unsigned __pascal_concat_index;");
                output.AppendLine("static const char *__pascal_concat(const char *a, const char *b) {");
                output.AppendLine("    char *buffer = __pascal_concat_buffers[__pascal_concat_index++ % 16];");
                output.AppendLine("    snprintf(buffer, sizeof __pascal_concat_buffers[0], \"%s%s\", a, b);");
                output.AppendLine("    return buffer;");
                output.AppendLine("}");
            }
            foreach (string prototype in _routinePrototypes) output.AppendLine(prototype);
            output.Append(_routineDefinitions);
            output.AppendLine("int main(void) {");
            output.Append(_body);
            output.AppendLine("    return EXIT_SUCCESS;");
            output.AppendLine("}");
            return output.ToString();
        }

        private void ParseConstants()
        {
            if (!MatchWord("const")) return;
            while (Current.Kind == TokenKind.Identifier && !IsWord("type") && !IsWord("var") && !IsWord("procedure") && !IsWord("function") && !IsWord("begin"))
            {
                Token name = Advance();
                if (!_constants.TryAdd(name.Text, name.Text)) Error($"Duplicate constant '{name.Text}'.", name);
                ConsumeSymbol("=", "Expected '=' in constant declaration.");
                Expression value = ParseExpression();
                ConsumeSymbol(";", "Expected ';' after constant declaration.");
                string declaration = value.IsString ? $"static const char *{name.Text} = {value.Code};" : $"static const double {name.Text} = {value.Code};";
                _constantDefinitions.Add(declaration);
            }
        }

        private void ParseVariables()
        {
            if (!MatchWord("var")) return;
            while (Current.Kind == TokenKind.Identifier && !IsWord("begin") && !IsWord("procedure") && !IsWord("function"))
            {
                var names = new List<Token> { Advance() };
                while (MatchSymbol(",")) names.Add(Consume(TokenKind.Identifier, "Expected a variable name after ','."));
                ConsumeSymbol(":", "Expected ':' before the variable type.");
                Token typeToken = Consume(TokenKind.Identifier, "Expected a supported variable type.");
                string type = ParseType(typeToken);
                ConsumeSymbol(";", "Expected ';' after variable declaration.");
                foreach (Token name in names)
                {
                    if (!_variableNames.Add(name.Text)) Error($"Duplicate variable '{name.Text}'.", name);
                    string? recordTypeName = _recordTypes.Values.FirstOrDefault(record => record.Name == type)?.Name;
                    _variables.Add(new Variable(name.Text, type, type == "string", recordTypeName));
                }
            }
        }

        private void ParseTypes()
        {
            if (!MatchWord("type")) return;
            DatabaseOptions? pendingDatabase = null;
            while ((Current.Kind == TokenKind.Identifier && !IsWord("var") && !IsWord("procedure") && !IsWord("function") && !IsWord("begin")) || Current.Kind == TokenKind.Directive)
            {
                if (Current.Kind == TokenKind.Directive)
                {
                    pendingDatabase = ParseDatabaseOptions(Advance());
                    continue;
                }
                Token typeName = Advance();
                if (_recordTypes.ContainsKey(typeName.Text)) Error($"Duplicate type '{typeName.Text}'.", typeName);
                ConsumeSymbol("=", "Expected '=' in type declaration.");
                ConsumeWord("record", "Only RECORD type declarations are supported.");
                var fields = new Dictionary<string, Variable>(StringComparer.OrdinalIgnoreCase);
                var definitions = new List<string>();
                while (!IsWord("end") && Current.Kind != TokenKind.End)
                {
                    var names = new List<Token> { Consume(TokenKind.Identifier, "Expected a record field name.") };
                    while (MatchSymbol(",")) names.Add(Consume(TokenKind.Identifier, "Expected a field name after ','."));
                    ConsumeSymbol(":", "Expected ':' before the record field type.");
                    Token fieldTypeToken = Consume(TokenKind.Identifier, "Expected a supported record field type.");
                    string fieldType = ParseType(fieldTypeToken);
                    foreach (Token fieldName in names)
                    {
                        if (!fields.TryAdd(fieldName.Text, new Variable(fieldName.Text, fieldType, fieldType == "string")))
                            Error($"Duplicate record field '{fieldName.Text}'.", fieldName);
                        definitions.Add(fieldType == "string" ? $"char {fieldName.Text}[1024];" : $"{fieldType} {fieldName.Text};");
                    }
                    ConsumeSymbol(";", "Expected ';' after record field declaration.");
                }
                ConsumeWord("end", "Expected END to close the record type.");
                ConsumeSymbol(";", "Expected ';' after record type declaration.");
                string cType = "pascal_type_" + typeName.Text.ToLowerInvariant();
                if (pendingDatabase is { PrimaryKey: not null } database && !fields.ContainsKey(database.PrimaryKey))
                    Error($"Database primary-key field '{database.PrimaryKey}' is not declared in record '{typeName.Text}'.", typeName);
                if (pendingDatabase is { ForeignKeyField: not null } relation && !fields.ContainsKey(relation.ForeignKeyField))
                    Error($"Database foreign-key field '{relation.ForeignKeyField}' is not declared in record '{typeName.Text}'.", typeName);
                _recordTypes.Add(typeName.Text, new RecordType(typeName.Text, cType, fields, pendingDatabase));
                _typeDefinitions.Add($"typedef struct {{ {string.Join(" ", definitions)} }} {cType};");
                pendingDatabase = null;
            }
        }

        private static DatabaseOptions ParseDatabaseOptions(Token directive)
        {
            Match options = Regex.Match(directive.Text,
                @"^DATABASE\s+TABLE=(?<table>[A-Z_][A-Z0-9_]*)(?:\s+PRIMARYKEY=(?<pk>[A-Z][A-Z0-9_]*))?(?:\s+FOREIGNKEY=(?<fk>[A-Z][A-Z0-9_]*)\s+REFERENCES=(?<tableRef>[A-Z_][A-Z0-9_]*)\((?<columnRef>[A-Z][A-Z0-9_]*)\))?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!options.Success)
                throw ErrorException("Use {$DATABASE TABLE=name [PRIMARYKEY=field] [FOREIGNKEY=field REFERENCES=table(column)]} immediately before a RECORD type.", directive);
            string? Option(string name) => options.Groups[name].Success ? options.Groups[name].Value : null;
            return new DatabaseOptions(options.Groups["table"].Value, Option("pk"), Option("fk"), Option("tableRef"), Option("columnRef"));
        }

        private static string CreateTableSql(RecordType record)
        {
            if (record.Database is not { } database) throw new InvalidOperationException("The record is not marked as a database table.");
            var columns = record.Fields.Values.Select(field => $"\"{field.Name}\" {SqlType(field.Type)}").ToList();
            if (database.PrimaryKey is { } primaryKey) columns.Add($"PRIMARY KEY(\"{primaryKey}\")");
            if (database.ForeignKeyField is { } foreignKey)
                columns.Add($"FOREIGN KEY(\"{foreignKey}\") REFERENCES \"{database.ReferencedTable}\"(\"{database.ReferencedColumn}\")");
            return $"CREATE TABLE IF NOT EXISTS \"{database.TableName}\" ({string.Join(", ", columns)});";

            static string SqlType(string type) => type switch
            {
                "string" or "char" => "TEXT",
                "float" or "double" => "REAL",
                _ => "INTEGER"
            };
        }

        private string SqliteOpenExpression(string path)
        {
            string open = $"rb_sqlite_open({path})";
            foreach (RecordType record in _recordTypes.Values.Where(record => record.Database is not null))
                open = $"(({open}) && rb_sqlite_exec({CString(CreateTableSql(record))}) == SQLITE_OK)";
            return open;
        }

        private string ParseType(Token typeToken)
        {
            string basicType = typeToken.Text.ToLowerInvariant() switch
            {
                "integer" => "int",
                "shortint" => "int8_t",
                "smallint" => "int16_t",
                "longint" => "int32_t",
                "int64" or "integer64" => "int64_t",
                "byte" => "uint8_t",
                "word" => "uint16_t",
                "cardinal" or "longword" => "uint32_t",
                "qword" or "uint64" => "uint64_t",
                "single" => "float",
                "real" or "double" or "extended" => "double",
                "boolean" => "int",
                "char" => "char",
                "string" => "string",
                _ => string.Empty
            };
            if (basicType.Length > 0)
            {
                if (basicType.EndsWith("_t", StringComparison.Ordinal)) _requiredHeaders.Add("stdint.h");
                return basicType;
            }
            return _recordTypes.TryGetValue(typeToken.Text, out RecordType? record)
                ? record.Name
                : throw ErrorException($"Unsupported Pascal type '{typeToken.Text}'. Supported types are integer, real, double, boolean, char, string, and declared record types.", typeToken);
        }

        private void ParseRoutines()
        {
            while (IsWord("procedure") || IsWord("function"))
            {
                bool isProcedure = MatchWord("procedure");
                if (!isProcedure) ConsumeWord("function", "Expected FUNCTION or PROCEDURE.");
                Token name = Consume(TokenKind.Identifier, "Expected a routine name.");
                var parameters = new List<Variable>();
                var parameterDeclarations = new List<string>();
                if (MatchSymbol("("))
                {
                    while (!CheckSymbol(")"))
                    {
                        var names = new List<Token> { Consume(TokenKind.Identifier, "Expected a parameter name.") };
                        while (MatchSymbol(",")) names.Add(Consume(TokenKind.Identifier, "Expected a parameter name after ','."));
                        ConsumeSymbol(":", "Expected ':' before a parameter type.");
                        Token typeToken = Consume(TokenKind.Identifier, "Expected a supported parameter type.");
                        string type = ParseType(typeToken);
                        foreach (Token parameter in names)
                        {
                            if (parameters.Any(item => item.Name.Equals(parameter.Text, StringComparison.OrdinalIgnoreCase)))
                                Error($"Duplicate parameter '{parameter.Text}'.", parameter);
                            string? recordTypeName = _recordTypes.Values.FirstOrDefault(record => record.Name == type)?.Name;
                            parameters.Add(new Variable(parameter.Text, type, type == "string", recordTypeName));
                            parameterDeclarations.Add(type == "string" ? $"char *{parameter.Text}" : $"{type} {parameter.Text}");
                        }
                        if (!MatchSymbol(";")) break;
                    }
                    ConsumeSymbol(")", "Expected ')' after routine parameters.");
                }
                string returnType = "void";
                if (!isProcedure)
                {
                    ConsumeSymbol(":", "Expected ':' before the function result type.");
                    returnType = ParseType(Consume(TokenKind.Identifier, "Expected a supported function result type."));
                    if (returnType == "string" || _recordTypes.Values.Any(record => record.Name == returnType))
                        Error("Function results must use a supported scalar type.", name);
                }
                ConsumeSymbol(";", "Expected ';' after the routine heading.");
                string key = name.Text.ToLowerInvariant();
                if (_routines.ContainsKey(key)) Error($"Duplicate routine '{name.Text}'.", name);
                var routine = new Routine(name.Text, isProcedure, returnType, parameters);
                _routines.Add(key, routine);
                _routineGlobalReferences.Add(name.Text, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                string cName = RoutineName(name.Text);
                string signature = $"static {returnType} {cName}({(parameterDeclarations.Count == 0 ? "void" : string.Join(", ", parameterDeclarations))})";
                _routinePrototypes.Add(signature + ";");

                List<Variable> previousVariables = _variables;
                HashSet<string> previousNames = _variableNames;
                StringBuilder previousBody = _body;
                string? previousFunction = _currentFunctionName;
                string? previousReturnType = _currentFunctionReturnType;
                string? previousRoutine = _currentRoutineName;
                _variables = parameters.ToList();
                _variableNames = parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                _body = new StringBuilder();
                _currentFunctionName = isProcedure ? null : name.Text;
                _currentFunctionReturnType = isProcedure ? null : returnType;
                _currentRoutineName = name.Text;
                ParseVariables();
                string localDeclarations = string.Concat(_variables.Skip(parameters.Count).Select(variable => "    " + (variable.IsString
                    ? $"char {variable.Name}[1024] = {{0}};" : variable.RecordTypeName is not null
                        ? $"{variable.Type} {variable.Name} = {{0}};" : $"{variable.Type} {variable.Name} = 0;") + Environment.NewLine));
                ConsumeWord("begin", "Expected BEGIN to start the routine body.");
                ParseStatementList("end");
                ConsumeWord("end", "Expected END to close the routine body.");
                ConsumeSymbol(";", "Expected ';' after routine END.");
                var definition = new StringBuilder(signature).AppendLine(" {").Append(localDeclarations).Append(_body);
                definition.AppendLine(isProcedure ? "    return;" : $"    return ({returnType})0;");
                definition.AppendLine("}");
                _routineDefinitions.AppendLine(definition.ToString());
                _variables = previousVariables;
                _variableNames = previousNames;
                _body = previousBody;
                _currentFunctionName = previousFunction;
                _currentFunctionReturnType = previousReturnType;
                _currentRoutineName = previousRoutine;
            }
        }

        private static string RoutineName(string name) => "pascal_" + name.ToLowerInvariant();

        private void ParseStatementList(string terminator)
        {
            while (!IsWord(terminator) && Current.Kind != TokenKind.End)
            {
                ParseStatement();
                if (MatchSymbol(";")) continue;
                if (!IsWord(terminator) && !IsWord("else") && !IsWord("until"))
                    Error("Expected ';' between statements.", Current);
            }
        }

        private void ParseStatement()
        {
            if (MatchWord("begin"))
            {
                ParseStatementList("end");
                ConsumeWord("end", "Expected END to close the compound statement.");
                return;
            }
            if (MatchWord("write")) { ParseWrite(newLine: false); return; }
            if (MatchWord("writeln")) { ParseWrite(newLine: true); return; }
            if (MatchWord("read")) { ParseRead(newLine: false); return; }
            if (MatchWord("readln")) { ParseRead(newLine: true); return; }
            if (MatchWord("halt") || MatchWord("exit")) { ParseProcessExit(); return; }
            if (MatchWord("if")) { ParseIf(); return; }
            if (MatchWord("while")) { ParseWhile(); return; }
            if (MatchWord("repeat")) { ParseRepeat(); return; }
            if (MatchWord("for")) { ParseFor(); return; }
            if (Current.Kind == TokenKind.Identifier && _routines.TryGetValue(Current.Text, out Routine? routine) && routine.IsProcedure &&
                (Peek(1).Text == "(" || Peek(1).Text is ";" or "end" or "else" or "until"))
            {
                Token callName = Advance();
                IReadOnlyList<Expression> arguments = [];
                if (MatchSymbol("(")) arguments = ParseCallArguments();
                ValidateArguments(callName, routine, arguments);
                Line($"{RoutineName(callName.Text)}({string.Join(", ", arguments.Select(argument => argument.Code))});");
                return;
            }
            if (Current.Kind == TokenKind.Identifier && Peek(1).Text == "(")
            {
                Expression call = ParseExpression();
                Line($"(void)({call.Code});");
                return;
            }
            if (Current.Kind == TokenKind.Identifier) { ParseAssignment(); return; }
            Error("Unsupported or unexpected Pascal statement.", Current);
        }

        private void ParseProcessExit()
        {
            Expression code = new("EXIT_SUCCESS");
            if (MatchSymbol("("))
            {
                code = ParseExpression();
                if (code.IsString) Error("A process exit code must be numeric.", Previous);
                ConsumeSymbol(")", "Expected ')' after the process exit code.");
            }
            Line($"exit((int)({code.Code}));");
        }

        private void ParseAssignment()
        {
            Token name = Advance();
            if (_currentFunctionName is not null && name.Text.Equals(_currentFunctionName, StringComparison.OrdinalIgnoreCase))
            {
                ConsumeSymbol(":=", "Expected ':=' in function result assignment.");
                Expression result = ParseExpression();
                if (result.IsString) Error("String function results are not supported.", name);
                Line($"return ({_currentFunctionReturnType})({result.Code});");
                return;
            }
            Variable variable = FindVariable(name);
            TrackGlobalReference(variable);
            string targetName = variable.Name;
            string targetType = variable.Type;
            bool targetIsString = variable.IsString;
            if (MatchSymbol("."))
            {
                Token fieldName = Consume(TokenKind.Identifier, "Expected a record field name after '.'.");
                RecordType? recordType = variable.RecordTypeName is null ? null : _recordTypes.Values.FirstOrDefault(record => record.Name == variable.RecordTypeName);
                if (recordType is null) Error($"Variable '{name.Text}' is not a record.", name);
                if (!recordType!.Fields.TryGetValue(fieldName.Text, out Variable? field)) Error($"Record type has no field '{fieldName.Text}'.", fieldName);
                targetName += "." + fieldName.Text;
                targetType = field!.Type;
                targetIsString = field!.IsString;
            }
            if (MatchSymbol("=")) Error("Pascal assignments use ':=', not '='.", Previous);
            ConsumeSymbol(":=", "Expected ':=' in assignment.");
            Expression value = ParseExpression();
            if (targetIsString)
            {
                if (!value.IsString) Error("String variables can only be assigned string expressions.", name);
                _requiredHeaders.Add("stdio.h");
                Line($"snprintf({targetName}, sizeof {targetName}, \"%s\", {value.Code});");
            }
            else Line($"{targetName} = ({targetType})({value.Code});");
        }

        private void ParseWrite(bool newLine)
        {
            if (MatchSymbol("("))
            {
                if (!CheckSymbol(")"))
                {
                    do
                    {
                        Expression value = ParseExpression();
                        if (MatchSymbol(":"))
                        {
                            Expression width = ParseExpression();
                            if (width.IsString) Error("A Pascal output field width must be numeric.", Previous);
                            Expression? precision = null;
                            if (MatchSymbol(":"))
                            {
                                precision = ParseExpression();
                                if (precision.Value.IsString) Error("A Pascal output precision must be numeric.", Previous);
                                if (value.IsString) Error("A precision specifier can only be used with a numeric output value.", Previous);
                            }
                            EmitFormattedOutput(value, width, precision);
                        }
                        else
                        {
                            Line(value.IsString
                                ? $"rb_console_write_text({value.Code});"
                                : $"rb_console_write_number((double)({value.Code}));");
                        }
                    } while (MatchSymbol(","));
                }
                ConsumeSymbol(")", "Expected ')' after output values.");
            }
            if (newLine) Line("rb_console_newline();");
        }

        private void EmitFormattedOutput(Expression value, Expression width, Expression? precision)
        {
            int index = _temporaryIndex++;
            string widthName = $"__pascal_width_{index}";
            string lengthName = $"__pascal_length_{index}";
            string bufferName = $"__pascal_output_{index}";
            string format = value.IsString ? "%*s" : precision.HasValue ? "%*.*f" : "%*g";
            _requiredHeaders.Add("stdio.h");
            string arguments = value.IsString
                ? $"{widthName}, {value.Code}"
                : precision.HasValue
                    ? $"{widthName}, __pascal_precision_{index}, (double)({value.Code})"
                    : $"{widthName}, (double)({value.Code})";
            Line("{");
            _indent++;
            Line($"int {widthName} = (int)({width.Code});");
            if (precision is Expression digits)
                Line($"int __pascal_precision_{index} = (int)({digits.Code});");
            Line($"char {bufferName}[64];");
            Line($"int {lengthName} = snprintf({bufferName}, sizeof {bufferName}, \"{format}\", {arguments});");
            Line($"if ({lengthName} < 0 || (size_t){lengthName} >= sizeof {bufferName}) exit(EXIT_FAILURE);");
            Line($"rb_console_write_text({bufferName});");
            _indent--;
            Line("}");
        }

        private void ParseRead(bool newLine)
        {
            ConsumeSymbol("(", "Expected '(' before input variables.");
            do
            {
                Token name = Consume(TokenKind.Identifier, "Expected a variable to read.");
                Variable variable = FindVariable(name);
                string targetName = variable.Name;
                string targetType = variable.Type;
                bool targetIsString = variable.IsString;
                if (MatchSymbol("."))
                {
                    Token fieldName = Consume(TokenKind.Identifier, "Expected a record field name after '.'.");
                    RecordType? recordType = variable.RecordTypeName is null ? null : _recordTypes.Values.FirstOrDefault(record => record.Name == variable.RecordTypeName);
                    if (recordType is null) Error($"Variable '{name.Text}' is not a record.", name);
                    if (!recordType!.Fields.TryGetValue(fieldName.Text, out Variable? field)) Error($"Record type has no field '{fieldName.Text}'.", fieldName);
                    targetName += "." + fieldName.Text;
                    targetType = field!.Type;
                    targetIsString = field!.IsString;
                }
                int inputIndex = _temporaryIndex++;
                string token = $"__pascal_input_{inputIndex}";
                Line("{");
                Line($"char {token}[1024];");
                Line($"if (!rb_console_read_token({token}, sizeof {token})) exit(EXIT_FAILURE);");
                if (targetIsString)
                {
                    _requiredHeaders.Add("stdio.h");
                    Line($"snprintf({targetName}, sizeof {targetName}, \"%s\", {token});");
                }
                else if (targetType == "char") Line($"{targetName} = {token}[0];");
                else
                {
                    _requiredHeaders.Add("stdlib.h");
                    _requiredHeaders.Add("errno.h");
                    string number = $"__pascal_number_{inputIndex}";
                    string end = $"__pascal_end_{inputIndex}";
                    Line($"char *{end} = NULL;");
                    Line("errno = 0;");
                    Line($"double {number} = strtod({token}, &{end});");
                    Line($"if ({end} == {token} || *{end} != 0 || errno == ERANGE) exit(EXIT_FAILURE);");
                    Line($"{targetName} = ({targetType}){number};");
                }
                Line("}");
            } while (MatchSymbol(","));
            ConsumeSymbol(")", "Expected ')' after input variables.");
            if (newLine) Line("rb_console_discard_line();");
        }

        private void ParseIf()
        {
            Expression condition = ParseExpression();
            ConsumeWord("then", "Expected THEN after IF condition.");
            Line($"if ({ConditionCode(condition)}) {{");
            _indent++;
            ParseStatement();
            _indent--;
            if (MatchWord("else"))
            {
                Line("} else {");
                _indent++;
                ParseStatement();
                _indent--;
            }
            Line("}");
        }

        private void ParseWhile()
        {
            Expression condition = ParseExpression();
            ConsumeWord("do", "Expected DO after WHILE condition.");
            Line($"while ({ConditionCode(condition)}) {{");
            _indent++;
            ParseStatement();
            _indent--;
            Line("}");
        }

        private void ParseRepeat()
        {
            Line("do {");
            _indent++;
            ParseStatementList("until");
            ConsumeWord("until", "Expected UNTIL after REPEAT body.");
            Expression condition = ParseExpression();
            _indent--;
            Line($"}} while (!({ConditionCode(condition)}));");
        }

        private static string ConditionCode(Expression condition)
        {
            string code = condition.Code.Trim();
            while (HasRedundantOuterParentheses(code)) code = code[1..^1].Trim();
            return code;
        }

        private static bool HasRedundantOuterParentheses(string code)
        {
            if (code.Length < 2 || code[0] != '(' || code[^1] != ')') return false;
            int depth = 0;
            char quote = '\0';
            bool escaped = false;
            for (int index = 0; index < code.Length; index++)
            {
                char current = code[index];
                if (quote != '\0')
                {
                    if (escaped) escaped = false;
                    else if (current == '\\') escaped = true;
                    else if (current == quote) quote = '\0';
                    continue;
                }
                if (current is '\"' or '\'') { quote = current; continue; }
                if (current == '(') depth++;
                else if (current == ')' && --depth == 0 && index < code.Length - 1) return false;
            }
            return depth == 0;
        }

        private void ParseFor()
        {
            Token name = Consume(TokenKind.Identifier, "Expected a loop variable after FOR.");
            Variable variable = FindVariable(name);
            if (variable.Type is not ("int" or "int8_t" or "int16_t" or "int32_t" or "int64_t" or "uint8_t" or "uint16_t" or "uint32_t" or "uint64_t"))
                Error("A counted-loop variable must be an integer.", name);
            ConsumeSymbol(":=", "Expected ':=' after FOR variable.");
            Expression start = ParseExpression();
            bool descending = MatchWord("downto");
            if (!descending) ConsumeWord("to", "Expected TO or DOWNTO after the starting value.");
            Expression finish = ParseExpression();
            ConsumeWord("do", "Expected DO before the loop body.");
            string compare = descending ? ">=" : "<=";
            string step = descending ? "--" : "++";
            string limit = $"__pascal_limit_{_temporaryIndex++}";
            Line("{");
            _indent++;
            Line($"{variable.Type} {limit} = ({variable.Type})({finish.Code});");
            Line($"for ({variable.Name} = (int)({start.Code}); {variable.Name} {compare} {limit}; {step}{variable.Name}) {{");
            _indent++;
            ParseStatement();
            _indent--;
            Line("}");
            _indent--;
            Line("}");
        }

        private Expression ParseExpression(int minimumPrecedence = 0)
        {
            Expression left = ParsePrefix();
            while (TryBinaryOperator(Current, out string op, out int precedence) && precedence >= minimumPrecedence)
            {
                Token operation = Advance();
                Expression right = ParseExpression(op == "^" ? precedence : precedence + 1);
                string cOperator = op switch { "=" => "==", "<>" => "!=", "and" => "&&", "or" => "||", "div" => "/", "mod" => "%", "^" => "^", _ => op };
                bool isString = op == "+" && (left.IsString || right.IsString);
                if (op == "^") left = new Expression($"rb_math_power((double)({left.Code}), (double)({right.Code}))");
                else if (isString)
                {
                    _usesConcat = true;
                    _requiredHeaders.Add("stdio.h");
                    left = new Expression($"__pascal_concat({left.Code}, {right.Code})", true);
                }
                else if ((op is "=" or "<>") && (left.IsString || right.IsString))
                {
                    _requiredHeaders.Add("string.h");
                    left = new Expression($"(strcmp({left.Code}, {right.Code}) {cOperator} 0)");
                }
                else if (left.IsString || right.IsString)
                    Error("String expressions support concatenation and equality comparisons only.", operation);
                else left = new Expression($"({left.Code} {cOperator} {right.Code})");
                if (operation.Kind == TokenKind.End) Error("Invalid binary operator.", operation);
            }
            return left;
        }

        private Expression ParsePrefix()
        {
            if (MatchSymbol("+")) return new Expression($"(+{ParseExpression(7).Code})");
            if (MatchSymbol("-")) return new Expression($"(-{ParseExpression(7).Code})");
            if (MatchWord("not")) return new Expression($"(!{ParseExpression(7).Code})");
            if (MatchSymbol("("))
            {
                Expression value = ParseExpression();
                ConsumeSymbol(")", "Expected ')' after expression.");
                return new Expression($"({value.Code})", value.IsString);
            }
            if (Current.Kind == TokenKind.Number) return new Expression(Advance().Text);
            if (Current.Kind == TokenKind.String) return new Expression(CString(Advance().Text), true);
            Token identifier = Consume(TokenKind.Identifier, "Expected a value or expression.");
            string lower = identifier.Text.ToLowerInvariant();
            if (lower is "true" or "false") return new Expression(lower == "true" ? "1" : "0");
            if (lower is "exit_success" or "exit_failure") return new Expression(lower == "exit_success" ? "EXIT_SUCCESS" : "EXIT_FAILURE");
            if (lower == "pi")
            {
                _usesPi = true;
                return new Expression("PASCAL_PI");
            }
            if (TryRuntimeConstant(identifier.Text) is { } runtimeConstant) return new Expression(runtimeConstant);
            if (_routines.TryGetValue(identifier.Text, out Routine? handler) && handler.IsProcedure && handler.Parameters.Count == 0)
                return new Expression(RoutineName(handler.Name), IsRoutine: true);
            if (MatchSymbol("("))
            {
                IReadOnlyList<Expression> arguments = ParseCallArguments();
                return TranslateFunction(identifier, arguments);
            }
            if (_constants.TryGetValue(identifier.Text, out string? constantName)) return new Expression(constantName, false);
            Variable variable = FindVariable(identifier);
            TrackGlobalReference(variable);
            string valueName = variable.Name;
            bool isString = variable.IsString;
            if (MatchSymbol("."))
            {
                Token fieldName = Consume(TokenKind.Identifier, "Expected a record field name after '.'.");
                RecordType? recordType = variable.RecordTypeName is null ? null : _recordTypes.Values.FirstOrDefault(record => record.Name == variable.RecordTypeName);
                if (recordType is null) Error($"Variable '{identifier.Text}' is not a record.", identifier);
                if (!recordType!.Fields.TryGetValue(fieldName.Text, out Variable? field)) Error($"Record type has no field '{fieldName.Text}'.", fieldName);
                valueName += "." + field!.Name;
                isString = field!.IsString;
            }
            return new Expression(valueName, isString);
        }

        private static string? TryRuntimeConstant(string name) => name.ToUpperInvariant() switch
            {
                "EVENT_SYSTEM_QUIT" => "1", "EVENT_SYSTEM_WINDOW_CLOSE" => "2", "EVENT_SYSTEM_FOCUS_GAINED" => "3", "EVENT_SYSTEM_FOCUS_LOST" => "4", "EVENT_SYSTEM_RESIZED" => "5",
                "EVENT_KEY_PRESSED" => "100", "EVENT_KEY_RELEASED" => "101", "EVENT_TEXT_INPUT" => "102", "EVENT_MOUSE_MOVED" => "200", "EVENT_MOUSE_BUTTON_PRESSED" => "201", "EVENT_MOUSE_BUTTON_RELEASED" => "202", "EVENT_MOUSE_WHEEL" => "203",
                "KEYBOARD_KEY_BACKSPACE" => "8", "KEYBOARD_KEY_TAB" => "9", "KEYBOARD_KEY_ENTER" => "13", "KEYBOARD_KEY_ESCAPE" => "27", "KEYBOARD_KEY_SPACE" => "32",
                "KEYBOARD_KEY_LEFT" => "1073741904", "KEYBOARD_KEY_RIGHT" => "1073741903", "KEYBOARD_KEY_UP" => "1073741906", "KEYBOARD_KEY_DOWN" => "1073741905",
                "MOUSE_BUTTON_LEFT" => "1", "MOUSE_BUTTON_MIDDLE" => "2", "MOUSE_BUTTON_RIGHT" => "3",
                "NETWORK_TCP" => "1", "NETWORK_UDP" => "2", "NETWORK_EVENT_CONNECTED" => "1", "NETWORK_EVENT_DATA" => "2", "NETWORK_EVENT_DISCONNECTED" => "3",
                "STAT_NORMAL" => "1", "STAT_BINOMIAL" => "2", "STAT_POISSON" => "3",
                "HANDLE_STRING_STRING" => "1", "HANDLE_STRING_INTEGER" => "2", "HANDLE_INTEGER_STRING" => "3", "HANDLE_INTEGER_INTEGER" => "4",
                "SERIAL_EVENT_DATA" => "1",
                "DISK_ATTRIBUTE_DIRECTORY" => "1", "DISK_ATTRIBUTE_HIDDEN" => "2", "DISK_ATTRIBUTE_READ_ONLY" => "4", "DISK_ATTRIBUTE_FILE" => "8",
                "SERIAL_DEFAULT_BAUD" => "9600", "SERIAL_FAST_BAUD" => "115200",
                "SQLITE_OK" => "SQLITE_OK", "SQLITE_ROW" => "SQLITE_ROW", "SQLITE_DONE" => "SQLITE_DONE",
                _ => null
            };

        private Expression MarkThreadRoutine(Expression worker, Token function)
        {
            string routineName = _routines.Values.Single(routine => RoutineName(routine.Name) == worker.Code).Name;
            _threadRoutines.Add(routineName);
            return new Expression($"rb_thread_start({worker.Code})");
        }

        private Expression TranslateFunction(Token function, IReadOnlyList<Expression> args)
        {
            string name = function.Text.ToLowerInvariant();
            string[] values = args.Select(argument => argument.Code).ToArray();
            string Arg(int index) => values.ElementAtOrDefault(index) ?? throw new LanguageSyntaxException(new LanguageDiagnostic($"Function '{function.Text}' is missing an argument.", function.Line, function.Column));
            string StringArg(int index) => args.ElementAtOrDefault(index) is Expression expression && expression.IsString
                ? expression.Code
                : throw new LanguageSyntaxException(new LanguageDiagnostic($"Function '{function.Text}' requires a string argument at position {index + 1}.", function.Line, function.Column));
            if (TryTranslateStatisticFunction(function, args, out Expression statisticCall)) return statisticCall;
            if (TryTranslateHandleFunction(function, args, out Expression handleCall)) return handleCall;
            return name switch
            {
                "sin" or "cos" or "tan" or "atan" or "arctan" or "asin" or "arcsin" or "acos" or "arccos" or "sqrt" or "log" or "log10" or "ln" or "exp" or "fabs" or "floor" or "ceil" or "round" or "trunc" or "abs" when args.Count == 1 => new Expression(name switch
                {
                    "sin" => $"rb_math_sin({Arg(0)})",
                    "cos" => $"rb_math_cos({Arg(0)})",
                    "tan" => $"rb_math_tan({Arg(0)})",
                    "arctan" or "atan" => $"rb_math_atan({Arg(0)})",
                    "arcsin" or "asin" => $"rb_math_asin({Arg(0)})",
                    "arccos" or "acos" => $"rb_math_acos({Arg(0)})",
                    "sqrt" => $"rb_math_sqrt({Arg(0)})",
                    "ln" or "log" => $"rb_math_ln({Arg(0)})",
                    "log10" => $"rb_math_log10({Arg(0)})",
                    "exp" => $"rb_math_exp({Arg(0)})",
                    "fabs" or "abs" => $"rb_math_abs({Arg(0)})",
                    "floor" => $"rb_math_floor({Arg(0)})",
                    "ceil" => $"rb_math_ceil({Arg(0)})",
                    "round" => $"rb_math_round({Arg(0)})",
                    "trunc" => $"rb_math_trunc({Arg(0)})",
                    _ => throw new UnreachableException()
                }),
                "sqr" when args.Count == 1 => new Expression($"rb_math_power({Arg(0)}, 2.0)"),
                "power" or "pow" when args.Count == 2 => new Expression($"rb_math_power({Arg(0)}, {Arg(1)})"),
                "randomseed" when args.Count == 1 => new Expression($"rb_random_seed((uint64_t)({Arg(0)}))"),
                "randomuint32" when args.Count == 0 => new Expression("rb_random_u32()"),
                "randomrange" when args.Count == 2 => new Expression($"rb_random_range((int32_t)({Arg(0)}), (int32_t)({Arg(1)}))"),
                "randomreal" when args.Count == 0 => new Expression("rb_random_real()"),
                "audiobeep" when args.Count == 3 => new Expression($"rb_audio_beep((int)({Arg(0)}), (int)({Arg(1)}), (int)({Arg(2)}))"),
                "audioplaymidi" when args.Count == 1 => new Expression($"rb_audio_play_midi({StringArg(0)})"),
                "audiomidibegin" when args.Count == 2 => new Expression($"rb_audio_midi_begin({StringArg(0)}, (int)({Arg(1)}))"),
                "audiomidinote" when args.Count == 5 => new Expression($"rb_audio_midi_note((int)({Arg(0)}), (int)({Arg(1)}), (int)({Arg(2)}), (int)({Arg(3)}), (int)({Arg(4)}))"),
                "audiomidisave" when args.Count == 0 => new Expression("rb_audio_midi_save()"),
                "audiomidicancel" when args.Count == 0 => new Expression("rb_audio_midi_cancel()"),
                "audioclose" when args.Count == 0 => new Expression("rb_audio_close()"),
                "graphicsmode" when args.Count == 2 => new Expression($"rb_graphics_mode((int)({Arg(0)}), (int)({Arg(1)}))"),
                "graphicsinit" when args.Count == 0 => new Expression("rb_graphics_init()"),
                "graphicsclear" when args.Count == 1 => new Expression($"rb_graphics_clear((uint32_t)({Arg(0)}))"),
                "graphicspalette" when args.Count == 4 => new Expression($"rb_graphics_set_palette((int)({Arg(0)}), (uint8_t)({Arg(1)}), (uint8_t)({Arg(2)}), (uint8_t)({Arg(3)}))"),
                "graphicspixel" when args.Count == 3 => new Expression($"rb_graphics_pixel((int)({Arg(0)}), (int)({Arg(1)}), (uint32_t)({Arg(2)}))"),
                "graphicsline" when args.Count == 5 => new Expression($"rb_graphics_line((int)({Arg(0)}), (int)({Arg(1)}), (int)({Arg(2)}), (int)({Arg(3)}), (uint32_t)({Arg(4)}))"),
                "graphicsdrawbmp" when args.Count == 3 => new Expression($"rb_graphics_draw_bmp({StringArg(0)}, (int)({Arg(1)}), (int)({Arg(2)}))"),
                "graphicspresent" when args.Count == 0 => new Expression("rb_graphics_present()"),
                "graphicswait" when args.Count == 0 => new Expression("rb_graphics_wait()"),
                "graphicsclose" when args.Count == 0 => new Expression("rb_graphics_close()"),
                "graphicssetorigin" when args.Count == 2 => new Expression($"rb_graphics_set_origin((int)({Arg(0)}), (int)({Arg(1)}))"),
                "graphicswidth" when args.Count == 0 => new Expression("rb_graphics_width()"),
                "graphicsheight" when args.Count == 0 => new Expression("rb_graphics_height()"),
                "graphicssavepng" when args.Count == 1 => new Expression($"rb_graphics_save_png({StringArg(0)})"),
                "graphicsoriginx" when args.Count == 0 => new Expression("rb_graphics_origin_x()"),
                "graphicsoriginy" when args.Count == 0 => new Expression("rb_graphics_origin_y()"),
                "sysinfoos" when args.Count == 0 => new Expression("rb_sysinfo_os_name()", true),
                "sysinfoosversion" when args.Count == 0 => new Expression("rb_sysinfo_os_version()", true),
                "sysinfohostname" when args.Count == 0 => new Expression("rb_sysinfo_host_name()", true),
                "sysinfocpucount" when args.Count == 0 => new Expression("rb_sysinfo_cpu_count()"),
                "sysinfototalmemory" when args.Count == 0 => new Expression("rb_sysinfo_total_memory()"),
                "sysinfoavailablememory" when args.Count == 0 => new Expression("rb_sysinfo_available_memory()"),
                "sysinfonetworkcount" when args.Count == 0 => new Expression("rb_sysinfo_network_count()"),
                "sysinfonetworkname" when args.Count == 1 => new Expression($"rb_sysinfo_network_name((int)({Arg(0)}))", true),
                "sysinfonetworkaddress" when args.Count == 1 => new Expression($"rb_sysinfo_network_address((int)({Arg(0)}))", true),
                "sysinfodiskcount" when args.Count == 0 => new Expression("rb_sysinfo_disk_count()"),
                "sysinfodiskroot" when args.Count == 1 => new Expression($"rb_sysinfo_disk_root((int)({Arg(0)}))", true),
                "sysinfodisktotalbytes" when args.Count == 1 => new Expression($"rb_sysinfo_disk_total_bytes((int)({Arg(0)}))"),
                "sysinfodiskfreebytes" when args.Count == 1 => new Expression($"rb_sysinfo_disk_free_bytes((int)({Arg(0)}))"),
                "diskrootcount" when args.Count == 0 => new Expression("rb_disk_root_count()"),
                "diskroot" when args.Count == 1 => new Expression($"rb_disk_root_at((int)({Arg(0)}))", true),
                "diskfindfirst" when args.Count == 3 => new Expression($"rb_disk_find_first({StringArg(0)}, {StringArg(1)}, (int)({Arg(2)}))"),
                "diskfindnext" when args.Count == 1 => new Expression($"rb_disk_find_next((int)({Arg(0)}))"),
                "diskfindname" when args.Count == 1 => new Expression($"rb_disk_find_name((int)({Arg(0)}))", true),
                "diskfindattributes" when args.Count == 1 => new Expression($"rb_disk_find_attributes((int)({Arg(0)}))"),
                "diskfindsize" when args.Count == 1 => new Expression($"rb_disk_find_size((int)({Arg(0)}))"),
                "diskfindclose" when args.Count == 1 => new Expression($"rb_disk_find_close((int)({Arg(0)}))"),
                "netopen" when args.Count == 3 => new Expression($"rb_network_open({StringArg(0)}, (int)({Arg(1)}), (int)({Arg(2)}))"),
                "netlisten" when args.Count == 1 => new Expression($"rb_network_listen((int)({Arg(0)}))"),
                "netaccept" when args.Count == 1 => new Expression($"rb_network_accept((int)({Arg(0)}))"),
                "nettimeout" when args.Count == 2 => new Expression($"rb_network_set_timeout((int)({Arg(0)}), (int)({Arg(1)}))"),
                "netwrite" when args.Count == 2 => new Expression($"rb_network_write((int)({Arg(0)}), {StringArg(1)})"),
                "netread" when args.Count == 2 => new Expression($"rb_network_read((int)({Arg(0)}), (int)({Arg(1)}))", true),
                "netclose" when args.Count == 1 => new Expression($"rb_network_close((int)({Arg(0)}))"),
                "neterror" when args.Count == 0 => new Expression("rb_network_last_error()"),
                "networkeventwatch" when args.Count == 1 => new Expression($"rb_network_event_watch((int)({Arg(0)}))"),
                "networkeventbind" when args.Count == 2 && args[1].IsRoutine => new Expression($"rb_network_event_bind((int)({Arg(0)}), {Arg(1)})"),
                "networkeventbind" when args.Count == 2 => throw new LanguageSyntaxException(new LanguageDiagnostic("NetworkEventBind requires the name of a parameterless procedure as its second argument.", function.Line, function.Column)),
                "networkeventbindline" when args.Count == 2 => new Expression($"rb_network_event_bind_line((int)({Arg(0)}), (int)({Arg(1)}))"),
                "networkeventunbind" when args.Count == 1 => new Expression($"rb_network_event_unbind((int)({Arg(0)}))"),
                "networkeventpoll" when args.Count == 1 => new Expression($"rb_network_event_poll((int)({Arg(0)}))"),
                "networkeventpollline" when args.Count == 1 => new Expression($"rb_network_event_poll_line((int)({Arg(0)}))"),
                "networkeventcurrentcode" when args.Count == 0 => new Expression("rb_network_event_current_code()"),
                "networkeventclient" when args.Count == 0 => new Expression("rb_network_event_current_client()"),
                "networkeventtext" when args.Count == 0 => new Expression("rb_network_event_current_text()", true),
                "serialportcount" when args.Count == 0 => new Expression("rb_serial_port_count()"),
                "serialport" when args.Count == 1 => new Expression($"rb_serial_port_name((int)({Arg(0)}))", true),
                "serialopen" when args.Count == 2 => new Expression($"rb_serial_open({StringArg(0)}, (int)({Arg(1)}))"),
                "serialtimeout" when args.Count == 2 => new Expression($"rb_serial_set_timeout((int)({Arg(0)}), (int)({Arg(1)}))"),
                "serialwrite" when args.Count == 2 => new Expression($"rb_serial_write((int)({Arg(0)}), {StringArg(1)})"),
                "serialread" when args.Count == 3 => new Expression($"rb_serial_read((int)({Arg(0)}), (int)({Arg(1)}), (int)({Arg(2)}))", true),
                "serialclose" when args.Count == 1 => new Expression($"rb_serial_close((int)({Arg(0)}))"),
                "serialerror" when args.Count == 0 => new Expression("rb_serial_last_error()"),
                "serialeventbind" when args.Count == 1 && args[0].IsRoutine => new Expression($"rb_serial_event_bind({Arg(0)})"),
                "serialeventbind" when args.Count == 1 => throw new LanguageSyntaxException(new LanguageDiagnostic("SerialEventBind requires the name of a parameterless procedure.", function.Line, function.Column)),
                "serialeventbindline" when args.Count == 1 => new Expression($"rb_serial_event_bind_line((int)({Arg(0)}))"),
                "serialeventunbind" when args.Count == 0 => new Expression("rb_serial_event_unbind()"),
                "serialeventpoll" when args.Count == 2 => new Expression($"rb_serial_event_poll((int)({Arg(0)}), (int)({Arg(1)}))"),
                "serialeventcurrenthandle" when args.Count == 0 => new Expression("rb_serial_event_current_handle()"),
                "serialeventtext" when args.Count == 0 => new Expression("rb_serial_event_current_text()", true),
                "threadstart" when args.Count == 1 && args[0].IsRoutine => MarkThreadRoutine(args[0], function),
                "threadstart" when args.Count == 1 => throw new LanguageSyntaxException(new LanguageDiagnostic("ThreadStart requires the name of a parameterless procedure.", function.Line, function.Column)),
                "threadjoin" when args.Count == 1 => new Expression($"rb_thread_join((int)({Arg(0)}))"),
                "threadisrunning" when args.Count == 1 => new Expression($"rb_thread_is_running((int)({Arg(0)}))"),
                "threadsetaffinity" when args.Count == 2 => new Expression($"rb_thread_set_affinity((int)({Arg(0)}), (int)({Arg(1)}))"),
                "threadcpucount" when args.Count == 0 => new Expression("rb_thread_cpu_count()"),
                "threadpostevent" when args.Count == 2 => new Expression($"rb_thread_post_event((int)({Arg(0)}), (int)({Arg(1)}))"),
                "threadpollevent" when args.Count == 0 => new Expression("rb_thread_poll_event()"),
                "threadeventcode" when args.Count == 0 => new Expression("rb_thread_event_code()"),
                "threadeventvalue" when args.Count == 0 => new Expression("rb_thread_event_value()"),
                "sqliteopen" when args.Count == 1 => new Expression(SqliteOpenExpression(StringArg(0))),
                "sqliteexec" when args.Count == 1 => new Expression($"rb_sqlite_exec({StringArg(0)})"),
                "sqlitequery" when args.Count == 1 => new Expression($"rb_sqlite_query({StringArg(0)})"),
                "sqliteclose" when args.Count == 0 => new Expression("rb_sqlite_close()"),
                "sqliteprepare" when args.Count == 1 => new Expression($"rb_sqlite_prepare({StringArg(0)})"),
                "sqlitebindint" when args.Count == 3 => new Expression($"rb_sqlite_bind_int((int)({Arg(0)}), (int)({Arg(1)}), (int64_t)({Arg(2)}))"),
                "sqlitebinddouble" when args.Count == 3 => new Expression($"rb_sqlite_bind_double((int)({Arg(0)}), (int)({Arg(1)}), (double)({Arg(2)}))"),
                "sqlitebindtext" when args.Count == 3 => new Expression($"rb_sqlite_bind_text((int)({Arg(0)}), (int)({Arg(1)}), {StringArg(2)})"),
                "sqlitestep" when args.Count == 1 => new Expression($"rb_sqlite_step((int)({Arg(0)}))"),
                "sqlitecolumnint" when args.Count == 2 => new Expression($"rb_sqlite_column_int((int)({Arg(0)}), (int)({Arg(1)}))"),
                "sqlitecolumndouble" when args.Count == 2 => new Expression($"rb_sqlite_column_double((int)({Arg(0)}), (int)({Arg(1)}))"),
                "sqlitecolumntext" when args.Count == 4 && args[2].IsString => new Expression($"rb_sqlite_column_text_copy((int)({Arg(0)}), (int)({Arg(1)}), {Arg(2)}, (int)({Arg(3)}))"),
                "sqlitefinalize" when args.Count == 1 => new Expression($"rb_sqlite_finalize((int)({Arg(0)}))"),
                "sqlitelasterror" when args.Count == 0 => new Expression("rb_sqlite_last_error()"),
                "sqlitelastinsertrowid" when args.Count == 0 => new Expression("rb_sqlite_last_insert_rowid()"),
                "eventinit" when args.Count == 0 => new Expression("rb_event_init()"),
                "eventbind" when args.Count == 2 && args[1].IsRoutine => new Expression($"rb_event_bind((int)({Arg(0)}), {Arg(1)})"),
                "eventbind" when args.Count == 2 => throw new LanguageSyntaxException(new LanguageDiagnostic("EventBind requires the name of a parameterless procedure as its second argument.", function.Line, function.Column)),
                "eventbindline" when args.Count == 2 => new Expression($"rb_event_bind_line((int)({Arg(0)}), (int)({Arg(1)}))"),
                "eventunbind" when args.Count == 1 => new Expression($"rb_event_unbind((int)({Arg(0)}))"),
                "eventpoll" when args.Count == 0 => new Expression("rb_event_poll()"),
                "eventwait" when args.Count == 0 => new Expression("rb_event_wait()"),
                "eventpollline" when args.Count == 0 => new Expression("rb_event_poll_line()"),
                "eventwaitline" when args.Count == 0 => new Expression("rb_event_wait_line()"),
                "eventcurrentcode" when args.Count == 0 => new Expression("rb_event_current_code()"),
                "eventcurrentkey" when args.Count == 0 => new Expression("rb_event_current_key()"),
                "eventcurrentmodifiers" when args.Count == 0 => new Expression("rb_event_current_modifiers()"),
                "eventcurrentmousex" when args.Count == 0 => new Expression("rb_event_current_mouse_x()"),
                "eventcurrentmousey" when args.Count == 0 => new Expression("rb_event_current_mouse_y()"),
                "eventcurrentmousebuttons" when args.Count == 0 => new Expression("rb_event_current_mouse_buttons()"),
                "eventtext" when args.Count == 0 => new Expression("rb_event_current_text()", true),
                "eventquitrequested" when args.Count == 0 => new Expression("rb_event_quit_requested()"),
                "eventshutdown" when args.Count == 0 => new Expression("rb_event_shutdown()"),
                "keyboardwaitkey" when args.Count == 0 => new Expression("rb_keyboard_wait_key()"),
                "keyboardisdown" when args.Count == 1 => new Expression($"rb_keyboard_is_down((int)({Arg(0)}))"),
                "keyboardstarttextinput" when args.Count == 0 => new Expression("rb_keyboard_start_text_input()"),
                "keyboardstoptextinput" when args.Count == 0 => new Expression("rb_keyboard_stop_text_input()"),
                "keyboardreadcharacter" when args.Count == 0 => new Expression("rb_keyboard_read_character()", true),
                "mousex" when args.Count == 0 => new Expression("rb_mouse_x()"),
                "mousey" when args.Count == 0 => new Expression("rb_mouse_y()"),
                "mousebuttons" when args.Count == 0 => new Expression("rb_mouse_buttons()"),
                "mousesetposition" when args.Count == 2 => new Expression($"rb_mouse_set_position((int)({Arg(0)}), (int)({Arg(1)}))"),
                "mouseshowcursor" when args.Count == 1 => new Expression($"rb_mouse_show_cursor((int)({Arg(0)}))"),
                "chartxrange" when args.Count == 3 => new Expression($"rb_chart_set_x_range((double)({Arg(0)}), (double)({Arg(1)}), (int)({Arg(2)}))"),
                "chartyrange" when args.Count == 3 => new Expression($"rb_chart_set_y_range((double)({Arg(0)}), (double)({Arg(1)}), (int)({Arg(2)}))"),
                "charttype" when args.Count == 1 => new Expression($"rb_chart_set_type({StringArg(0)})"),
                "chartseries" when args.Count == 2 => new Expression($"rb_chart_add_series({StringArg(0)}, (uint32_t)({Arg(1)}))"),
                "chartvalue" when args.Count == 3 => new Expression($"rb_chart_add_value((int)({Arg(0)}), (double)({Arg(1)}), (double)({Arg(2)}))"),
                "chartlegend" when args.Count == 1 => new Expression($"rb_chart_set_legend((int)({Arg(0)}))"),
                "chartdraw" when args.Count == 0 => new Expression("rb_chart_draw()"),
                "chartsavepng" when args.Count == 1 => new Expression($"rb_chart_save_png({StringArg(0)})"),
                "chartreset" when args.Count == 0 => new Expression("rb_chart_reset()"),
                "parseint64" when args.Count == 2 => new Expression($"rb_integer_parse_i64({StringArg(0)}, &({Arg(1)}))"),
                "parseuint64" when args.Count == 2 => new Expression($"rb_integer_parse_u64({StringArg(0)}, &({Arg(1)}))"),
                "formatint64" when args.Count == 3 => new Expression($"rb_integer_format_i64((int64_t)({Arg(0)}), {StringArg(1)}, (size_t)({Arg(2)}))"),
                "formatuint64" when args.Count == 3 => new Expression($"rb_integer_format_u64((uint64_t)({Arg(0)}), {StringArg(1)}, (size_t)({Arg(2)}))"),
                "parsereal" when args.Count == 2 => new Expression($"rb_float_parse({StringArg(0)}, &({Arg(1)}))"),
                "formatreal" when args.Count == 4 => new Expression($"rb_float_format((double)({Arg(0)}), (int)({Arg(1)}), {StringArg(2)}, (size_t)({Arg(3)}))"),
                "parseboolean" when args.Count == 2 => new Expression($"rb_boolean_parse({StringArg(0)}, &({Arg(1)}))"),
                "booleantostring" when args.Count == 1 => new Expression($"rb_boolean_format((int)({Arg(0)}))", true),
                "utf8valid" when args.Count == 1 => new Expression($"rb_string_utf8_valid({StringArg(0)})"),
                "paramcount" when args.Count == 0 => new Expression("rb_args_count()"),
                "paramstr" when args.Count == 1 => new Expression($"rb_args_get((int)({Arg(0)}) - 1)", true),
                "jsonload" when args.Count == 1 => new Expression($"rb_json_load({StringArg(0)})", true),
                "jsonget" when args.Count == 2 => new Expression($"rb_json_get_text({StringArg(0)}, {StringArg(1)})", true),
                "jsonencode" when args.Count == 1 => new Expression($"rb_json_encode({StringArg(0)})", true),
                "jsonwrite" when args.Count == 2 => new Expression($"rb_json_save({StringArg(0)}, {StringArg(1)})"),
                "datetimenow" when args.Count == 0 => new Expression("rb_datetime_now()"),
                "datetimeformat" when args.Count is 2 or 3 => new Expression($"rb_datetime_format_value((double)({Arg(0)}), {StringArg(1)}, {(args.Count == 3 ? Arg(2) : "1")})", true),
                "sha1" when args.Count == 1 => new Expression($"rb_crypto_sha1_text({StringArg(0)})", true),
                "sha224" when args.Count == 1 => new Expression($"rb_crypto_sha224_text({StringArg(0)})", true),
                "sha256" when args.Count == 1 => new Expression($"rb_crypto_sha256_text({StringArg(0)})", true),
                "sha384" when args.Count == 1 => new Expression($"rb_crypto_sha384_text({StringArg(0)})", true),
                "sha512" when args.Count == 1 => new Expression($"rb_crypto_sha512_text({StringArg(0)})", true),
                "base64encode" when args.Count == 1 => new Expression($"rb_crypto_base64_text({StringArg(0)})", true),
                "base64decode" when args.Count == 1 => new Expression($"rb_crypto_base64_decode_text({StringArg(0)})", true),
                "hexencode" when args.Count == 1 => new Expression($"rb_crypto_hex_text({StringArg(0)})", true),
                "hexdecode" when args.Count == 1 => new Expression($"rb_crypto_hex_decode_text({StringArg(0)})", true),
                "crc32" when args.Count == 1 => new Expression($"rb_crypto_crc32_text({StringArg(0)})"),
                "uuid" when args.Count == 0 => new Expression("rb_identity_uuid_text()", true),
                "uuidvalid" when args.Count == 1 => new Expression($"rb_identity_uuid_valid({StringArg(0)})"),
                "imagedrawbmp" when args.Count == 3 => new Expression($"rb_image_draw_bmp({StringArg(0)}, (int)({Arg(1)}), (int)({Arg(2)}))"),
                "imagesavepng" when args.Count == 1 => new Expression($"rb_image_save_png({StringArg(0)})"),
                "zipcreate" when args.Count == 1 => new Expression($"rb_zip_create({StringArg(0)})"),
                "zipaddfile" when args.Count == 2 => new Expression($"rb_zip_add_file({StringArg(0)}, {StringArg(1)})"),
                "zipaddtext" when args.Count == 2 => new Expression($"rb_zip_add_text({StringArg(0)}, {StringArg(1)})"),
                "zipclose" when args.Count == 0 => new Expression("rb_zip_close()"),
                "deflatecompressfile" when args.Count == 2 => new Expression($"rb_deflate_compress_file({StringArg(0)}, {StringArg(1)})"),
                "deflatedecompressfile" when args.Count == 2 => new Expression($"rb_deflate_decompress_file({StringArg(0)}, {StringArg(1)})"),
                "xmlvalid" when args.Count == 1 => new Expression($"rb_xml_validate({StringArg(0)})"),
                "xmlxsdvalid" when args.Count == 2 => new Expression($"rb_xml_validate_xsd({StringArg(0)}, {StringArg(1)})"),
                "xmlxslt" when args.Count == 3 => new Expression($"rb_xml_transform_xslt({StringArg(0)}, {StringArg(1)}, {StringArg(2)})"),
                "xmlxpath" when args.Count == 2 => new Expression($"rb_xml_xpath_text({StringArg(0)}, {StringArg(1)})", true),
                "listcreate" when args.Count == 1 => new Expression($"rb_collection_list_create((int)({Arg(0)}))"),
                "listcount" when args.Count == 1 => new Expression($"rb_collection_list_count((int)({Arg(0)}))"),
                "listappend" when args.Count == 2 => new Expression($"rb_collection_list_append((int)({Arg(0)}), (double)({Arg(1)}))"),
                "listget" when args.Count == 2 => new Expression($"rb_collection_list_get((int)({Arg(0)}), (int)({Arg(1)}))"),
                "listset" when args.Count == 3 => new Expression($"rb_collection_list_set((int)({Arg(0)}), (int)({Arg(1)}), (double)({Arg(2)}))"),
                "listremove" when args.Count == 2 => new Expression($"rb_collection_list_remove((int)({Arg(0)}), (int)({Arg(1)}))"),
                "listclear" when args.Count == 1 => new Expression($"rb_collection_list_clear((int)({Arg(0)}))"),
                "listdestroy" when args.Count == 1 => new Expression($"rb_collection_list_destroy((int)({Arg(0)}))"),
                "arraycreate" when args.Count == 1 => new Expression($"rb_collection_array_create((int)({Arg(0)}))"),
                "arraylength" when args.Count == 1 => new Expression($"rb_collection_array_length((int)({Arg(0)}))"),
                "arrayget" when args.Count == 2 => new Expression($"rb_collection_array_get((int)({Arg(0)}), (int)({Arg(1)}))"),
                "arrayset" when args.Count == 3 => new Expression($"rb_collection_array_set((int)({Arg(0)}), (int)({Arg(1)}), (double)({Arg(2)}))"),
                "arraydestroy" when args.Count == 1 => new Expression($"rb_collection_array_destroy((int)({Arg(0)}))"),
                "mapcreate" when args.Count == 1 => new Expression($"rb_collection_map_create((int)({Arg(0)}))"),
                "mapcount" when args.Count == 1 => new Expression($"rb_collection_map_count((int)({Arg(0)}))"),
                "mapclear" when args.Count == 1 => new Expression($"rb_collection_map_clear((int)({Arg(0)}))"),
                "mapdestroy" when args.Count == 1 => new Expression($"rb_collection_map_destroy((int)({Arg(0)}))"),
                "mapsetstringstring" when args.Count == 3 => new Expression($"rb_collection_map_set_ss((int)({Arg(0)}), {StringArg(1)}, {StringArg(2)})"),
                "mapsetstringinteger" when args.Count == 3 => new Expression($"rb_collection_map_set_si((int)({Arg(0)}), {StringArg(1)}, (int)({Arg(2)}))"),
                "mapsetintegerstring" when args.Count == 3 => new Expression($"rb_collection_map_set_is((int)({Arg(0)}), (int)({Arg(1)}), {StringArg(2)})"),
                "mapsetintegerinteger" when args.Count == 3 => new Expression($"rb_collection_map_set_ii((int)({Arg(0)}), (int)({Arg(1)}), (int)({Arg(2)}))"),
                "mapgetstringstring" when args.Count == 2 => new Expression($"rb_collection_map_get_ss((int)({Arg(0)}), {StringArg(1)})", true),
                "mapgetstringinteger" when args.Count == 2 => new Expression($"rb_collection_map_get_si((int)({Arg(0)}), {StringArg(1)})"),
                "mapgetintegerstring" when args.Count == 2 => new Expression($"rb_collection_map_get_is((int)({Arg(0)}), (int)({Arg(1)}))", true),
                "mapgetintegerinteger" when args.Count == 2 => new Expression($"rb_collection_map_get_ii((int)({Arg(0)}), (int)({Arg(1)}))"),
                "maphasstringkey" when args.Count == 2 => new Expression($"rb_collection_map_has_string((int)({Arg(0)}), {StringArg(1)})"),
                "maphasintegerkey" when args.Count == 2 => new Expression($"rb_collection_map_has_integer((int)({Arg(0)}), (int)({Arg(1)}))"),
                "mapdeletestringkey" when args.Count == 2 => new Expression($"rb_collection_map_delete_string((int)({Arg(0)}), {StringArg(1)})"),
                "mapdeleteintegerkey" when args.Count == 2 => new Expression($"rb_collection_map_delete_integer((int)({Arg(0)}), (int)({Arg(1)}))"),
                _ => TranslateUserFunction(function, args)
            };
        }

        private static bool TryTranslateHandleFunction(Token function, IReadOnlyList<Expression> arguments, out Expression result)
        {
            string[] names = ["create", "count", "clear", "destroy", "setstringstring", "setstringinteger", "setintegerstring", "setintegerinteger", "getstringstring", "getstringinteger", "getintegerstring", "getintegerinteger", "deletestringkey", "deleteintegerkey", "hasstringkey", "hasintegerkey"];
            int[] arities = [1,1,1,1,3,3,3,3,2,2,2,2,2,2,2,2];
            string name = function.Text.ToLowerInvariant();
            int index = name.StartsWith("handle", StringComparison.Ordinal) ? Array.IndexOf(names, name[6..]) : -1;
            if (index < 0) { result = default; return false; }
            if (arguments.Count != arities[index])
                throw new LanguageSyntaxException(new LanguageDiagnostic($"Function '{function.Text}' expects {arities[index]} argument(s), but received {arguments.Count}.", function.Line, function.Column));
            int[] stringArguments = index switch
            {
                4 => [1, 2],
                5 or 8 or 9 or 12 or 14 => [1],
                6 => [2],
                _ => []
            };
            for (int argumentIndex = 0; argumentIndex < arguments.Count; argumentIndex++)
            {
                bool expectsString = stringArguments.Contains(argumentIndex);
                if (arguments[argumentIndex].IsString != expectsString)
                    throw new LanguageSyntaxException(new LanguageDiagnostic(
                        $"Function '{function.Text}' requires a {(expectsString ? "string" : "numeric")} argument at position {argumentIndex + 1}.",
                        function.Line, function.Column));
            }
            string[] apiNames = ["create", "count", "clear", "destroy", "set_ss", "set_si", "set_is", "set_ii", "get_ss", "get_si", "get_is", "get_ii", "delete_string", "delete_integer", "has_string", "has_integer"];
            result = new Expression($"rb_handle_{apiNames[index]}({string.Join(", ", arguments.Select(argument => argument.Code))})", index is 8 or 10);
            return true;
        }

        private static bool TryTranslateStatisticFunction(Token function, IReadOnlyList<Expression> arguments, out Expression result)
        {
            string[] suffixes = ["datacreate", "dataadd", "datacount", "dataget", "dataclear", "datadestroy", "mean", "median", "mode", "trimmedmean", "variance", "stddev", "quantile", "percentile", "iqr", "skewness", "kurtosis", "covariance", "pearson", "spearman", "linearregression", "regressionslope", "regressionintercept", "regressionrsquared", "polyfit", "polycoefficient", "curvefit", "curveparameter", "interpolate", "ttest", "ttestpvalue", "chisquaretest", "chisquarepvalue", "pdf", "cdf", "ppf", "sample", "movingaverage", "autocorrelation", "quadratic", "quadraticroot"];
            string[] apiNames = ["data_create", "data_add", "data_count", "data_get", "data_clear", "data_destroy", "mean", "median", "mode", "trimmed_mean", "variance", "std_dev", "quantile", "percentile", "iqr", "skewness", "kurtosis", "covariance", "pearson", "spearman", "linear_regression", "regression_slope", "regression_intercept", "regression_r_squared", "poly_fit", "poly_coefficient", "curve_fit", "curve_parameter", "interpolate", "t_test", "t_test_p_value", "chi_square_test", "chi_square_p_value", "pdf", "cdf", "ppf", "sample", "moving_average", "autocorrelation", "quadratic", "quadratic_root"];
            int[] arities = [0,2,1,2,1,1,1,1,1,2,2,2,2,2,1,1,1,3,2,2,2,0,0,0,3,1,4,1,4,2,0,2,0,3,3,3,3,2,2,3,1];
            string name = function.Text.ToLowerInvariant();
            int index = name.StartsWith("stat", StringComparison.Ordinal) ? Array.IndexOf(suffixes, name[4..]) : -1;
            if (index < 0) { result = default; return false; }
            if (arguments.Count != arities[index])
                throw new LanguageSyntaxException(new LanguageDiagnostic($"Function '{function.Text}' expects {arities[index]} argument(s), but received {arguments.Count}.", function.Line, function.Column));
            string[] values = arguments.Select(argument => argument.Code).ToArray();
            if (index == 26 && !arguments[0].IsString)
                throw new LanguageSyntaxException(new LanguageDiagnostic("StatCurveFit requires a string expression as its first argument.", function.Line, function.Column));
            result = new Expression($"rb_stat_{apiNames[index]}({string.Join(", ", values)})");
            return true;
        }

        private Expression TranslateUserFunction(Token function, IReadOnlyList<Expression> arguments)
        {
            if (!_routines.TryGetValue(function.Text, out Routine? routine) || routine.IsProcedure)
                throw new LanguageSyntaxException(new LanguageDiagnostic($"Unsupported function or argument count: {function.Text}.", function.Line, function.Column));
            ValidateArguments(function, routine, arguments);
            return new Expression($"{RoutineName(function.Text)}({string.Join(", ", arguments.Select(argument => argument.Code))})");
        }

        private static void ValidateArguments(Token call, Routine routine, IReadOnlyList<Expression> arguments)
        {
            if (arguments.Count != routine.Parameters.Count)
                throw new LanguageSyntaxException(new LanguageDiagnostic($"Routine '{routine.Name}' expects {routine.Parameters.Count} argument(s), but received {arguments.Count}.", call.Line, call.Column));
            for (int index = 0; index < arguments.Count; index++)
                if (routine.Parameters[index].IsString != arguments[index].IsString)
                    throw new LanguageSyntaxException(new LanguageDiagnostic($"Argument {index + 1} of '{routine.Name}' has an incompatible type.", call.Line, call.Column));
        }

        private IReadOnlyList<Expression> ParseCallArguments()
        {
            var arguments = new List<Expression>();
            if (!CheckSymbol(")")) do { arguments.Add(ParseExpression()); } while (MatchSymbol(","));
            ConsumeSymbol(")", "Expected ')' after routine arguments.");
            return arguments;
        }

        private void TrackGlobalReference(Variable variable)
        {
            if (_currentRoutineName is not null && !_variables.Any(item => item.Name.Equals(variable.Name, StringComparison.OrdinalIgnoreCase))
                && _globalVariables.Any(item => item.Name.Equals(variable.Name, StringComparison.OrdinalIgnoreCase)))
                _routineGlobalReferences[_currentRoutineName].Add(variable.Name);
        }

        private Variable FindVariable(Token token)
        {
            Variable? variable = _variables.FirstOrDefault(item => item.Name.Equals(token.Text, StringComparison.OrdinalIgnoreCase))
                ?? _globalVariables.FirstOrDefault(item => item.Name.Equals(token.Text, StringComparison.OrdinalIgnoreCase));
            return variable ?? throw ErrorException($"Undeclared variable '{token.Text}'. Declare it in a VAR section before use.", token);
        }

        private void Scan()
        {
            int index = 0, line = 1, column = 1;
            while (index < _source.Length)
            {
                char current = _source[index];
                if (current is ' ' or '\t' or '\r') { index++; column++; continue; }
                if (current == '\n') { index++; line++; column = 1; continue; }
                if (current == '{')
                {
                    int directiveStart = index, directiveColumn = column, directiveLine = line;
                    SkipComment("}");
                    string content = _source[(directiveStart + 1)..(index - 1)].Trim();
                    if (content.StartsWith("$DATABASE", StringComparison.OrdinalIgnoreCase))
                        _tokens.Add(new Token(TokenKind.Directive, content[1..].Trim(), directiveLine, directiveColumn));
                    continue;
                }
                if (current == '(' && PeekAt(index + 1) == '*') { index += 2; column += 2; SkipComment("*)"); continue; }
                if (current == '/' && PeekAt(index + 1) == '/')
                {
                    while (index < _source.Length && _source[index] != '\n') { index++; column++; }
                    continue;
                }
                int start = index, startColumn = column;
                if (char.IsLetter(current) || current == '_')
                {
                    while (char.IsLetterOrDigit(PeekAt(index)) || PeekAt(index) == '_') { index++; column++; }
                    Add(TokenKind.Identifier);
                    continue;
                }
                if (char.IsDigit(current))
                {
                    while (char.IsDigit(PeekAt(index))) { index++; column++; }
                    if (PeekAt(index) == '.' && PeekAt(index + 1) != '.') { index++; column++; while (char.IsDigit(PeekAt(index))) { index++; column++; } }
                    if (PeekAt(index) is 'e' or 'E')
                    {
                        index++; column++;
                        if (PeekAt(index) is '+' or '-') { index++; column++; }
                        if (!char.IsDigit(PeekAt(index))) throw ErrorException("Invalid exponent in numeric literal.", new Token(TokenKind.Number, _source[start..index], line, startColumn));
                        while (char.IsDigit(PeekAt(index))) { index++; column++; }
                    }
                    Add(TokenKind.Number);
                    continue;
                }
                if (current == '\'')
                {
                    index++; column++;
                    var value = new StringBuilder();
                    bool closed = false;
                    while (index < _source.Length)
                    {
                        char character = _source[index++]; column++;
                        if (character == '\'')
                        {
                            if (PeekAt(index) == '\'') { value.Append('\''); index++; column++; continue; }
                            closed = true; break;
                        }
                        if (character == '\n') { line++; column = 1; }
                        value.Append(character);
                    }
                    if (!closed) throw ErrorException("Unterminated Pascal string literal.", new Token(TokenKind.String, string.Empty, line, startColumn));
                    _tokens.Add(new Token(TokenKind.String, value.ToString(), line, startColumn));
                    continue;
                }
                string symbol = current.ToString();
                if (current == ':' && PeekAt(index + 1) == '=') symbol = ":=";
                else if (current == '<' && PeekAt(index + 1) is '=' or '>') symbol = "<" + PeekAt(index + 1);
                else if (current == '>' && PeekAt(index + 1) == '=') symbol = ">=";
                index += symbol.Length; column += symbol.Length;
                if (symbol is not (";" or "," or ":" or "." or "(" or ")" or ":=" or "=" or "+" or "-" or "*" or "/" or "^" or "<" or ">" or "<=" or ">=" or "<>"))
                    throw ErrorException($"Unsupported character '{current}'.", new Token(TokenKind.Symbol, symbol, line, startColumn));
                _tokens.Add(new Token(TokenKind.Symbol, symbol, line, startColumn));
                void Add(TokenKind kind) => _tokens.Add(new Token(kind, _source[start..index], line, startColumn));
            }
            _tokens.Add(new Token(TokenKind.End, string.Empty, line, column));

            void SkipComment(string end)
            {
                int openLine = line, openColumn = column;
                while (index < _source.Length && !_source.AsSpan(index).StartsWith(end, StringComparison.Ordinal))
                {
                    if (_source[index++] == '\n') { line++; column = 1; } else column++;
                }
                if (index >= _source.Length) throw ErrorException("Unterminated comment.", new Token(TokenKind.Symbol, string.Empty, openLine, openColumn));
                index += end.Length; column += end.Length;
            }
        }

        private static int Precedence(string op) => op.ToLowerInvariant() switch
        {
            "or" => 1,
            "and" => 2,
            "=" or "<>" or "<" or ">" or "<=" or ">=" => 3,
            "+" or "-" => 4,
            "*" or "/" or "div" or "mod" => 5,
            "^" => 6,
            _ => -1
        };

        private static bool TryBinaryOperator(Token token, out string op, out int precedence)
        {
            op = token.Text;
            precedence = token.Kind == TokenKind.Symbol || token.Kind == TokenKind.Identifier ? Precedence(token.Text) : -1;
            return precedence >= 0;
        }

        private void Line(string text) => _body.Append(' ', _indent * 4).AppendLine(text);
        private bool MatchWord(string word) { if (!IsWord(word)) return false; _position++; return true; }
        private void ConsumeWord(string word, string message) { if (!MatchWord(word)) Error(message, Current); }
        private bool IsWord(string word) => Current.Kind == TokenKind.Identifier && Current.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
        private bool MatchSymbol(string value) { if (!CheckSymbol(value)) return false; _position++; return true; }
        private bool CheckSymbol(string value) => Current.Kind == TokenKind.Symbol && Current.Text == value;
        private void ConsumeSymbol(string value, string message) { if (!MatchSymbol(value)) Error(message, Current); }
        private Token Consume(TokenKind kind, string message) { if (Current.Kind != kind) Error(message, Current); return Advance(); }
        private Token Advance() { Token token = Current; if (Current.Kind != TokenKind.End) _position++; return token; }
        private Token Current => _tokens[Math.Min(_position, _tokens.Count - 1)];
        private Token Previous => _tokens[Math.Max(0, _position - 1)];
        private Token Peek(int offset) => _tokens[Math.Min(_position + offset, _tokens.Count - 1)];
        private void Error(string message, Token token) => throw ErrorException(message, token);
        private static LanguageSyntaxException ErrorException(string message, Token token) => new(new LanguageDiagnostic(message, token.Line, token.Column));
        private char PeekAt(int index) => index >= 0 && index < _source.Length ? _source[index] : '\0';
        private static string CString(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal) + "\"";
    }
}
