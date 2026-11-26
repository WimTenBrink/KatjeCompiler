namespace KatjeCompiler.Core.Interpreter;

public sealed class VirtualScreen8Bit
{
    public const int Width = 640;
    public const int Height = 480;
    private static readonly byte[] LevelRgb = [0, 95, 135, 175, 215, 255];
    private static readonly IReadOnlyDictionary<char, byte[]> Glyphs = CreateGlyphs();
    private readonly byte[] _pixels = new byte[Width * Height];
    private readonly uint[] _palette = new uint[256];
    private int _lastX;
    private int _lastY;

    public VirtualScreen8Bit() => ResetPalette();

    public ReadOnlyMemory<byte> Pixels => _pixels;
    public ReadOnlyMemory<uint> Palette => _palette;
    public int LastX => _lastX;
    public int LastY => _lastY;

    public static byte[] GetGlyphRows(char character)
    {
        char normalized = char.ToUpperInvariant(character);
        return (Glyphs.TryGetValue(normalized, out byte[]? glyph) ? glyph : Glyphs['?']).ToArray();
    }

    public void Cls(byte color = 0)
    {
        Array.Fill(_pixels, color);
        _lastX = 0;
        _lastY = 0;
    }

    public void ResetPalette()
    {
        ReadOnlySpan<uint> basic = [
            0xFF000000, 0xFF0000AA, 0xFFAA0000, 0xFFAA00AA, 0xFF00AA00, 0xFF00AAAA, 0xFFAAAA00, 0xFFAAAAAA,
            0xFF000000, 0xFF0000FF, 0xFFFF0000, 0xFFFF00FF, 0xFF00FF00, 0xFF00FFFF, 0xFFFFFF00, 0xFFFFFFFF
        ];
        basic.CopyTo(_palette);
        int index = 16;
        for (int red = 0; red < 6; red++)
            for (int green = 0; green < 6; green++)
                for (int blue = 0; blue < 6; blue++)
                    _palette[index++] = Argb(LevelRgb[red], LevelRgb[green], LevelRgb[blue]);
        for (int shade = 0; shade < 24; shade++)
        {
            byte value = (byte)(8 + shade * 10);
            _palette[232 + shade] = Argb(value, value, value);
        }
        Cls();
    }

    public void SetPalette(int index, int red, int green, int blue)
    {
        ValidateColorIndex(index);
        _palette[index] = Argb(ClampByte(red), ClampByte(green), ClampByte(blue));
    }

    public void Pset(int x, int y, byte color)
    {
        _lastX = x;
        _lastY = y;
        if ((uint)x >= Width || (uint)y >= Height) return;
        _pixels[y * Width + x] = color;
    }

    public byte Point(int x, int y) => (uint)x < Width && (uint)y < Height ? _pixels[y * Width + x] : (byte)0;

    public void Line(int x1, int y1, int x2, int y2, byte color)
    {
        int dx = Math.Abs(x2 - x1), sx = x1 < x2 ? 1 : -1;
        int dy = -Math.Abs(y2 - y1), sy = y1 < y2 ? 1 : -1;
        int error = dx + dy;
        while (true)
        {
            Pset(x1, y1, color);
            if (x1 == x2 && y1 == y2) break;
            int doubled = error * 2;
            if (doubled >= dy) { error += dy; x1 += sx; }
            if (doubled <= dx) { error += dx; y1 += sy; }
        }
    }

    public void Draw(int dx, int dy, byte color) => Line(_lastX, _lastY, _lastX + dx, _lastY + dy, color);

    public void Box(int x1, int y1, int x2, int y2, byte color, bool fill = false)
    {
        int left = Math.Min(x1, x2), right = Math.Max(x1, x2);
        int top = Math.Min(y1, y2), bottom = Math.Max(y1, y2);
        if (fill)
        {
            int startX = Math.Max(0, left), endX = Math.Min(Width - 1, right);
            int startY = Math.Max(0, top), endY = Math.Min(Height - 1, bottom);
            if (endX < startX || endY < startY) return;
            for (int y = startY; y <= endY; y++) Array.Fill(_pixels, color, y * Width + startX, endX - startX + 1);
            _lastX = x2; _lastY = y2;
            return;
        }
        Line(left, top, right, top, color);
        Line(right, top, right, bottom, color);
        Line(right, bottom, left, bottom, color);
        Line(left, bottom, left, top, color);
    }

