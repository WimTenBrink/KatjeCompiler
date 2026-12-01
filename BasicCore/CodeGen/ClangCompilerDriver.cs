namespace KatjeCompiler.Core.CodeGen;

public sealed record ClangCompilationResult(string ExecutablePath, int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;
}

public sealed class ClangCompilerDriver
{
    private readonly string? _sysroot;
    private readonly string? _sdlIncludeDirectory;
    private readonly string? _sdlLibraryDirectory;
    private readonly string? _wslDistribution;

    public ClangCompilerDriver(string? executable = null, string? targetTriple = null, string? sysroot = null,
        string? sdlIncludeDirectory = null, string? sdlLibraryDirectory = null, string? wslDistribution = null)
    {
        _wslDistribution = string.IsNullOrWhiteSpace(wslDistribution) ? null : wslDistribution.Trim();
        Executable = _wslDistribution is null
            ? string.IsNullOrWhiteSpace(executable) ? FindDefaultCompiler() : executable.Trim()
            : string.IsNullOrWhiteSpace(executable) ? "clang" : executable.Trim();
        TargetTriple = string.IsNullOrWhiteSpace(targetTriple) ? null : targetTriple.Trim();
        _sysroot = string.IsNullOrWhiteSpace(sysroot) ? null : _wslDistribution is null ? Path.GetFullPath(sysroot.Trim()) : sysroot.Trim();
        _sdlIncludeDirectory = string.IsNullOrWhiteSpace(sdlIncludeDirectory) ? null : NormalizeConfiguredPath(sdlIncludeDirectory, _wslDistribution is not null);
        _sdlLibraryDirectory = string.IsNullOrWhiteSpace(sdlLibraryDirectory) ? null : NormalizeConfiguredPath(sdlLibraryDirectory, _wslDistribution is not null);
    }

    public string Executable { get; }
    public string? TargetTriple { get; }
    public bool UsesMsvc => _wslDistribution is null && Path.GetFileNameWithoutExtension(Executable).Equals("cl", StringComparison.OrdinalIgnoreCase);
    public bool UsesWsl => _wslDistribution is not null;
    public string ExecutableExtension => UsesWsl ? string.Empty : IsWindowsTarget(TargetTriple) ? ".exe" : string.Empty;
    private bool RequiresVisualStudioEnvironment => !UsesWsl && OperatingSystem.IsWindows() &&
        (UsesMsvc || TargetTriple is null || TargetTriple.Contains("msvc", StringComparison.OrdinalIgnoreCase));

