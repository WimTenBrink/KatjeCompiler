string samplePath = Path.Combine(AppContext.BaseDirectory, "hello.js");
string source = File.ReadAllText(samplePath);
Console.Write(new JavaScriptCore.JavaScriptLanguageCore().GenerateC(source));
