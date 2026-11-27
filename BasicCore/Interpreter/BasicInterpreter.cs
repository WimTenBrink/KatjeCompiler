namespace KatjeCompiler.Core.Interpreter;

using KatjeCompiler.Core.Syntax;
using System.Buffers;
using System.Text;

public enum BasicExecutionState { Ready, Running, Paused, Stopped, Completed, Faulted }

public sealed class BasicRuntimeException(string message, int sourceLine, Exception? innerException = null)
    : Exception($"{message} (BASIC source line {sourceLine}).", innerException)
{
    public int SourceLine { get; } = sourceLine;
}

public sealed class BasicInterpreter : IAsyncDisposable
{
    private readonly BasicProgram _program;
    private readonly List<Instruction> _instructions = [];
    private readonly Dictionary<int, int> _lineStarts = [];
    private readonly Dictionary<int, int> _forToNext = [];
    private readonly Dictionary<int, int> _nextToFor = [];
    private readonly Dictionary<int, int> _whileToWend = [];
    private readonly Dictionary<int, int> _wendToWhile = [];
    private readonly Dictionary<string, BasicValue> _variables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BasicArray> _arrays = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> _breakpoints = [];
    private readonly Stack<int> _gosubStack = new();
    private readonly Stack<ForFrame> _forStack = new();
    private readonly Stack<int> _whileStack = new();
    private readonly StreamReader?[] _readers = new StreamReader?[17];
    private readonly StreamWriter?[] _writers = new StreamWriter?[17];
    private readonly SemaphoreSlim _executionLock = new(1, 1);
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private readonly Random _random = new();
    private ulong _randomState = 0x853c49e6748fea9bUL;
    private CancellationTokenSource? _runCancellation;
    private int _programCounter;
    private int _dataPointer;
    private int _suppressedBreakpointLine = -1;
    private int _foreground = 15;
    private int _background;
    private int _textRow;
    private int _textColumn;
    private bool _instructionTransferred;
    private bool _disposed;

    public BasicInterpreter(BasicProgram program)
    {
        _program = program ?? throw new ArgumentNullException(nameof(program));
        BuildInstructionMap();
        PairStructuredLoops();
        Screen = new VirtualScreen8Bit();
    }

    public VirtualScreen8Bit Screen { get; }
    public BasicExecutionState State { get; private set; } = BasicExecutionState.Ready;
    public int CurrentSourceLine => _programCounter < _instructions.Count ? _instructions[_programCounter].SourceLine : -1;
    public IReadOnlyDictionary<string, BasicValue> Variables => new ReadOnlyDictionary<string, BasicValue>(new Dictionary<string, BasicValue>(_variables, StringComparer.OrdinalIgnoreCase));
    public int DataPointer => _dataPointer;

    public event Action<int>? OnLineExecuting;
    public event Action<string>? OnConsoleOutput;
    public event Func<string, CancellationToken, Task<string>>? OnConsoleInputRequested;
    public event Action<ReadOnlyMemory<byte>>? OnScreenUpdated;
    public event Action<BasicExecutionState>? OnStateChanged;

    public void SetBreakpoint(int lineNumber, bool enabled = true)
    {
        if (enabled) _breakpoints.Add(lineNumber);
        else _breakpoints.Remove(lineNumber);
    }

