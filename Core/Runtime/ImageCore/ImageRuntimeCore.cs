namespace RuntimeCore.Image;

public sealed class ImageRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = ["rb_image_draw_bmp", "rb_image_save_png"];
    private static readonly string[] BasicNames = ["IMAGE_DRAW_BMP", "IMAGE_SAVE_PNG"];
    private static readonly string[] PascalNames = ["ImageDrawBMP", "ImageSavePNG"];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = () => DefineBinding("basic", BasicNames, "String", "Integer"),
            ["c"] = () => DefineBinding("c", Functions, "const char *", "int"),
            ["pascal"] = () => DefineBinding("pascal", PascalNames, "String", "Integer")
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "image", "Images", "Load BMP images into the GraphicsCore drawing area and save the current picture as PNG.", ["graphics"], Functions,
        RequiresGraphics: true, SupportedLanguageIds: ["basic", "c", "pascal"]);

    private static RuntimeLanguageBinding DefineBinding(string languageId, IReadOnlyList<string> names, string text, string integer) =>
        new(languageId, [], [
            new(RuntimeLanguageMemberKind.Function, names[0], [new("path", text), new("x", integer), new("y", integer)], "Boolean",
                "Load a BMP picture and draw it at the given bottom-left coordinates. Pixels are fitted to the current graphics palette.", Functions[0]),
            new(RuntimeLanguageMemberKind.Function, names[1], [new("path", text)], "Boolean",
                "Save the current graphics picture as an 8-bit PNG file.", Functions[1])
        ]);

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        static int rb_image_draw_bmp(const char *path, int x, int y) { return rb_graphics_draw_bmp(path, x, y); }
        static int rb_image_save_png(const char *path) { return rb_graphics_save_png(path); }
        """;
}