    public async Task<ClangCompilationResult> CompileAsync(string cSourcePath, string executablePath, bool usesGraphics,
        CancellationToken cancellationToken = default, string? objectPath = null, bool usesSqlite = false,
        Action<string>? outputReceived = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cSourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        string source = Path.GetFullPath(cSourcePath);
        string output = Path.GetFullPath(executablePath);
        string obj = Path.GetFullPath(objectPath ?? Path.ChangeExtension(output, UsesWsl ? ".o" : ".obj"));
        string sqliteSource = Path.Combine(Path.GetDirectoryName(source)!, "sqlite3.c");
        if (!File.Exists(source)) throw new FileNotFoundException("Generated C source was not found.", source);
        string generatedSource = File.ReadAllText(source);
        bool usesThreading = generatedSource.Contains("#include <pthread.h>", StringComparison.Ordinal);
        bool usesCompression = generatedSource.Contains("#include <zlib.h>", StringComparison.Ordinal);
        bool usesXml = generatedSource.Contains("#include <libxml/parser.h>", StringComparison.Ordinal);
        bool usesUuid = generatedSource.Contains("rb_identity_random_bytes", StringComparison.Ordinal) && !UsesWsl && IsWindowsTarget(TargetTriple);
        if (usesSqlite && !File.Exists(sqliteSource)) throw new FileNotFoundException("SQLite was selected, but sqlite3.c was not prepared in the generated source directory.", sqliteSource);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        Directory.CreateDirectory(Path.GetDirectoryName(obj)!);
        if (UsesWsl && !OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("WSL compilation is available only when KatjeCompiler runs on Windows.");
        if (UsesMsvc && (TargetTriple is not null || _sysroot is not null))
            throw new NotSupportedException("Visual Studio's C compiler cannot use Clang target-triple or sysroot settings. Select Clang for cross-compilation.");
        if (UsesMsvc && usesGraphics)
            throw new NotSupportedException("The Visual Studio C compiler does not support KatjeCompiler's generated SDL2 code. Install Clang and SDL2 for graphics or audio builds.");
        if (UsesMsvc && usesCompression)
            throw new NotSupportedException("ZIP and DEFLATE require zlib, which is not configured for the Visual Studio C compiler. Install Clang and zlib development files.");
        if (UsesMsvc && usesXml)
            throw new NotSupportedException("XML, XSD, and XSLT require libxml2 and libxslt. Use Clang with those development libraries configured.");

        if (UsesMsvc)
        {
            List<string> arguments = ["/nologo", "/std:c11", "/W4", "/TC", "/MT", "/O1", "/Gw", "/Gy", "/GF", "/GL", "/D_CRT_SECURE_NO_WARNINGS"];
            if (usesSqlite) arguments.AddRange(SqliteDefines.Select(value => "/D" + value));
            arguments.Add(source);
            if (usesSqlite) arguments.Add(sqliteSource);
            arguments.Add(usesSqlite
                ? $"/Fo:{Path.GetDirectoryName(obj)!}{Path.DirectorySeparatorChar}"
                : $"/Fo:{obj}");
            arguments.Add($"/Fe:{output}");
            arguments.AddRange(["/link", "/LTCG", "/OPT:REF", "/OPT:ICF"]);
            if (usesUuid) arguments.Add("bcrypt.lib");
            return await RunCompilerAsync(CreateStartInfo(arguments), output, cancellationToken, outputReceived).ConfigureAwait(false);
        }

        string compilerSource = CompilerPath(source);
        string compilerOutput = CompilerPath(output);
        List<string> common = ["-std=c11", "-O1", "-ffunction-sections", "-fdata-sections", "-Wall", "-Wextra"];
        if (IsWindowsTarget(TargetTriple)) common.Add("-D_CRT_SECURE_NO_WARNINGS");
        else common.Add("-D_POSIX_C_SOURCE=200809L");
        if (usesThreading && !IsWindowsTarget(TargetTriple)) common.Add("-pthread");
        if (TargetTriple is not null) common.AddRange(["--target", TargetTriple]);
        if (_sysroot is not null)
        {
            if (!UsesWsl && !Directory.Exists(_sysroot)) throw new DirectoryNotFoundException($"The configured target sysroot was not found: {_sysroot}");
            common.Add($"--sysroot={CompilerPath(_sysroot)}");
        }
        if (UsesWsl)
        {
            List<string> compileOptions = ["-std=c11", "-D_POSIX_C_SOURCE=200809L", "-Os", "-ffunction-sections", "-fdata-sections", "-Wall", "-Wextra"];
            if (usesThreading) compileOptions.Add("-pthread");
            if (usesSqlite) compileOptions.AddRange(SqliteDefines.Select(value => "-D" + value));
            if (usesXml) AddXmlIncludeDirectory(compileOptions, UsesWsl);
            if (usesGraphics)
            {
                string? includeDirectory = _sdlIncludeDirectory ?? Environment.GetEnvironmentVariable("SDL2_INCLUDE_DIR");
                if (!string.IsNullOrWhiteSpace(includeDirectory)) compileOptions.AddRange(["-I", CompilerPath(includeDirectory)]);
            }

            string wslCompilerObject = CompilerPath(obj);
            List<string> sourceArguments = [.. compileOptions, "-c", compilerSource, "-o", wslCompilerObject];
            ClangCompilationResult sourceCompile = await RunCompilerAsync(CreateStartInfo(sourceArguments), output, cancellationToken, outputReceived).ConfigureAwait(false);
            if (!sourceCompile.Succeeded) return sourceCompile;

            var wslLinkObjects = new List<string> { wslCompilerObject };
            string combinedStandardOutput = sourceCompile.StandardOutput;
            string combinedStandardError = sourceCompile.StandardError;
            if (usesSqlite)
            {
                string sqliteObject = CompilerPath(Path.Combine(Path.GetDirectoryName(obj)!, "sqlite3.o"));
                List<string> sqliteArguments = [.. compileOptions, "-Wno-sign-compare", "-Wno-unused-variable", "-Wno-unused-function", "-Wno-unused-but-set-variable",
                    "-c", CompilerPath(sqliteSource), "-o", sqliteObject];
                ClangCompilationResult sqliteCompile = await RunCompilerAsync(CreateStartInfo(sqliteArguments), output, cancellationToken, outputReceived).ConfigureAwait(false);
                combinedStandardOutput += sqliteCompile.StandardOutput;
                combinedStandardError += sqliteCompile.StandardError;
                if (!sqliteCompile.Succeeded)
                    return new ClangCompilationResult(output, sqliteCompile.ExitCode, combinedStandardOutput, combinedStandardError);
                wslLinkObjects.Add(sqliteObject);
            }

            List<string> arguments = ["-Wl,--gc-sections", "-s"];
            if (!usesGraphics && !usesXml) arguments.Add("-static");
            if (usesThreading) arguments.Add("-pthread");
            arguments.AddRange(wslLinkObjects);
            if (usesGraphics)
            {
                string? libraryDirectory = _sdlLibraryDirectory ?? Environment.GetEnvironmentVariable("SDL2_LIB_DIR");
                if (!string.IsNullOrWhiteSpace(libraryDirectory)) arguments.AddRange(["-L", CompilerPath(libraryDirectory)]);
                arguments.AddRange(["-Wl,-Bdynamic", "-lSDL2"]);
            }
            if (usesXml)
            {
                AddXmlLibraryDirectory(arguments, UsesWsl);
                arguments.AddRange(["-Wl,-Bdynamic", "-lxslt", "-lxml2"]);
            }
            if (usesUuid) arguments.Add("-lbcrypt");
            if (usesCompression) arguments.Add("-lz");
            arguments.Add("-lm");
            arguments.AddRange(["-o", compilerOutput]);
            ClangCompilationResult wslLink = await RunCompilerAsync(CreateStartInfo(arguments), output, cancellationToken, outputReceived).ConfigureAwait(false);
            return new ClangCompilationResult(output, wslLink.ExitCode, combinedStandardOutput + wslLink.StandardOutput,
                combinedStandardError + wslLink.StandardError);
        }

        string compilerObject = CompilerPath(obj);
        List<string> compileArguments = [.. common];
        if (usesGraphics)
        {
            string? includeDirectory = _sdlIncludeDirectory ?? Environment.GetEnvironmentVariable("SDL2_INCLUDE_DIR");
            if (!string.IsNullOrWhiteSpace(includeDirectory)) compileArguments.AddRange(["-I", CompilerPath(includeDirectory)]);
        }
        if (usesXml) AddXmlIncludeDirectory(compileArguments, UsesWsl);
        compileArguments.AddRange(["-c", compilerSource, "-o", compilerObject]);
        ClangCompilationResult compile = await RunCompilerAsync(CreateStartInfo(compileArguments), output, cancellationToken, outputReceived).ConfigureAwait(false);
        if (!compile.Succeeded) return compile;

        List<string> linkObjects = [compilerObject];
        if (usesSqlite)
        {
            string sqliteObject = Path.Combine(Path.GetDirectoryName(obj)!, "sqlite3" + Path.GetExtension(obj));
            List<string> sqliteCompileArguments = [.. common, "-Wno-sign-compare", "-Wno-unused-variable", "-Wno-unused-function", "-Wno-unused-but-set-variable",
                .. SqliteDefines.Select(value => "-D" + value), "-c", CompilerPath(sqliteSource), "-o", CompilerPath(sqliteObject)];
            ClangCompilationResult sqliteCompile = await RunCompilerAsync(CreateStartInfo(sqliteCompileArguments), output, cancellationToken, outputReceived).ConfigureAwait(false);
            if (!sqliteCompile.Succeeded) return new ClangCompilationResult(output, sqliteCompile.ExitCode,
                compile.StandardOutput + sqliteCompile.StandardOutput, compile.StandardError + sqliteCompile.StandardError);
            linkObjects.Add(CompilerPath(sqliteObject));
            compile = new ClangCompilationResult(output, 0, compile.StandardOutput + sqliteCompile.StandardOutput, compile.StandardError + sqliteCompile.StandardError);
        }

        List<string> linkArguments = [.. common];
        bool windowsTarget = IsWindowsTarget(TargetTriple);
        if (windowsTarget) linkArguments.AddRange(["-static", "-Wl,/OPT:REF,/OPT:ICF"]);
        else
        {
            linkArguments.AddRange(["-Wl,--gc-sections", "-s"]);
            if (!usesGraphics && !usesXml) linkArguments.Add("-static");
        }
        linkArguments.AddRange([.. linkObjects, "-o", compilerOutput]);
        if (usesGraphics)
        {
            string? includeDirectory = _sdlIncludeDirectory ?? Environment.GetEnvironmentVariable("SDL2_INCLUDE_DIR");
            if (!string.IsNullOrWhiteSpace(includeDirectory)) linkArguments.AddRange(["-I", CompilerPath(includeDirectory)]);
            string? libraryDirectory = _sdlLibraryDirectory ?? Environment.GetEnvironmentVariable("SDL2_LIB_DIR");
            if (!string.IsNullOrWhiteSpace(libraryDirectory)) linkArguments.AddRange(["-L", CompilerPath(libraryDirectory)]);
            if (!windowsTarget) linkArguments.Add("-Wl,-Bdynamic");
            linkArguments.Add("-lSDL2");
        }
        if (usesXml)
        {
            AddXmlLibraryDirectory(linkArguments, UsesWsl);
            if (!windowsTarget) linkArguments.Add("-Wl,-Bdynamic");
            linkArguments.AddRange(["-lxslt", "-lxml2"]);
        }
        if (usesUuid) linkArguments.Add("-lbcrypt");
        if (usesCompression) linkArguments.Add("-lz");
        if (!windowsTarget) linkArguments.Add("-lm");
        ClangCompilationResult link = await RunCompilerAsync(CreateStartInfo(linkArguments), output, cancellationToken, outputReceived).ConfigureAwait(false);
        if (link.Succeeded && usesGraphics && !UsesWsl && IsWindowsTarget(TargetTriple))
            CopySdl2Runtime(output);
        return new ClangCompilationResult(output, link.ExitCode, compile.StandardOutput + link.StandardOutput, compile.StandardError + link.StandardError);
    }

    private void AddXmlIncludeDirectory(List<string> arguments, bool wsl)
    {
        string? includeDirectory = Environment.GetEnvironmentVariable("XML_INCLUDE_DIR");
        if (string.IsNullOrWhiteSpace(includeDirectory) && (wsl || !OperatingSystem.IsWindows())) includeDirectory = "/usr/include/libxml2";
        if (string.IsNullOrWhiteSpace(includeDirectory))
            throw new InvalidOperationException("XML runtime headers were not configured. Set XML_INCLUDE_DIR to the directory containing libxml/parser.h.");
        arguments.AddRange(["-I", CompilerPath(includeDirectory)]);
    }

    private void AddXmlLibraryDirectory(List<string> arguments, bool wsl)
    {
        string? libraryDirectory = Environment.GetEnvironmentVariable("XML_LIB_DIR");
        if (string.IsNullOrWhiteSpace(libraryDirectory)) return;
        arguments.AddRange(["-L", CompilerPath(libraryDirectory)]);
    }

    private void CopySdl2Runtime(string executablePath)
    {
        string? libraryDirectory = _sdlLibraryDirectory ?? Environment.GetEnvironmentVariable("SDL2_LIB_DIR");
        if (string.IsNullOrWhiteSpace(libraryDirectory))
            throw new InvalidOperationException("SDL2 is linked, but its library directory is not configured, so SDL2.dll cannot be staged beside the executable.");

        string runtimePath = Path.Combine(libraryDirectory, "SDL2.dll");
        if (!File.Exists(runtimePath))
            throw new FileNotFoundException("SDL2 is linked, but SDL2.dll was not found in the configured library directory.", runtimePath);

        string destination = Path.Combine(Path.GetDirectoryName(executablePath)!, "SDL2.dll");
        if (!string.Equals(Path.GetFullPath(runtimePath), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            File.Copy(runtimePath, destination, overwrite: true);
    }

    public async Task<ClangCompilationResult> GenerateAssemblyAsync(string cSourcePath, string assemblyPath, bool usesGraphics,
        CancellationToken cancellationToken = default, bool usesSqlite = false, Action<string>? outputReceived = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cSourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyPath);
        if (UsesMsvc) throw new NotSupportedException("Assembly output requires Clang. Select Clang instead of cl.exe in Compiler & Language Settings.");

        string source = Path.GetFullPath(cSourcePath);
        string output = Path.GetFullPath(assemblyPath);
        string sqliteSource = Path.Combine(Path.GetDirectoryName(source)!, "sqlite3.c");
        if (!File.Exists(source)) throw new FileNotFoundException("Generated C source was not found.", source);
        string generatedSource = File.ReadAllText(source);
        bool usesThreading = generatedSource.Contains("#include <pthread.h>", StringComparison.Ordinal);
        bool usesXml = generatedSource.Contains("#include <libxml/parser.h>", StringComparison.Ordinal);
        if (usesSqlite && !File.Exists(sqliteSource)) throw new FileNotFoundException("SQLite was selected, but sqlite3.c was not prepared in the generated source directory.", sqliteSource);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);

        List<string> common = ["-std=c11", "-O1", "-Wall", "-Wextra"];
        if (IsWindowsTarget(TargetTriple)) common.Add("-D_CRT_SECURE_NO_WARNINGS");
        else common.Add("-D_POSIX_C_SOURCE=200809L");
        if (usesThreading && !IsWindowsTarget(TargetTriple)) common.Add("-pthread");
        if (TargetTriple is not null) common.AddRange(["--target", TargetTriple]);
        if (_sysroot is not null) common.Add($"--sysroot={CompilerPath(_sysroot)}");
        if (usesGraphics)
        {
            string? includeDirectory = _sdlIncludeDirectory ?? Environment.GetEnvironmentVariable("SDL2_INCLUDE_DIR");
            if (!string.IsNullOrWhiteSpace(includeDirectory)) common.AddRange(["-I", CompilerPath(includeDirectory)]);
        }
        if (usesXml) AddXmlIncludeDirectory(common, UsesWsl);

        List<string> sourceArguments = [.. common, "-S", CompilerPath(source), "-o", CompilerPath(output)];
        ClangCompilationResult generatedC = await RunCompilerAsync(CreateStartInfo(sourceArguments), output, cancellationToken, outputReceived).ConfigureAwait(false);
        if (!generatedC.Succeeded || !usesSqlite) return generatedC;

        string sqliteAssembly = Path.ChangeExtension(output, ".sqlite.s");
        List<string> sqliteArguments = [.. common, "-Wno-sign-compare", "-Wno-unused-variable", "-Wno-unused-function", "-Wno-unused-but-set-variable",
            .. SqliteDefines.Select(value => "-D" + value), "-S", CompilerPath(sqliteSource), "-o", CompilerPath(sqliteAssembly)];
        ClangCompilationResult generatedSqlite = await RunCompilerAsync(CreateStartInfo(sqliteArguments), sqliteAssembly, cancellationToken, outputReceived).ConfigureAwait(false);
        return new ClangCompilationResult(output, generatedSqlite.ExitCode,
            generatedC.StandardOutput + generatedSqlite.StandardOutput,
            generatedC.StandardError + generatedSqlite.StandardError);
    }

    private ProcessStartInfo CreateStartInfo(IEnumerable<string> arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = UsesWsl ? "wsl.exe" : Executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (UsesWsl)
        {
            startInfo.ArgumentList.Add("--distribution");
            startInfo.ArgumentList.Add(_wslDistribution!);
            startInfo.ArgumentList.Add("--exec");
            startInfo.ArgumentList.Add(Executable);
        }
        foreach (string argument in arguments) startInfo.ArgumentList.Add(UsesWsl ? ToWslPathIfWindows(argument) : argument);
        return startInfo;
    }

    private async Task<ClangCompilationResult> RunCompilerAsync(ProcessStartInfo startInfo, string outputPath,
        CancellationToken cancellationToken, Action<string>? outputReceived = null)
    {
        if (RequiresVisualStudioEnvironment) await ConfigureVisualStudioEnvironmentAsync(startInfo, cancellationToken).ConfigureAwait(false);
        outputReceived?.Invoke($"Command line: {FormatCommandLine(startInfo)}{Environment.NewLine}");
        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        try
        {
            if (!process.Start()) throw new InvalidOperationException($"Could not start compiler process '{Executable}'.");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new InvalidOperationException(UsesWsl
                ? $"WSL or compiler '{Executable}' could not be started. Confirm WSL is installed and that this compiler is installed in {_wslDistribution}."
                : $"C compiler '{Executable}' could not be started. Install LLVM Clang or configure a valid compiler executable in KatjeCompiler's C Compiler Settings.", exception);
        }
        Task<string> stdoutTask = PumpOutputAsync(process.StandardOutput, outputReceived);
        Task<string> stderrTask = PumpOutputAsync(process.StandardError, outputReceived);
        try { await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
            throw;
        }
        await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
        string stdout = await stdoutTask.ConfigureAwait(false);
        string stderr = await stderrTask.ConfigureAwait(false);
        if (UsesWsl && process.ExitCode != 0 && stderr.Contains("command not found", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Compiler '{Executable}' was not found in WSL distribution '{_wslDistribution}'. Install it there (for Ubuntu, run: sudo apt update && sudo apt install clang).");
        return new ClangCompilationResult(outputPath, process.ExitCode, stdout, stderr);
    }

    private static string FormatCommandLine(ProcessStartInfo startInfo) =>
        string.Join(" ", new[] { startInfo.FileName }.Concat(startInfo.ArgumentList).Select(QuoteCommandArgument));

    private static string QuoteCommandArgument(string argument)
    {
        if (argument.Length > 0 && !argument.Any(character => char.IsWhiteSpace(character) || character == '"')) return argument;
        var quoted = new StringBuilder("\"");
        int backslashes = 0;
        foreach (char character in argument)
        {
            if (character == '\\') { backslashes++; continue; }
            if (character == '"') quoted.Append('\\', backslashes * 2 + 1).Append('"');
            else quoted.Append('\\', backslashes).Append(character);
            backslashes = 0;
        }
        quoted.Append('\\', backslashes * 2).Append('"');
        return quoted.ToString();
    }

    private static async Task<string> PumpOutputAsync(StreamReader reader, Action<string>? outputReceived)
    {
        var captured = new StringBuilder();
        char[] buffer = new char[2048];
        while (true)
        {
            int count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false);
            if (count == 0) return captured.ToString();
            string chunk = new(buffer, 0, count);
            captured.Append(chunk);
            outputReceived?.Invoke(chunk);
        }
    }

    private string CompilerPath(string path) => UsesWsl ? ToWslPathIfWindows(path) : path;

    private static string NormalizeConfiguredPath(string path, bool isWsl)
    {
        string trimmed = path.Trim();
        return isWsl && !Path.IsPathRooted(trimmed) ? trimmed : isWsl && trimmed.StartsWith('/') ? trimmed : Path.GetFullPath(trimmed);
    }

    private static string ToWslPathIfWindows(string value)
    {
        if (value.Length < 3 || !char.IsAsciiLetter(value[0]) || value[1] != ':' || value[2] is not ('\\' or '/')) return value;
        return $"/mnt/{char.ToLowerInvariant(value[0])}/{value[3..].Replace('\\', '/') }";
    }

    private static string FindDefaultCompiler()
    {
        string fileName = OperatingSystem.IsWindows() ? "clang.exe" : "clang";
        string? fromPath = FindOnPath(fileName);
        if (fromPath is not null) return fromPath;

        foreach (string? root in new[] { Environment.GetEnvironmentVariable("LLVM_HOME"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            string candidate = Path.Combine(root, "LLVM", "bin", fileName);
            if (File.Exists(candidate)) return candidate;
        }

        if (OperatingSystem.IsWindows())
        {
            string? installation = FindVisualStudioInstallation();
            if (installation is not null)
            {
                string clang = Path.Combine(installation, "VC", "Tools", "Llvm", "bin", fileName);
                if (File.Exists(clang)) return clang;
                string msvcRoot = Path.Combine(installation, "VC", "Tools", "MSVC");
                if (Directory.Exists(msvcRoot))
                {
                    string? compiler = Directory.GetDirectories(msvcRoot)
                        .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                        .Select(path => Path.Combine(path, "bin", "Hostx64", "x64", "cl.exe"))
                        .FirstOrDefault(File.Exists);
                    if (compiler is not null) return compiler;
                }
            }
            string? cl = FindOnPath("cl.exe");
            if (cl is not null) return cl;
        }
        return fileName;
    }

    private static string? FindOnPath(string fileName)
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path)) return null;
        foreach (string directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate = Path.Combine(directory.Trim('"'), fileName);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static string? FindVisualStudioInstallation()
    {
        string? programFilesX86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
        if (string.IsNullOrWhiteSpace(programFilesX86)) return null;
        string vswhere = Path.Combine(programFilesX86, "Microsoft Visual Studio", "Installer", "vswhere.exe");
        if (!File.Exists(vswhere)) return null;
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = vswhere,
            Arguments = "-latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        });
        if (process is null) return null;
        string installation = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return process.ExitCode == 0 && Directory.Exists(installation) ? installation : null;
    }

    private static async Task ConfigureVisualStudioEnvironmentAsync(ProcessStartInfo compiler, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows() || (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VCToolsInstallDir")) &&
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("INCLUDE")))) return;

        string? installation = FindVisualStudioInstallation();
        if (installation is null) throw new InvalidOperationException("The selected compiler needs a Visual Studio C++ toolchain, but none was found. Install the Visual Studio Desktop development with C++ workload.");
        string vcvars = Path.Combine(installation, "VC", "Auxiliary", "Build", "vcvars64.bat");
        if (!File.Exists(vcvars)) throw new FileNotFoundException("Visual Studio's x64 compiler environment script was not found.", vcvars);

        string command = $"/d /c call \"{vcvars}\" >nul && set";
        var environmentStart = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
            Arguments = command,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        string? installerDirectory = Path.GetDirectoryName(Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? string.Empty,
            "Microsoft Visual Studio", "Installer", "vswhere.exe"));
        if (!string.IsNullOrWhiteSpace(installerDirectory))
            environmentStart.Environment["PATH"] = installerDirectory + Path.PathSeparator + environmentStart.Environment["PATH"];
        using var process = Process.Start(environmentStart)
            ?? throw new InvalidOperationException("Could not start the Visual Studio compiler environment.");
        string environment = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        string errors = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        if (process.ExitCode != 0) throw new InvalidOperationException($"Visual Studio could not initialize the C compiler environment: {errors}");
        foreach (string line in environment.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = line.IndexOf('=');
            if (separator > 0) compiler.Environment[line[..separator]] = line[(separator + 1)..];
        }
    }

    private static readonly string[] SqliteDefines = [
        "SQLITE_THREADSAFE=0", "SQLITE_DEFAULT_MEMSTATUS=0", "SQLITE_OMIT_DEPRECATED", "SQLITE_OMIT_SHARED_CACHE",
        "SQLITE_OMIT_PROGRESS_CALLBACK", "SQLITE_OMIT_DECLTYPE", "SQLITE_DQS=0"];

    private static bool IsWindowsTarget(string? targetTriple)
    {
        if (string.IsNullOrWhiteSpace(targetTriple)) return OperatingSystem.IsWindows();
        return targetTriple.Contains("windows", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("mingw", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("msvc", StringComparison.OrdinalIgnoreCase);
    }
}