    public void Circle(int centerX, int centerY, int radius, byte color, bool fill = false)
    {
        if (radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));
        if (fill)
        {
            int top = Math.Max(0, centerY - radius), bottom = Math.Min(Height - 1, centerY + radius);
            for (int y = top; y <= bottom; y++)
            {
                int dy = y - centerY;
                int halfWidth = (int)Math.Floor(Math.Sqrt((double)radius * radius - (double)dy * dy));
                int left = Math.Max(0, centerX - halfWidth), right = Math.Min(Width - 1, centerX + halfWidth);
                if (right >= left) Array.Fill(_pixels, color, y * Width + left, right - left + 1);
            }
            return;
        }
        int x = radius, yOffset = 0, decision = 1 - radius;
        while (x >= yOffset)
        {
            Pset(centerX + x, centerY + yOffset, color); Pset(centerX + yOffset, centerY + x, color);
            Pset(centerX - yOffset, centerY + x, color); Pset(centerX - x, centerY + yOffset, color);
            Pset(centerX - x, centerY - yOffset, color); Pset(centerX - yOffset, centerY - x, color);
            Pset(centerX + yOffset, centerY - x, color); Pset(centerX + x, centerY - yOffset, color);
            yOffset++;
            if (decision < 0) decision += 2 * yOffset + 1;
            else { x--; decision += 2 * (yOffset - x) + 1; }
        }
    }

    public void DrawChar8x8(int column, int row, char character, byte foreground, byte background)
    {
        if ((uint)column >= 80 || (uint)row >= 60) return;
        char normalized = char.ToUpperInvariant(character);
        byte[] glyph = Glyphs.TryGetValue(normalized, out byte[]? value) ? value : Glyphs['?'];
        int left = column * 8, top = row * 8;
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                Pset(left + x, top + y, (glyph[y] & (1 << (7 - x))) != 0 ? foreground : background);
    }

    private static uint Argb(byte red, byte green, byte blue) => 0xFF000000 | (uint)(red << 16) | (uint)(green << 8) | blue;
    private static byte ClampByte(int value) => (byte)Math.Clamp(value, 0, 255);
    private static void ValidateColorIndex(int index) { if ((uint)index > 255) throw new ArgumentOutOfRangeException(nameof(index)); }

    private static IReadOnlyDictionary<char, byte[]> CreateGlyphs()
    {
        string[] chars = [
            "A:01110,10001,10001,11111,10001,10001,10001,00000", "B:11110,10001,10001,11110,10001,10001,11110,00000",
            "C:01111,10000,10000,10000,10000,10000,01111,00000", "D:11110,10001,10001,10001,10001,10001,11110,00000",
            "E:11111,10000,10000,11110,10000,10000,11111,00000", "F:11111,10000,10000,11110,10000,10000,10000,00000",
            "G:01111,10000,10000,10111,10001,10001,01111,00000", "H:10001,10001,10001,11111,10001,10001,10001,00000",
            "I:11111,00100,00100,00100,00100,00100,11111,00000", "J:00111,00010,00010,00010,10010,10010,01100,00000",
            "K:10001,10010,10100,11000,10100,10010,10001,00000", "L:10000,10000,10000,10000,10000,10000,11111,00000",
            "M:10001,11011,10101,10101,10001,10001,10001,00000", "N:10001,11001,10101,10011,10001,10001,10001,00000",
            "O:01110,10001,10001,10001,10001,10001,01110,00000", "P:11110,10001,10001,11110,10000,10000,10000,00000",
            "Q:01110,10001,10001,10001,10101,10010,01101,00000", "R:11110,10001,10001,11110,10100,10010,10001,00000",
            "S:01111,10000,10000,01110,00001,00001,11110,00000", "T:11111,00100,00100,00100,00100,00100,00100,00000",
            "U:10001,10001,10001,10001,10001,10001,01110,00000", "V:10001,10001,10001,10001,10001,01010,00100,00000",
            "W:10001,10001,10001,10101,10101,10101,01010,00000", "X:10001,10001,01010,00100,01010,10001,10001,00000",
            "Y:10001,10001,01010,00100,00100,00100,00100,00000", "Z:11111,00001,00010,00100,01000,10000,11111,00000",
            "0:01110,10001,10011,10101,11001,10001,01110,00000", "1:00100,01100,00100,00100,00100,00100,01110,00000",
            "2:01110,10001,00001,00010,00100,01000,11111,00000", "3:11110,00001,00001,01110,00001,00001,11110,00000",
            "4:00010,00110,01010,10010,11111,00010,00010,00000", "5:11111,10000,10000,11110,00001,00001,11110,00000",
            "6:01110,10000,10000,11110,10001,10001,01110,00000", "7:11111,00001,00010,00100,01000,01000,01000,00000",
            "8:01110,10001,10001,01110,10001,10001,01110,00000", "9:01110,10001,10001,01111,00001,00001,01110,00000",
            "?:01110,10001,00001,00010,00100,00000,00100,00000", ".:00000,00000,00000,00000,00000,00110,00110,00000",
            ",:00000,00000,00000,00000,00110,00110,00100,01000", "!:00100,00100,00100,00100,00100,00000,00100,00000",
            "-:00000,00000,00000,11111,00000,00000,00000,00000", "+:00000,00100,00100,11111,00100,00100,00000,00000",
            "=:00000,00000,11111,00000,11111,00000,00000,00000", "COLON:00000,00110,00110,00000,00110,00110,00000,00000",
            "(:00010,00100,01000,01000,01000,00100,00010,00000", "):01000,00100,00010,00010,00010,00100,01000,00000",
            "/:00001,00010,00010,00100,01000,01000,10000,00000", " :00000,00000,00000,00000,00000,00000,00000,00000"
        ];
        var glyphs = new Dictionary<char, byte[]>();
        foreach (string item in chars)
        {
            string[] parts = item.Split(':', 2);
            string[] rows = parts[1].Split(',');
            byte[] bitmap = rows.Select(row => Convert.ToByte(row, 2)).ToArray();
            glyphs.Add(parts[0] == "COLON" ? ':' : parts[0][0], bitmap);
        }
        return glyphs;
    }
}
