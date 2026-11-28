namespace KatjeCompiler.Core.Parsing;

using KatjeCompiler.Core.Lexing;
using KatjeCompiler.Core.Syntax;

public sealed class Parser
{
    private static readonly HashSet<string> BuiltInFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "ABS", "INT", "SGN", "SQR", "SQRT", "SIN", "COS", "TAN", "ATN", "ASIN", "ACOS", "LOG", "LOG10", "LN", "EXP", "POWER", "POW", "FLOOR", "CEIL", "ROUND", "TRUNC", "RND", "RANDOMSEED", "RANDOMUINT32", "RANDOMRANGE", "RANDOMREAL", "LEN", "LEFT$", "RIGHT$",
        "MID$", "CHR$", "ASC", "STR$", "VAL", "UTF8VALID", "POINT", "EOF", "ARGCOUNT", "ARGV$", "JSONLOAD$", "JSONGET$", "JSONENCODE$", "JSONWRITE", "DATETIME", "DATEFORMAT$", "SHA1$", "SHA224$", "SHA256$", "SHA384$", "SHA512$", "BASE64$", "BASE64DECODE$", "HEX$", "HEXDECODE$", "CRC32", "UUID$", "UUIDVALID",
        "PARSEDOUBLE", "FORMATDOUBLE$", "BOOLEAN$", "FORMATINT64$", "FORMATUINT64$", "SCREENMODE", "GRAPHICSINIT", "GRAPHICSORIGIN", "GRAPHICSWIDTH", "GRAPHICSHEIGHT", "GRAPHICSSAVEPNG", "GRAPHICSORIGINX", "GRAPHICSORIGINY",
        "CHARTXRANGE", "CHARTYRANGE", "CHARTTYPE", "CHARTSERIES", "CHARTVALUE", "CHARTLEGEND", "CHARTDRAW", "CHARTSAVEPNG", "CHARTRESET",
        "EVENTINIT", "EVENTBIND", "EVENTBINDCALLBACK", "EVENTUNBIND", "EVENTPOLL", "EVENTWAIT", "EVENTPOLLCALLBACK", "EVENTWAITCALLBACK", "EVENTCURRENTCODE", "EVENTCURRENTKEY", "EVENTCURRENTMODIFIERS", "EVENTCURRENTMOUSEX", "EVENTCURRENTMOUSEY", "EVENTCURRENTMOUSEBUTTONS", "EVENTTEXT$", "EVENTQUITREQUESTED", "EVENTSHUTDOWN",
        "KEYBOARDWAITKEY", "KEYBOARDISDOWN", "KEYBOARDSTARTTEXTINPUT", "KEYBOARDSTOPTEXTINPUT", "KEYBOARDREADCHAR$", "MOUSEX", "MOUSEY", "MOUSEBUTTONS", "MOUSESETPOSITION", "MOUSESHOWCURSOR",
        "IMAGE_DRAW_BMP", "IMAGE_SAVE_PNG", "ZIPCREATE", "ZIPADDFILE", "ZIPADDTEXT", "ZIPCLOSE", "DEFLATECOMPRESSFILE", "DEFLATEDECOMPRESSFILE", "XMLVALID", "XMLXSDVALID", "XMLXSLT", "XMLXPATH$",
        "LISTCREATE", "LISTCOUNT", "LISTAPPEND", "LISTGET", "LISTSET", "LISTREMOVE", "LISTCLEAR", "LISTDESTROY",
        "ARRAYCREATE", "ARRAYLENGTH", "ARRAYGET", "ARRAYSET", "ARRAYDESTROY",
        "MAPCREATE", "MAPCOUNT", "MAPCLEAR", "MAPDESTROY", "MAPSETSS", "MAPSETSI", "MAPSETIS", "MAPSETII", "MAPGETSS$", "MAPGETSI", "MAPGETIS$", "MAPGETII", "MAPHASSTRING", "MAPHASINTEGER", "MAPDELETESTRING", "MAPDELETEINTEGER",
        "SYSINFOOS$", "SYSINFOOSVERSION$", "SYSINFOHOSTNAME$", "SYSINFOCPUCOUNT", "SYSINFOTOTALMEMORY", "SYSINFOAVAILABLEMEMORY", "SYSINFONETWORKCOUNT", "SYSINFONETWORKNAME$", "SYSINFONETWORKADDRESS$", "SYSINFODISKCOUNT", "SYSINFODISKROOT$", "SYSINFODISKTOTALBYTES", "SYSINFODISKFREEBYTES",
        "DISKROOTCOUNT", "DISKROOT$", "DISKFINDFIRST", "DISKFINDNEXT", "DISKFINDNAME$", "DISKFINDATTRIBUTES", "DISKFINDSIZE", "DISKFINDCLOSE",
        "NETOPEN", "NETLISTEN", "NETACCEPT", "NETTIMEOUT", "NETWRITE", "NETREAD$", "NETCLOSE", "NETERROR",
        "NETEVENTWATCH", "NETEVENTBIND", "NETEVENTBINDCALLBACK", "NETEVENTUNBIND", "NETEVENTPOLL", "NETEVENTPOLLCALLBACK", "NETEVENTCURRENTCODE", "NETEVENTCLIENT", "NETEVENTTEXT$",
        "SERIALPORTCOUNT", "SERIALPORT$", "SERIALOPEN", "SERIALTIMEOUT", "SERIALWRITE", "SERIALREAD$", "SERIALCLOSE", "SERIALERROR",
        "STAT_DATA_CREATE", "STAT_DATA_ADD", "STAT_DATA_COUNT", "STAT_DATA_GET", "STAT_DATA_CLEAR", "STAT_DATA_DESTROY", "STAT_MEAN", "STAT_MEDIAN", "STAT_MODE", "STAT_TRIMMED_MEAN",
        "STAT_VARIANCE", "STAT_STD_DEV", "STAT_QUANTILE", "STAT_PERCENTILE", "STAT_IQR", "STAT_SKEWNESS", "STAT_KURTOSIS", "STAT_COVARIANCE", "STAT_PEARSON", "STAT_SPEARMAN",
        "STAT_LINEAR_REGRESSION", "STAT_REGRESSION_SLOPE", "STAT_REGRESSION_INTERCEPT", "STAT_REGRESSION_R_SQUARED", "STAT_POLY_FIT", "STAT_POLY_COEFFICIENT", "STAT_CURVE_FIT", "STAT_CURVE_PARAMETER",
        "STAT_INTERPOLATE", "STAT_T_TEST", "STAT_T_TEST_P_VALUE", "STAT_CHI_SQUARE_TEST", "STAT_CHI_SQUARE_P_VALUE", "STAT_PDF", "STAT_CDF", "STAT_PPF", "STAT_SAMPLE", "STAT_MOVING_AVERAGE",
        "STAT_AUTOCORRELATION", "STAT_QUADRATIC", "STAT_QUADRATIC_ROOT",
        "HANDLE_CREATE", "HANDLE_COUNT", "HANDLE_CLEAR", "HANDLE_DESTROY", "HANDLE_SET_SS", "HANDLE_SET_SI", "HANDLE_SET_IS", "HANDLE_SET_II",
        "HANDLE_GET_SS$", "HANDLE_GET_SI", "HANDLE_GET_IS$", "HANDLE_GET_II", "HANDLE_DELETE_STRING", "HANDLE_DELETE_INTEGER", "HANDLE_HAS_STRING", "HANDLE_HAS_INTEGER"
    };
    private static readonly HashSet<string> ZeroArgumentFunctions = new(StringComparer.OrdinalIgnoreCase) { "ARGCOUNT", "DATETIME", "RND", "RANDOMUINT32", "RANDOMREAL", "GRAPHICSINIT", "GRAPHICSWIDTH", "GRAPHICSHEIGHT", "GRAPHICSORIGINX", "GRAPHICSORIGINY", "CHARTDRAW", "CHARTRESET", "EVENTINIT", "EVENTPOLL", "EVENTWAIT", "EVENTPOLLCALLBACK", "EVENTWAITCALLBACK", "EVENTCURRENTCODE", "EVENTCURRENTKEY", "EVENTCURRENTMODIFIERS", "EVENTCURRENTMOUSEX", "EVENTCURRENTMOUSEY", "EVENTCURRENTMOUSEBUTTONS", "EVENTTEXT$", "EVENTQUITREQUESTED", "EVENTSHUTDOWN", "KEYBOARDWAITKEY", "KEYBOARDSTARTTEXTINPUT", "KEYBOARDSTOPTEXTINPUT", "KEYBOARDREADCHAR$", "MOUSEX", "MOUSEY", "MOUSEBUTTONS", "SYSINFOOS$", "SYSINFOOSVERSION$", "SYSINFOHOSTNAME$", "SYSINFOCPUCOUNT", "SYSINFOTOTALMEMORY", "SYSINFOAVAILABLEMEMORY", "SYSINFONETWORKCOUNT", "SYSINFODISKCOUNT", "DISKROOTCOUNT", "SERIALPORTCOUNT", "NETERROR", "SERIALERROR", "NETERROR", "NETEVENTCURRENTCODE", "NETEVENTCLIENT", "NETEVENTTEXT$", "STAT_DATA_CREATE", "STAT_REGRESSION_SLOPE", "STAT_REGRESSION_INTERCEPT", "STAT_REGRESSION_R_SQUARED", "STAT_T_TEST_P_VALUE", "STAT_CHI_SQUARE_P_VALUE", "ZIPCLOSE", "UUID$" };




    private IReadOnlyList<Token> _tokens = [];
    private int _current;
    private int _sourceLine;
    private bool _usesGraphics;

    public BasicProgram Parse(string source) => Parse(source.AsSpan());

    public BasicProgram Parse(ReadOnlySpan<char> source)
    {
        _tokens = Lexer.Tokenize(source);
        _current = 0;
        _sourceLine = 1;
        _usesGraphics = false;
        var lines = new List<BasicLine>();
        while (!Check(TokenKind.EndOfFile))
        {
            if (Match(TokenKind.NewLine)) { _sourceLine++; continue; }
            int line = Current.Line;
            int? number = null;
            if (Check(TokenKind.Number) && PeekNext().Kind is TokenKind.Identifier or TokenKind.Keyword or TokenKind.Colon or TokenKind.NewLine or TokenKind.EndOfFile)
            {
                double numericLine = Advance().NumberValue;
                if (numericLine < 1 || numericLine > 65535 || numericLine != Math.Truncate(numericLine))
                    throw Error("Line numbers must be integers from 1 to 65535", Previous);
                number = (int)numericLine;
            }
            var statements = new List<BasicStatement>();
            while (!Check(TokenKind.NewLine) && !Check(TokenKind.EndOfFile))
            {
                if (Match(TokenKind.Colon)) continue;
                statements.Add(ParseStatement());
                if (!Check(TokenKind.Colon) && !Check(TokenKind.NewLine) && !Check(TokenKind.EndOfFile))
                    throw Error("Expected ':' or end of line", Current);
            }
            lines.Add(new BasicLine(number, statements, line));
            if (Match(TokenKind.NewLine)) _sourceLine++;
        }

        var numberedLines = lines.Where(item => item.Number.HasValue).Select(item => item.Number!.Value).ToArray();
        if (numberedLines.Distinct().Count() != numberedLines.Length)
            throw new BasicSyntaxException("Duplicate BASIC line number", 1, 1);
        ValidateLineTargets(lines);
        DataEntry[] dataTable = lines.SelectMany(line => line.Statements.OfType<DataStatement>()
                .SelectMany(statement => statement.Values.Select(value => new DataEntry(value, line.Number ?? line.SourceLine, line.SourceLine))))
            .ToArray();
        return new BasicProgram(lines, dataTable, _usesGraphics);
    }

    private BasicStatement ParseStatement()
    {
        int line = Current.Line;
        if (MatchKeyword("LET")) return ParseAssignment(line);
        if (MatchKeyword("DIM")) return ParseDim(line);
        if (MatchKeyword("PRINT")) return ParsePrint(line);
        if (MatchKeyword("IF")) return ParseIf(line);
        if (MatchKeyword("GOTO")) return new GotoStatement(ParseLineTarget(), line);
        if (MatchKeyword("GOSUB")) return new GosubStatement(ParseGosubTarget(), line);
        if (MatchKeyword("RETURN")) return new ReturnStatement(line);
        if (MatchKeyword("FOR")) return ParseFor(line);
        if (MatchKeyword("NEXT")) return new NextStatement(CheckNameToken() ? Advance().Text : null, line);
        if (MatchKeyword("WHILE")) return new WhileStatement(ParseExpression(), line);
        if (MatchKeyword("WEND")) return new WendStatement(line);
        if (MatchKeyword("DATA")) return ParseData(line);
        if (MatchKeyword("READ")) return new ReadStatement(ParseNameList(), line);
        if (MatchKeyword("RESTORE")) return new RestoreStatement(Check(TokenKind.Number) ? ParseLineTarget() : null, line);
        if (MatchKeyword("PAUSE")) return new PauseStatement(ParseExpression(), line);
        if (MatchKeyword("END") || MatchKeyword("STOP")) return new EndStatement(line);
        if (MatchKeyword("CLS")) { _usesGraphics = true; return new ClsStatement(line); }
        if (MatchKeyword("INK")) return new InkStatement(ParseExpression(), line);
        if (MatchKeyword("PAPER")) return new PaperStatement(ParseExpression(), line);
        if (MatchKeyword("COLOR")) return ParseColor(line);
        if (MatchKeyword("LOCATE")) return ParseLocate(line);
        if (MatchKeyword("SCREEN")) { _usesGraphics = true; return new ScreenStatement(ParseExpression(), line); }
        if (MatchKeyword("PALETTE")) { _usesGraphics = true; return ParsePalette(line); }
        if (MatchKeyword("PSET") || MatchKeyword("PLOT")) { _usesGraphics = true; return ParsePset(line); }
        if (MatchKeyword("LINE"))
        {
            if (MatchKeyword("INPUT")) return ParseInput(line, null, true);
            _usesGraphics = true;
            return ParseLine(line);
        }
        if (MatchKeyword("DRAW")) { _usesGraphics = true; return ParseDraw(line); }
        if (MatchKeyword("BOX")) { _usesGraphics = true; return ParseBox(line); }
        if (MatchKeyword("CIRCLE")) { _usesGraphics = true; return ParseCircle(line); }
        if (MatchKeyword("INPUT")) return ParseInput(line, null, false);
        if (MatchKeyword("LINEINPUT")) return ParseInput(line, null, true);
        if (MatchKeyword("OPEN")) return ParseOpen(line);
        if (MatchKeyword("CLOSE")) return ParseClose(line);
        if (Match(TokenKind.Hash)) return ParseChannelStatement(line);
        if (CheckNameToken()) return ParseAssignment(line);
        throw Error("Expected a BASIC statement", Current);
    }

    private BasicStatement ParseAssignment(int line)
    {
        Token name = ConsumeName("Expected a variable name");
        IReadOnlyList<BasicExpression> indices = [];
        if (Match(TokenKind.LeftParen))
        {
            var values = new List<BasicExpression> { ParseExpression() };
            while (Match(TokenKind.Comma)) values.Add(ParseExpression());
            Consume(TokenKind.RightParen, "Expected ')' after array indices");
            indices = values;
        }
        Consume(TokenKind.Equal, "Expected '=' in assignment");
        return new AssignmentStatement(name.Text, indices, ParseExpression(), line);
    }

    private BasicStatement ParseDim(int line)
    {
        Token name = ConsumeName("Expected an array name");
        Consume(TokenKind.LeftParen, "Expected '(' after array name");
        var dimensions = new List<BasicExpression> { ParseExpression() };
        while (Match(TokenKind.Comma)) dimensions.Add(ParseExpression());
        Consume(TokenKind.RightParen, "Expected ')' after array dimensions");
        return new DimStatement(name.Text, dimensions, line);
    }

    private BasicStatement ParsePrint(int line)
    {
        int? channel = null;
        if (Match(TokenKind.Hash))
        {
            channel = ParseChannelNumber();
            Consume(TokenKind.Comma, "Expected ',' after PRINT channel");
        }
        if (MatchKeyword("AT"))
        {
            BasicExpression row = ParseExpression();
            Consume(TokenKind.Comma, "Expected ',' between PRINT AT row and column");
            BasicExpression column = ParseExpression();
            Consume(TokenKind.Semicolon, "Expected ';' after PRINT AT position");
            BasicExpression text = ParseExpression();
            return new PrintAtStatement(row, column, text, line);
        }

        var items = new List<PrintItem>();
        bool newline = true;
        if (IsStatementEnd()) return new PrintStatement(items, true, line, channel);
        while (true)
        {
            BasicExpression expression = ParseExpression();
            PrintSeparator separator = PrintSeparator.None;
            if (Match(TokenKind.Semicolon)) separator = PrintSeparator.Semicolon;
            else if (Match(TokenKind.Comma)) separator = PrintSeparator.Comma;
            items.Add(new PrintItem(expression, separator));
            if (separator == PrintSeparator.None) break;
            if (IsStatementEnd()) { newline = false; break; }
        }
        return new PrintStatement(items, newline, line, channel);
    }

    private BasicStatement ParseIf(int line)
    {
        BasicExpression condition = ParseExpression();
        ConsumeKeyword("THEN", "Expected THEN after IF condition");
        BasicStatement thenStatement = Check(TokenKind.Number) ? new GotoStatement(ParseLineTarget(), line) : ParseStatement();
        BasicStatement? elseStatement = null;
        if (MatchKeyword("ELSE")) elseStatement = ParseStatement();
        return new IfStatement(condition, thenStatement, elseStatement, line);
    }

    private BasicStatement ParseFor(int line)
    {
        string name = ConsumeName("Expected a FOR variable").Text;
        Consume(TokenKind.Equal, "Expected '=' after FOR variable");
        BasicExpression start = ParseExpression();
        ConsumeKeyword("TO", "Expected TO in FOR statement");
        BasicExpression end = ParseExpression();
        BasicExpression step = MatchKeyword("STEP") ? ParseExpression() : new NumberExpression(1);
        return new ForStatement(name, start, end, step, line);
    }

    private BasicStatement ParseData(int line)
    {
        var values = new List<BasicValue>();
        do
        {
            if (Match(TokenKind.String)) values.Add(BasicValue.FromString(Previous.Text));
            else if (Match(TokenKind.Number)) values.Add(BasicValue.FromNumber(Previous.NumberValue));
            else throw Error("DATA accepts only numeric or string literals", Current);
        } while (Match(TokenKind.Comma));
        return new DataStatement(values, line);
    }

    private BasicStatement ParseColor(int line)
    {
        BasicExpression foreground = ParseExpression();
        BasicExpression? background = Match(TokenKind.Comma) ? ParseExpression() : null;
        return new ColorStatement(foreground, background, line);
    }

    private BasicStatement ParseLocate(int line)
    {
        BasicExpression row = ParseExpression();
        Consume(TokenKind.Comma, "Expected ',' between LOCATE row and column");
        return new LocateStatement(row, ParseExpression(), line);
    }

    private BasicStatement ParsePalette(int line)
    {
        BasicExpression index = ParseExpression(); Consume(TokenKind.Comma, "Expected palette red component");
        BasicExpression red = ParseExpression(); Consume(TokenKind.Comma, "Expected palette green component");
        BasicExpression green = ParseExpression(); Consume(TokenKind.Comma, "Expected palette blue component");
        return new PaletteStatement(index, red, green, ParseExpression(), line);
    }

    private BasicStatement ParsePset(int line)
    {
        BasicExpression x = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after X coordinate");
        BasicExpression y = ParseExpression();
        BasicExpression? color = Match(TokenKind.Comma) ? ParseExpression() : null;
        return new PsetStatement(x, y, color, line);
    }

    private BasicStatement ParseLine(int line)
    {
        BasicExpression x1 = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after first line coordinate");
        BasicExpression y1 = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after second line coordinate");
        BasicExpression x2 = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after third line coordinate");
        BasicExpression y2 = ParseExpression();
        BasicExpression? color = Match(TokenKind.Comma) ? ParseExpression() : null;
        return new LineStatement(x1, y1, x2, y2, color, line);
    }

    private BasicStatement ParseDraw(int line)
    {
        BasicExpression dx = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' between DRAW offsets");
        return new DrawStatement(dx, ParseExpression(), line);
    }

    private BasicStatement ParseBox(int line)
    {
        BasicExpression x1 = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after first box coordinate");
        BasicExpression y1 = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after second box coordinate");
        BasicExpression x2 = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after third box coordinate");
        BasicExpression y2 = ParseExpression();
        BasicExpression? color = Match(TokenKind.Comma) ? ParseExpression() : null;
        BasicExpression? fill = color is not null && Match(TokenKind.Comma) ? ParseExpression() : null;
        return new BoxStatement(x1, y1, x2, y2, color, fill, line);
    }

    private BasicStatement ParseCircle(int line)
    {
        BasicExpression x = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after circle X coordinate");
        BasicExpression y = ParseExpression(); Consume(TokenKind.Comma, "Expected ',' after circle Y coordinate");
        BasicExpression radius = ParseExpression();
        BasicExpression? color = Match(TokenKind.Comma) ? ParseExpression() : null;
        BasicExpression? fill = color is not null && Match(TokenKind.Comma) ? ParseExpression() : null;
        return new CircleStatement(x, y, radius, color, fill, line);
    }

    private BasicStatement ParseInput(int line, int? channel, bool lineInput)
    {
        string? prompt = null;
        if (!lineInput && Check(TokenKind.String))
        {
            prompt = Advance().Text;
            Consume(TokenKind.Semicolon, "Expected ';' after INPUT prompt");
        }
        else if (lineInput && Check(TokenKind.Hash))
        {
            Advance(); channel = ParseChannelNumber();
            Consume(TokenKind.Comma, "Expected ',' after channel number");
        }
        else if (Match(TokenKind.Hash))
        {
            channel = ParseChannelNumber();
            Consume(TokenKind.Comma, "Expected ',' after channel number");
        }
        return new InputStatement(prompt, ParseNameList(), line, channel, lineInput);
    }

    private BasicStatement ParseOpen(int line)
    {
        Consume(TokenKind.Hash, "Expected channel number after OPEN");
        BasicExpression channel = ParseExpression(); Consume(TokenKind.Comma, "Expected filename after channel");
        BasicExpression file = ParseExpression(); Consume(TokenKind.Comma, "Expected mode after filename");
        return new OpenStatement(channel, file, ParseExpression(), line);
    }

    private BasicStatement ParseClose(int line)
    {
        Match(TokenKind.Hash);
        return new CloseStatement(ParseExpression(), line);
    }

    private BasicStatement ParseChannelStatement(int line)
    {
        int channel = ParseChannelNumber();
        if (Match(TokenKind.Comma))
        {
            var items = new List<PrintItem>();
            bool newline = true;
            while (true)
            {
                BasicExpression expression = ParseExpression();
                PrintSeparator separator = PrintSeparator.None;
                if (Match(TokenKind.Semicolon)) separator = PrintSeparator.Semicolon;
                else if (Match(TokenKind.Comma)) separator = PrintSeparator.Comma;
                items.Add(new PrintItem(expression, separator));
                if (separator == PrintSeparator.None) break;
                if (IsStatementEnd()) { newline = false; break; }
            }
            return new PrintStatement(items, newline, line, channel);
        }
        throw Error("Expected a comma and PRINT values after a file channel", Current);
    }

    private IReadOnlyList<string> ParseNameList()
    {
        var names = new List<string> { ConsumeName("Expected a variable name").Text };
        while (Match(TokenKind.Comma)) names.Add(ConsumeName("Expected a variable name after comma").Text);
        return names;
    }

    private BasicExpression ParseExpression(int minimumPrecedence = 1)
    {
        BasicExpression left = ParseUnary();
        while (TryGetBinaryOperator(Current, out string op, out int precedence) && precedence >= minimumPrecedence)
        {
            Advance();
            int nextPrecedence = op == "^" ? precedence : precedence + 1;
            BasicExpression right = ParseExpression(nextPrecedence);
            left = new BinaryExpression(left, op, right);
        }
        return left;
    }

    private BasicExpression ParseUnary()
    {
        if (Match(TokenKind.Plus)) return new UnaryExpression("+", ParseUnary());
        if (Match(TokenKind.Minus)) return new UnaryExpression("-", ParseUnary());
        if (MatchKeyword("NOT")) return new UnaryExpression("NOT", ParseUnary());
        return ParsePrimary();
    }

    private BasicExpression ParsePrimary()
    {
        if (Match(TokenKind.Number)) return new NumberExpression(Previous.NumberValue);
        if (Match(TokenKind.String)) return new StringExpression(Previous.Text);
        if (Match(TokenKind.LeftParen))
        {
            BasicExpression expression = ParseExpression();
            Consume(TokenKind.RightParen, "Expected ')' after expression");
            return expression;
        }
        if (CheckExpressionNameToken())
        {
            string name = Advance().Text;
            if (name == "TIMER" || name == "INKEY$") return new VariableExpression(name);
            if (Match(TokenKind.LeftParen))
            {
                if (Match(TokenKind.RightParen))
                {
                    if (BuiltInFunctions.Contains(name) && ZeroArgumentFunctions.Contains(name)) return new CallExpression(name, []);
                    throw Error($"Function or array '{name}' requires an argument.", Previous);
                }
                BasicExpression first = ParseExpression();
                if (name.EndsWith('$') && MatchKeyword("TO"))
                {
                    BasicExpression last = ParseExpression();
                    Consume(TokenKind.RightParen, "Expected ')' after string slice");
                    return new StringSliceExpression(name, first, last);
                }
                var arguments = new List<BasicExpression> { first };
                while (Match(TokenKind.Comma)) arguments.Add(ParseExpression());
                Consume(TokenKind.RightParen, "Expected ')' after function arguments or array indices");
                return BuiltInFunctions.Contains(name) ? new CallExpression(name, arguments) : new ArrayExpression(name, arguments);
            }
            if (BuiltInFunctions.Contains(name)) return new CallExpression(name, []);
            return new VariableExpression(name);
        }
        throw Error("Expected an expression", Current);
    }

    private static bool TryGetBinaryOperator(Token token, out string op, out int precedence)
    {
        op = token.Text.ToUpperInvariant();
        precedence = token.Kind switch
        {
            TokenKind.Power => 7,
            TokenKind.Star or TokenKind.Slash => 6,
            TokenKind.Plus or TokenKind.Minus => 5,
            TokenKind.Equal or TokenKind.NotEqual or TokenKind.Less or TokenKind.Greater or TokenKind.LessEqual or TokenKind.GreaterEqual => 4,
            _ when op == "MOD" => 6,
            _ when op == "AND" => 3,
            _ when op == "OR" => 2,
            _ => 0
        };
        if (precedence == 0) return false;
        if (token.Kind != TokenKind.Identifier && token.Kind != TokenKind.Keyword)
            op = token.Kind switch
            {
                TokenKind.Power => "^", TokenKind.Star => "*", TokenKind.Slash => "/", TokenKind.Plus => "+", TokenKind.Minus => "-",
                TokenKind.Equal => "=", TokenKind.NotEqual => "<>", TokenKind.Less => "<", TokenKind.Greater => ">",
                TokenKind.LessEqual => "<=", TokenKind.GreaterEqual => ">=", _ => op
            };
        return true;
    }

    private int ParseLineTarget()
    {
        Token target = Consume(TokenKind.Number, "Expected a numbered line target");
        if (target.NumberValue < 1 || target.NumberValue > 65535 || target.NumberValue != Math.Truncate(target.NumberValue))
            throw Error("Line targets must be integers from 1 to 65535", target);
        return (int)target.NumberValue;
    }

    private BasicExpression ParseGosubTarget()
    {
        BasicExpression target = ParseExpression();
        if (target is NumberExpression number &&
            (number.Value < 1 || number.Value > 65535 || number.Value != Math.Truncate(number.Value)))
            throw Error("GOSUB targets must be integers from 1 to 65535", Previous);
        return target;
    }

    private int ParseChannelNumber()
    {
        Token channel = Consume(TokenKind.Number, "Expected a channel number");
        if (channel.NumberValue < 1 || channel.NumberValue > 16 || channel.NumberValue != Math.Truncate(channel.NumberValue))
            throw Error("File channels must be from 1 to 16", channel);
        return (int)channel.NumberValue;
    }

    private void ValidateLineTargets(IEnumerable<BasicLine> lines)
    {
        HashSet<int> labels = lines.Where(line => line.Number.HasValue).Select(line => line.Number!.Value).ToHashSet();
        foreach (BasicStatement statement in lines.SelectMany(line => line.Statements).SelectMany(Flatten))
        {
            int? target = statement switch { GotoStatement jump => jump.TargetLine, GosubStatement call => call.TargetLine, _ => null };
            if (target.HasValue && !labels.Contains(target.Value))
                throw new BasicSyntaxException($"Target line {target.Value} does not exist", statement.SourceLine, 1);
        }
    }

    private static IEnumerable<BasicStatement> Flatten(BasicStatement statement)
    {
        yield return statement;
        if (statement is IfStatement conditional)
        {
            foreach (BasicStatement nested in Flatten(conditional.Then)) yield return nested;
            if (conditional.Else is not null)
                foreach (BasicStatement nested in Flatten(conditional.Else)) yield return nested;
        }
    }

    private bool IsStatementEnd() => Check(TokenKind.Colon) || Check(TokenKind.NewLine) || Check(TokenKind.EndOfFile) || CheckKeyword("ELSE");
    private bool CheckExpressionNameToken() => CheckNameToken() || (Check(TokenKind.Keyword) && (BuiltInFunctions.Contains(Current.Text) || Current.Text is "TIMER" or "INKEY$"));
    private bool CheckNameToken() => Check(TokenKind.Identifier) || (Check(TokenKind.Keyword) && Current.Text.EndsWith('$'));
    private Token ConsumeName(string message) => CheckNameToken() ? Advance() : throw Error(message, Current);
    private bool MatchKeyword(string keyword) { if (!CheckKeyword(keyword)) return false; Advance(); return true; }
    private void ConsumeKeyword(string keyword, string message) { if (!MatchKeyword(keyword)) throw Error(message, Current); }
    private bool CheckKeyword(string keyword) => (Check(TokenKind.Keyword) || Check(TokenKind.Identifier)) && Current.Text.Equals(keyword, StringComparison.OrdinalIgnoreCase);
    private bool Match(TokenKind kind) { if (!Check(kind)) return false; Advance(); return true; }
    private Token Consume(TokenKind kind, string message) => Check(kind) ? Advance() : throw Error(message, Current);
    private bool Check(TokenKind kind) => Current.Kind == kind;
    private Token Advance() { if (!Check(TokenKind.EndOfFile)) _current++; return Previous; }
    private Token Current => _tokens[Math.Min(_current, _tokens.Count - 1)];
    private Token Previous => _tokens[Math.Max(0, _current - 1)];
    private Token PeekNext() => _tokens[Math.Min(_current + 1, _tokens.Count - 1)];
    private static BasicSyntaxException Error(string message, Token token) => new(message, token.Line, token.Column);
}