    public void ClearBreakpoints() => _breakpoints.Clear();

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _executionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (State is BasicExecutionState.Completed or BasicExecutionState.Stopped or BasicExecutionState.Faulted)
                ResetExecution();
            _runCancellation?.Dispose();
            _runCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            SetState(BasicExecutionState.Running);
            await ExecuteLoopAsync(_runCancellation.Token, stopAfterOne: false).ConfigureAwait(false);
        }
        finally { _executionLock.Release(); }
    }

    public async Task ContinueAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _executionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (State is BasicExecutionState.Completed or BasicExecutionState.Stopped or BasicExecutionState.Faulted) return;
            if (State == BasicExecutionState.Paused) _suppressedBreakpointLine = CurrentSourceLine;
            _runCancellation?.Dispose();
            _runCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            SetState(BasicExecutionState.Running);
            await ExecuteLoopAsync(_runCancellation.Token, stopAfterOne: false).ConfigureAwait(false);
        }
        finally { _executionLock.Release(); }
    }

    public async Task StepIntoAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _executionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (State is BasicExecutionState.Completed or BasicExecutionState.Stopped or BasicExecutionState.Faulted) ResetExecution();
            _runCancellation?.Dispose();
            _runCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (_programCounter >= _instructions.Count) { SetState(BasicExecutionState.Completed); return; }
            SetState(BasicExecutionState.Running);
            await ExecuteLoopAsync(_runCancellation.Token, stopAfterOne: true).ConfigureAwait(false);
        }
        finally { _executionLock.Release(); }
    }

    public void Stop()
    {
        _runCancellation?.Cancel();
        if (State is BasicExecutionState.Running or BasicExecutionState.Paused) SetState(BasicExecutionState.Stopped);
    }

    private async Task ExecuteLoopAsync(CancellationToken cancellationToken, bool stopAfterOne)
    {
        int executed = 0;
        try
        {
            while (_programCounter < _instructions.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Instruction instruction = _instructions[_programCounter];
                if (_breakpoints.Contains(instruction.LineNumber) && _suppressedBreakpointLine != instruction.LineNumber)
                {
                    _suppressedBreakpointLine = instruction.LineNumber;
                    SetState(BasicExecutionState.Paused);
                    return;
                }
                if (_suppressedBreakpointLine != instruction.LineNumber) _suppressedBreakpointLine = -1;
                OnLineExecuting?.Invoke(instruction.SourceLine);
                _instructionTransferred = false;
                await ExecuteStatementAsync(instruction.Statement, cancellationToken).ConfigureAwait(false);
                if (!_instructionTransferred) _programCounter++;
                executed++;
                if (stopAfterOne && executed != 0)
                {
                    SetState(BasicExecutionState.Paused);
                    return;
                }
            }
            SetState(BasicExecutionState.Completed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetState(BasicExecutionState.Stopped);
        }
        catch (BasicRuntimeException)
        {
            SetState(BasicExecutionState.Faulted);
            throw;
        }
        catch (Exception exception)
        {
            int line = CurrentSourceLine;
            SetState(BasicExecutionState.Faulted);
            throw new BasicRuntimeException(exception.Message, line, exception);
        }
    }

    private async Task ExecuteStatementAsync(BasicStatement statement, CancellationToken cancellationToken)
    {
        switch (statement)
        {
            case AssignmentStatement assignment:
                SetValue(assignment.Name, assignment.Indices.Select(index => ToInt(Evaluate(index))).ToArray(), Evaluate(assignment.Value));
                break;
            case DimStatement dimension:
                AllocateArray(dimension);
                break;
            case PrintStatement print:
                await ExecutePrintAsync(print, cancellationToken).ConfigureAwait(false);
                break;
            case PrintAtStatement printAt:
                _textRow = Clamp(Evaluate(printAt.Row).AsNumber(), 0, 59);
                _textColumn = Clamp(Evaluate(printAt.Column).AsNumber(), 0, 79);
                string positionedText = Evaluate(printAt.Value).AsString();
                RenderText(positionedText);
                EmitOutput(positionedText);
                break;
            case IfStatement conditional:
                await ExecuteStatementAsync(Evaluate(conditional.Condition).IsTrue ? conditional.Then : conditional.Else ?? new NoOpStatement(statement.SourceLine), cancellationToken).ConfigureAwait(false);
                break;
            case GotoStatement jump:
                JumpToLine(jump.TargetLine);
                break;
            case GosubStatement call:
                double targetValue = Evaluate(call.Target).AsNumber();
                if (targetValue == 0) break;
                if (!double.IsFinite(targetValue) || targetValue < 1 || targetValue > 65535 || targetValue != Math.Truncate(targetValue))
                    throw RuntimeError("GOSUB target must be zero or a numbered line from 1 to 65535", statement);
                if (_gosubStack.Count >= 256) throw RuntimeError("GOSUB nesting exceeds 256 calls", statement);
                _gosubStack.Push(_programCounter + 1);
                JumpToLine((int)targetValue);
                break;
            case ReturnStatement:
                if (_gosubStack.Count == 0) throw RuntimeError("RETURN without a matching GOSUB", statement);
                _programCounter = _gosubStack.Pop();
                _instructionTransferred = true;
                break;
            case ForStatement loop:
                await BeginForAsync(loop, _programCounter, cancellationToken).ConfigureAwait(false);
                break;
            case NextStatement next:
                ExecuteNext(next);
                break;
            case WhileStatement whileStatement:
                ExecuteWhile(whileStatement, _programCounter);
                break;
            case WendStatement:
                ExecuteWend(statement);
                break;
            case DataStatement:
                break;
            case ReadStatement read:
                foreach (string name in read.Names)
                {
                    if (_dataPointer >= _program.DataTable.Count) throw RuntimeError("READ exhausted the DATA table", statement);
                    SetValue(name, [], _program.DataTable[_dataPointer++].Value);
                }
                break;
            case RestoreStatement restore:
                _dataPointer = restore.TargetLine is null ? 0 : _program.DataTable.ToList().FindIndex(entry => entry.LineNumber >= restore.TargetLine.Value);
                if (_dataPointer < 0) _dataPointer = _program.DataTable.Count;
                break;
            case PauseStatement pause:
                int milliseconds = Math.Max(0, Clamp(Evaluate(pause.Duration).AsNumber(), 0, int.MaxValue));
                if (milliseconds == 0)
                    await RequestInputAsync("Press Enter to continue", cancellationToken).ConfigureAwait(false);
                else
                    await Task.Delay(milliseconds, cancellationToken).ConfigureAwait(false);
                break;
            case EndStatement:
                _programCounter = _instructions.Count;
                _instructionTransferred = true;
                break;
            case ClsStatement:
                Screen.Cls((byte)_background);
                OnScreenUpdated?.Invoke(Screen.Pixels);
                break;
            case InkStatement ink:
                _foreground = Clamp(Evaluate(ink.Color).AsNumber(), 0, 255);
                break;
            case PaperStatement paper:
                _background = Clamp(Evaluate(paper.Color).AsNumber(), 0, 255);
                break;
            case ColorStatement color:
                _foreground = Clamp(Evaluate(color.Foreground).AsNumber(), 0, 255);
                if (color.Background is not null) _background = Clamp(Evaluate(color.Background).AsNumber(), 0, 255);
                break;
            case LocateStatement locate:
                _textRow = Clamp(Evaluate(locate.Row).AsNumber(), 0, 59);
                _textColumn = Clamp(Evaluate(locate.Column).AsNumber(), 0, 79);
                break;
            case ScreenStatement screen:
                if (Evaluate(screen.Mode).AsNumber() != 0) { Screen.Cls((byte)_background); OnScreenUpdated?.Invoke(Screen.Pixels); }
                break;
            case PaletteStatement palette:
                Screen.SetPalette(Clamp(Evaluate(palette.Index).AsNumber(), 0, 255), Clamp(Evaluate(palette.Red).AsNumber(), 0, 255),
                    Clamp(Evaluate(palette.Green).AsNumber(), 0, 255), Clamp(Evaluate(palette.Blue).AsNumber(), 0, 255));
                OnScreenUpdated?.Invoke(Screen.Pixels);
                break;
            case PsetStatement pset:
                Screen.Pset(ToInt(Evaluate(pset.X)), ToInt(Evaluate(pset.Y)), (byte)(pset.Color is null ? _foreground : Clamp(Evaluate(pset.Color).AsNumber(), 0, 255)));
                OnScreenUpdated?.Invoke(Screen.Pixels);
                break;
            case LineStatement line:
                Screen.Line(ToInt(Evaluate(line.X1)), ToInt(Evaluate(line.Y1)), ToInt(Evaluate(line.X2)), ToInt(Evaluate(line.Y2)),
                    (byte)(line.Color is null ? _foreground : Clamp(Evaluate(line.Color).AsNumber(), 0, 255)));
                OnScreenUpdated?.Invoke(Screen.Pixels);
                break;
            case DrawStatement draw:
                Screen.Draw(ToInt(Evaluate(draw.Dx)), ToInt(Evaluate(draw.Dy)), (byte)_foreground);
                OnScreenUpdated?.Invoke(Screen.Pixels);
                break;
            case BoxStatement box:
                Screen.Box(ToInt(Evaluate(box.X1)), ToInt(Evaluate(box.Y1)), ToInt(Evaluate(box.X2)), ToInt(Evaluate(box.Y2)),
                    (byte)(box.Color is null ? _foreground : Clamp(Evaluate(box.Color).AsNumber(), 0, 255)), box.Fill is not null && Evaluate(box.Fill).IsTrue);
                OnScreenUpdated?.Invoke(Screen.Pixels);
                break;
            case CircleStatement circle:
                Screen.Circle(ToInt(Evaluate(circle.X)), ToInt(Evaluate(circle.Y)), Clamp(Evaluate(circle.Radius).AsNumber(), 0, 10000),
                    (byte)(circle.Color is null ? _foreground : Clamp(Evaluate(circle.Color).AsNumber(), 0, 255)), circle.Fill is not null && Evaluate(circle.Fill).IsTrue);
                OnScreenUpdated?.Invoke(Screen.Pixels);
                break;
            case InputStatement input:
                await ExecuteInputAsync(input, cancellationToken).ConfigureAwait(false);
                break;
            case OpenStatement open:
                await OpenChannelAsync(open, cancellationToken).ConfigureAwait(false);
                break;
            case CloseStatement close:
                await CloseChannelAsync(ToInt(Evaluate(close.Channel)), cancellationToken).ConfigureAwait(false);
                break;
            default:
                throw RuntimeError($"Unsupported statement {statement.GetType().Name}", statement);
        }
    }

    private async Task ExecutePrintAsync(PrintStatement print, CancellationToken cancellationToken)
    {
        var output = new StringBuilder();
        foreach (PrintItem item in print.Items)
        {
            output.Append(Evaluate(item.Expression).AsString());
            if (item.SeparatorAfter == PrintSeparator.Comma)
            {
                int spaces = 14 - output.Length % 14;
                output.Append(' ', spaces);
            }
        }
        if (print.NewLine) output.AppendLine();
        string text = output.ToString();
        if (print.Channel is int channel)
        {
            StreamWriter writer = _writers[channel] ?? throw new IOException($"File channel #{channel} is not open for writing.");
            await writer.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            EmitOutput(text);
            RenderText(text);
        }
    }

    private async Task ExecuteInputAsync(InputStatement input, CancellationToken cancellationToken)
    {
        if (input.Channel is int channel)
        {
            StreamReader reader = _readers[channel] ?? throw new IOException($"File channel #{channel} is not open for reading.");
            string? record = input.LineInput ? await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) : await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (record is null) throw new EndOfStreamException($"End of file on channel #{channel}.");
            string[] values = record.Split([',', '\t'], input.Names.Count, StringSplitOptions.TrimEntries);
            for (int i = 0; i < input.Names.Count; i++) SetValue(input.Names[i], [], ConvertInput(values.ElementAtOrDefault(i) ?? string.Empty, input.Names[i]));
            return;
        }
        if (input.Prompt is not null) EmitOutput(input.Prompt);
        else EmitOutput("? ");
        string response = await RequestInputAsync(input.Prompt ?? string.Join(", ", input.Names), cancellationToken).ConfigureAwait(false);
        string[] fields = response.Split([','], input.Names.Count, StringSplitOptions.TrimEntries);
        for (int i = 0; i < input.Names.Count; i++) SetValue(input.Names[i], [], ConvertInput(fields.ElementAtOrDefault(i) ?? string.Empty, input.Names[i]));
    }

    private async Task OpenChannelAsync(OpenStatement statement, CancellationToken cancellationToken)
    {
        int channel = Clamp(Evaluate(statement.Channel).AsNumber(), 1, 16);
        string path = Path.GetFullPath(Evaluate(statement.FileName).AsString());
        string mode = Evaluate(statement.Mode).AsString().Trim().ToUpperInvariant();
        await CloseChannelAsync(channel, cancellationToken).ConfigureAwait(false);
        if (mode == "I")
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            _readers[channel] = new StreamReader(stream);
        }
        else if (mode is "O" or "A")
        {
            var stream = new FileStream(path, mode == "A" ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.Asynchronous);
            _writers[channel] = new StreamWriter(stream);
        }
        else throw new IOException($"Unsupported OPEN mode '{mode}'. Use I, O, or A.");
    }

    private async Task CloseChannelAsync(int channel, CancellationToken cancellationToken)
    {
        if (channel is < 1 or > 16) throw new IOException("File channels must be between #1 and #16.");
        if (_readers[channel] is { } reader) { reader.Dispose(); _readers[channel] = null; }
        if (_writers[channel] is { } writer) { await writer.FlushAsync(cancellationToken).ConfigureAwait(false); await writer.DisposeAsync().ConfigureAwait(false); _writers[channel] = null; }
    }

    private async Task<string> RequestInputAsync(string prompt, CancellationToken cancellationToken)
    {
        Func<string, CancellationToken, Task<string>>? handler = OnConsoleInputRequested;
        if (handler is null) throw new InvalidOperationException("The interpreter needs input but no console input handler is connected.");
        return await handler(prompt, cancellationToken).ConfigureAwait(false);
    }

    private async Task BeginForAsync(ForStatement loop, int instructionIndex, CancellationToken cancellationToken)
    {
        double start = Evaluate(loop.Start).AsNumber(), end = Evaluate(loop.End).AsNumber(), step = Evaluate(loop.Step).AsNumber();
        if (step == 0) throw RuntimeError("FOR STEP cannot be zero", loop);
        _variables[loop.Name] = BasicValue.FromNumber(start);
        if (!_forToNext.TryGetValue(instructionIndex, out int nextIndex)) throw RuntimeError("FOR has no matching NEXT", loop);
        if ((step > 0 && start > end) || (step < 0 && start < end))
        {
            _programCounter = nextIndex + 1;
            _instructionTransferred = true;
            return;
        }
        _forStack.Push(new ForFrame(loop.Name, end, step, instructionIndex + 1, nextIndex));
        await Task.CompletedTask.ConfigureAwait(false);
    }

    private void ExecuteNext(NextStatement statement)
    {
        if (_forStack.Count == 0) throw RuntimeError("NEXT without an active FOR loop", statement);
        ForFrame frame = _forStack.Peek();
        if (statement.Name is not null && !frame.Name.Equals(statement.Name, StringComparison.OrdinalIgnoreCase))
            throw RuntimeError($"NEXT {statement.Name} does not match FOR {frame.Name}", statement);
        double next = _variables.GetValueOrDefault(frame.Name).AsNumber() + frame.Step;
        _variables[frame.Name] = BasicValue.FromNumber(next);
        bool inRange = frame.Step > 0 ? next <= frame.End : next >= frame.End;
        if (inRange)
        {
            _programCounter = frame.BodyIndex;
            _instructionTransferred = true;
        }
        else _forStack.Pop();
    }

    private void ExecuteWhile(WhileStatement statement, int instructionIndex)
    {
        if (!_whileToWend.TryGetValue(instructionIndex, out int wendIndex)) throw RuntimeError("WHILE has no matching WEND", statement);
        if (!Evaluate(statement.Condition).IsTrue)
        {
            _programCounter = wendIndex + 1;
            _instructionTransferred = true;
            return;
        }
        if (_whileStack.Count == 0 || _whileStack.Peek() != instructionIndex) _whileStack.Push(instructionIndex);
    }

    private void ExecuteWend(BasicStatement statement)
    {
        int instructionIndex = _programCounter;
        if (!_wendToWhile.TryGetValue(instructionIndex, out int whileIndex)) throw RuntimeError("WEND without a matching WHILE", statement);
        _programCounter = whileIndex;
        _instructionTransferred = true;
    }

    private BasicValue Evaluate(BasicExpression expression) => expression switch
    {
        NumberExpression number => BasicValue.FromNumber(number.Value),
        StringExpression text => BasicValue.FromString(text.Value),
        VariableExpression variable => EvaluateVariable(variable.Name),
        ArrayExpression array => GetValue(array.Name, array.Indices.Select(index => ToInt(Evaluate(index))).ToArray()),
        StringSliceExpression slice => SliceString(slice),
        UnaryExpression unary => EvaluateUnary(unary),
        BinaryExpression binary => EvaluateBinary(binary),
        CallExpression call => EvaluateCall(call),
        _ => throw new InvalidOperationException($"Unknown expression {expression.GetType().Name}.")
    };

    private BasicValue EvaluateVariable(string name)
    {
        if (name.Equals("TIMER", StringComparison.OrdinalIgnoreCase)) return BasicValue.FromNumber(_stopwatch.Elapsed.TotalSeconds);
        if (name.Equals("INKEY$", StringComparison.OrdinalIgnoreCase)) return BasicValue.FromString(string.Empty);
        return _variables.GetValueOrDefault(name, name.EndsWith('$') ? BasicValue.FromString(string.Empty) : BasicValue.FromNumber(0));
    }

    private BasicValue SliceString(StringSliceExpression slice)
    {
        string value = EvaluateVariable(slice.Name).AsString();
        int start = Clamp(Evaluate(slice.Start).AsNumber(), 1, value.Length + 1) - 1;
        int end = Clamp(Evaluate(slice.End).AsNumber(), 0, value.Length);
        return BasicValue.FromString(end <= start ? string.Empty : value[start..end]);
    }

    private BasicValue EvaluateUnary(UnaryExpression expression)
    {
        BasicValue value = Evaluate(expression.Operand);
        return expression.Operator switch
        {
            "+" => BasicValue.FromNumber(value.AsNumber()),
            "-" => BasicValue.FromNumber(-value.AsNumber()),
            "NOT" => BasicValue.FromNumber(~(long)value.AsNumber()),
            _ => throw new InvalidOperationException($"Unknown unary operator '{expression.Operator}'.")
        };
    }

    private BasicValue EvaluateBinary(BinaryExpression expression)
    {
        BasicValue left = Evaluate(expression.Left), right = Evaluate(expression.Right);
        string op = expression.Operator.ToUpperInvariant();
        if (op == "+" && (left.IsString || right.IsString)) return BasicValue.FromString(left.AsString() + right.AsString());
        if (op is "=" or "<>" or "<" or ">" or "<=" or ">=")
        {
            int comparison = left.IsString && right.IsString
                ? string.Compare(left.AsString(), right.AsString(), StringComparison.OrdinalIgnoreCase)
                : left.AsNumber().CompareTo(right.AsNumber());
            bool result = op switch { "=" => comparison == 0, "<>" => comparison != 0, "<" => comparison < 0, ">" => comparison > 0, "<=" => comparison <= 0, _ => comparison >= 0 };
            return BasicValue.FromNumber(result ? -1 : 0);
        }
        double a = left.AsNumber(), b = right.AsNumber();
        return op switch
        {
            "+" => BasicValue.FromNumber(a + b), "-" => BasicValue.FromNumber(a - b), "*" => BasicValue.FromNumber(a * b),
            "/" => b == 0 ? throw new DivideByZeroException("Division by zero in BASIC expression.") : BasicValue.FromNumber(a / b),
            "^" => BasicValue.FromNumber(Math.Pow(a, b)), "MOD" => b == 0 ? throw new DivideByZeroException("MOD by zero.") : BasicValue.FromNumber(a % b),
            "AND" => BasicValue.FromNumber((long)a & (long)b), "OR" => BasicValue.FromNumber((long)a | (long)b),
            _ => throw new InvalidOperationException($"Unknown binary operator '{op}'.")
        };
    }

    private BasicValue EvaluateCall(CallExpression expression)
    {
        BasicValue[] args = expression.Arguments.Select(Evaluate).ToArray();
        double n(int index) => args.ElementAtOrDefault(index).AsNumber();
        string s(int index) => args.ElementAtOrDefault(index).AsString();
        return expression.Name.ToUpperInvariant() switch
        {
            "ABS" => BasicValue.FromNumber(Math.Abs(n(0))), "INT" => BasicValue.FromNumber(Math.Floor(n(0))),
            "SGN" => BasicValue.FromNumber(Math.Sign(n(0))), "SQR" or "SQRT" => BasicValue.FromNumber(Math.Sqrt(n(0))),
            "SIN" => BasicValue.FromNumber(Math.Sin(n(0))), "COS" => BasicValue.FromNumber(Math.Cos(n(0))), "TAN" => BasicValue.FromNumber(Math.Tan(n(0))),
            "ATN" => BasicValue.FromNumber(Math.Atan(n(0))), "ASIN" => BasicValue.FromNumber(Math.Asin(n(0))), "ACOS" => BasicValue.FromNumber(Math.Acos(n(0))),
            "LOG" or "LN" => BasicValue.FromNumber(Math.Log(n(0))), "LOG10" => BasicValue.FromNumber(Math.Log10(n(0))), "EXP" => BasicValue.FromNumber(Math.Exp(n(0))),
            "POWER" or "POW" => BasicValue.FromNumber(Math.Pow(n(0), n(1))), "FLOOR" => BasicValue.FromNumber(Math.Floor(n(0))),
            "CEIL" => BasicValue.FromNumber(Math.Ceiling(n(0))),
            "ROUND" => BasicValue.FromNumber(Math.Round(n(0), MidpointRounding.AwayFromZero)),
            "TRUNC" => BasicValue.FromNumber(Math.Truncate(n(0))),
            "RND" => BasicValue.FromNumber(_random.NextDouble()),
            "RANDOMREAL" => BasicValue.FromNumber(NextRandomUInt32() / 4294967296.0),
            "RANDOMSEED" => SeedRandom(unchecked((ulong)(long)n(0))),
            "RANDOMUINT32" => BasicValue.FromNumber(NextRandomUInt32()),
            "RANDOMRANGE" => BasicValue.FromNumber(RandomRange(ToInt(args.ElementAtOrDefault(0)), ToInt(args.ElementAtOrDefault(1)))),
            "UTF8VALID" => BasicValue.FromNumber(IsWellFormedUtf16(s(0)) ? 1 : 0),
            "LEN" => BasicValue.FromNumber(s(0).Length),
            "LEFT$" => BasicValue.FromString(s(0)[..Clamp(n(1), 0, s(0).Length)]),
            "RIGHT$" => BasicValue.FromString(s(0)[(s(0).Length - Clamp(n(1), 0, s(0).Length))..]),
            "MID$" => MidString(s(0), n(1), args.Length > 2 ? n(2) : s(0).Length),
            "CHR$" => BasicValue.FromString(char.ConvertFromUtf32(Clamp(n(0), 0, 255))),
            "ASC" => BasicValue.FromNumber(s(0).Length == 0 ? 0 : s(0)[0]),
            "STR$" => BasicValue.FromString(n(0).ToString("G", CultureInfo.InvariantCulture)),
            "VAL" => BasicValue.FromNumber(double.TryParse(s(0), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0),
            "POINT" => BasicValue.FromNumber(Screen.Point(ToInt(args.ElementAtOrDefault(0)), ToInt(args.ElementAtOrDefault(1)))),
            "EOF" => BasicValue.FromNumber(IsEof(Clamp(n(0), 1, 16)) ? -1 : 0),
            _ => throw new InvalidOperationException($"Unsupported BASIC function '{expression.Name}'.")
        };
    }

    private static bool IsWellFormedUtf16(string value)
    {
        ReadOnlySpan<char> remaining = value.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out _, out int consumed) != OperationStatus.Done) return false;
            remaining = remaining[consumed..];
        }
        return true;
    }

    private BasicValue SeedRandom(ulong seed)
    {
        _randomState = seed;
        _ = NextRandomUInt32();
        return BasicValue.FromNumber(1);
    }

    private uint NextRandomUInt32()
    {
        ulong oldState = _randomState;
        _randomState = unchecked(oldState * 6364136223846793005UL + 1442695040888963407UL);
        uint shifted = (uint)(((oldState >> 18) ^ oldState) >> 27);
        int rotation = (int)(oldState >> 59);
        return (shifted >> rotation) | (shifted << ((-rotation) & 31));
    }

    private int RandomRange(int minimum, int maximum)
    {
        if (minimum > maximum) return 0;
        ulong span = (ulong)((long)maximum - minimum) + 1;
        ulong offset;
        if (span == 4294967296UL) offset = NextRandomUInt32();
        else
        {
            uint bound = (uint)span;
            uint threshold = unchecked(0U - bound) % bound;
            uint value;
            do { value = NextRandomUInt32(); } while (value < threshold);
            offset = value % bound;
        }
        return (int)((long)minimum + (long)offset);
    }

    private static BasicValue MidString(string value, double start, double length)
    {
        int index = Clamp(start, 1, value.Length + 1) - 1;
        int count = Clamp(length, 0, value.Length - index);
        return BasicValue.FromString(value.Substring(index, count));
    }

    private bool IsEof(int channel) => _readers[channel] is null || _readers[channel]!.Peek() < 0;

    private void SetValue(string name, IReadOnlyList<int> indices, BasicValue value)
    {
        if (indices.Count == 0) { _variables[name] = value; return; }
        if (!_arrays.TryGetValue(name, out BasicArray? array)) throw new InvalidOperationException($"Array {name} has not been declared with DIM.");
        array.Set(indices, value);
    }

    private BasicValue GetValue(string name, IReadOnlyList<int> indices)
    {
        if (!_arrays.TryGetValue(name, out BasicArray? array)) throw new InvalidOperationException($"Array {name} has not been declared with DIM.");
        return array.Get(indices);
    }

    private void AllocateArray(DimStatement statement)
    {
        int[] dimensions = statement.Dimensions.Select(Evaluate).Select(value => Clamp(value.AsNumber(), 0, 10000)).ToArray();
        if (dimensions.Length is < 1 or > 2) throw new InvalidOperationException("DIM supports one- or two-dimensional arrays.");
        long count = dimensions.Aggregate(1L, (total, size) => total * (size + 1L));
        if (count > 5_000_000) throw new InvalidOperationException("DIM array allocation exceeds the five-million-element safety limit.");
        _arrays[statement.Name] = new BasicArray(dimensions, statement.Name.EndsWith('$'));
    }

    private void RenderText(string text)
    {
        foreach (char character in text)
        {
            if (character is '\r') continue;
            if (character == '\n') { _textRow = (_textRow + 1) % 60; _textColumn = 0; continue; }
            Screen.DrawChar8x8(_textColumn, _textRow, character, (byte)_foreground, (byte)_background);
            _textColumn++;
            if (_textColumn >= 80) { _textColumn = 0; _textRow = (_textRow + 1) % 60; }
        }
        OnScreenUpdated?.Invoke(Screen.Pixels);
    }

    private void EmitOutput(string text) => OnConsoleOutput?.Invoke(text);

    private void JumpToLine(int targetLine)
    {
        if (!_lineStarts.TryGetValue(targetLine, out int target)) throw new InvalidOperationException($"BASIC line {targetLine} does not exist.");
        _programCounter = target;
        _instructionTransferred = true;
    }

    private void BuildInstructionMap()
    {
        foreach (BasicLine line in _program.Lines)
        {
            int start = _instructions.Count;
            foreach (BasicStatement statement in line.Statements) _instructions.Add(new Instruction(statement, line.Number ?? line.SourceLine, line.SourceLine));
            if (line.Number is int number) _lineStarts[number] = start;
        }
    }

    private void PairStructuredLoops()
    {
        var forStack = new Stack<int>();
        var whileStack = new Stack<int>();
        for (int i = 0; i < _instructions.Count; i++)
        {
            switch (_instructions[i].Statement)
            {
                case ForStatement: forStack.Push(i); break;
                case NextStatement:
                    if (forStack.Count > 0) { int start = forStack.Pop(); _forToNext[start] = i; _nextToFor[i] = start; }
                    break;
                case WhileStatement: whileStack.Push(i); break;
                case WendStatement:
                    if (whileStack.Count > 0) { int start = whileStack.Pop(); _whileToWend[start] = i; _wendToWhile[i] = start; }
                    break;
            }
        }
    }

    private void ResetExecution()
    {
        _programCounter = 0; _dataPointer = 0; _gosubStack.Clear(); _forStack.Clear(); _whileStack.Clear();
        _variables.Clear(); _arrays.Clear(); _textRow = 0; _textColumn = 0; _stopwatch.Restart();
        Screen.Cls();
    }

    private void SetState(BasicExecutionState state)
    {
        if (State == state) return;
        State = state;
        OnStateChanged?.Invoke(state);
    }

    private bool IsEofStatementEnd() => _programCounter >= _instructions.Count;
    private static BasicValue ConvertInput(string text, string name) => name.EndsWith('$') ? BasicValue.FromString(text) : BasicValue.FromNumber(double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : throw new FormatException($"'{text}' is not a valid number for {name}."));
    private static int Clamp(double value, int minimum, int maximum) => (int)Math.Clamp(Math.Truncate(value), minimum, maximum);
    private static int ToInt(BasicValue value) => Clamp(value.AsNumber(), int.MinValue, int.MaxValue);
    private static BasicRuntimeException RuntimeError(string message, BasicStatement statement) => new(message, statement.SourceLine);
    private void ThrowIfDisposed() { if (_disposed) throw new ObjectDisposedException(nameof(BasicInterpreter)); }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        for (int channel = 1; channel <= 16; channel++) await CloseChannelAsync(channel, CancellationToken.None).ConfigureAwait(false);
        _runCancellation?.Dispose();
        _executionLock.Dispose();
    }

    private sealed record Instruction(BasicStatement Statement, int LineNumber, int SourceLine);
    private sealed record ForFrame(string Name, double End, double Step, int BodyIndex, int NextIndex);
    private sealed record NoOpStatement(int SourceLine) : BasicStatement(SourceLine);

    private sealed class BasicArray
    {
        private readonly BasicValue[] _values;
        private readonly int[] _dimensions;

        public BasicArray(int[] dimensions, bool isString)
        {
            _dimensions = dimensions;
            _values = new BasicValue[dimensions.Aggregate(1, (size, dimension) => checked(size * (dimension + 1)))];
            if (isString) Array.Fill(_values, BasicValue.FromString(string.Empty));
        }

        public BasicValue Get(IReadOnlyList<int> indices) => _values[GetOffset(indices)];
        public void Set(IReadOnlyList<int> indices, BasicValue value) => _values[GetOffset(indices)] = value;

        private int GetOffset(IReadOnlyList<int> indices)
        {
            if (indices.Count != _dimensions.Length) throw new IndexOutOfRangeException("Array index count does not match its DIM dimensions.");
            int offset = 0, multiplier = 1;
            for (int dimension = _dimensions.Length - 1; dimension >= 0; dimension--)
            {
                int index = indices[dimension];
                if (index < 0 || index > _dimensions[dimension]) throw new IndexOutOfRangeException($"Array index {index} is outside 0..{_dimensions[dimension]}.");
                offset += index * multiplier;
                multiplier *= _dimensions[dimension] + 1;
            }
            return offset;
        }
    }
}
