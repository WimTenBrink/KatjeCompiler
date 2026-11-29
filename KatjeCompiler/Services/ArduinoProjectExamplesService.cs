namespace KatjeCompiler.Services;

public sealed record ArduinoProjectExample(
    string Id,
    string Name,
    string BoardName,
    string BoardFqbn,
    string Description,
    IReadOnlyDictionary<string, string> SourceFiles)
{
    public string SuggestedProjectName => $"Example-{Id}";
    public string Preview => string.Join($"{Environment.NewLine}{Environment.NewLine}",
        SourceFiles.OrderBy(file => file.Key.Equals("setup.c", StringComparison.OrdinalIgnoreCase) ? 0 :
                file.Key.Equals("main.c", StringComparison.OrdinalIgnoreCase) ? 1 : 2)
            .ThenBy(file => file.Key, StringComparer.OrdinalIgnoreCase)
            .Select(file => $"// ===== {file.Key} ====={Environment.NewLine}{file.Value}"));
}

public sealed class ArduinoProjectExamplesService
{
    private static readonly IReadOnlyList<ArduinoProjectExample> Examples =
    [
        new ArduinoProjectExample("pico-serial-led", "Pico - LED and USB Serial", "Raspberry Pi Pico (RP2040 core)",
            "rp2040:rp2040:rpipico",
            "Blink the onboard LED and report the device over USB serial. Uses the community RP2040 Arduino core.",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["setup.c"] = "void setup()\n{\n    pinMode(LED_BUILTIN, OUTPUT);\n    Serial.begin(115200);\n    while (!Serial && millis() < 3000)\n    {\n        delay(10);\n    }\n    Serial.println(\"Pico ready\");\n}\n",
                ["main.c"] = "void loop()\n{\n    digitalWrite(LED_BUILTIN, HIGH);\n    Serial.println(\"LED on\");\n    delay(500);\n    digitalWrite(LED_BUILTIN, LOW);\n    Serial.println(\"LED off\");\n    delay(500);\n}\n"
            }),
        new ArduinoProjectExample("pico-w-wifi", "Pico W - Wi-Fi and USB Serial", "Raspberry Pi Pico W (RP2040 core)",
            "rp2040:rp2040:rpipicow",
            "Connect a Pico W to Wi-Fi and report its assigned address over USB serial. Replace the example credentials before use.",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["setup.c"] = "#include <WiFi.h>\n\nconst char* WIFI_SSID = \"YOUR_WIFI_NAME\";\nconst char* WIFI_PASSWORD = \"YOUR_WIFI_PASSWORD\";\n\nvoid setup()\n{\n    Serial.begin(115200);\n    WiFi.begin(WIFI_SSID, WIFI_PASSWORD);\n    Serial.print(\"Connecting to Wi-Fi\");\n    while (WiFi.status() != WL_CONNECTED)\n    {\n        delay(500);\n        Serial.print(\".\");\n    }\n    Serial.println();\n    Serial.print(\"IP address: \" );\n    Serial.println(WiFi.localIP());\n}\n",
                ["main.c"] = "void loop()\n{\n    if (WiFi.status() == WL_CONNECTED)\n    {\n        Serial.println(\"Wi-Fi connected\");\n    }\n    else\n    {\n        Serial.println(\"Wi-Fi disconnected\");\n    }\n    delay(5000);\n}\n"
            }),
        new ArduinoProjectExample("esp01-wifi-serial", "ESP-01 - Wi-Fi and Serial", "ESP-01 (ESP8266 core)",
            "esp8266:esp8266:esp01",
            "Connect an ESP-01 to Wi-Fi and print its address on the UART. ESP-01 GPIO is limited; avoid assuming the NodeMCU pin layout.",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["setup.c"] = "#include <ESP8266WiFi.h>\n\nconst char* WIFI_SSID = \"YOUR_WIFI_NAME\";\nconst char* WIFI_PASSWORD = \"YOUR_WIFI_PASSWORD\";\n\nvoid setup()\n{\n    Serial.begin(115200);\n    WiFi.mode(WIFI_STA);\n    WiFi.begin(WIFI_SSID, WIFI_PASSWORD);\n    Serial.print(\"Connecting to Wi-Fi\");\n    while (WiFi.status() != WL_CONNECTED)\n    {\n        delay(500);\n        Serial.print(\".\");\n    }\n    Serial.println();\n    Serial.print(\"IP address: \" );\n    Serial.println(WiFi.localIP());\n}\n",
                ["main.c"] = "void loop()\n{\n    Serial.print(\"RSSI: \" );\n    Serial.println(WiFi.RSSI());\n    delay(5000);\n}\n"
            }),
        new ArduinoProjectExample("nodemcu-wifi-led", "NodeMCU - Wi-Fi and LED", "NodeMCU ESP8266 (ESP8266 core)",
            "esp8266:esp8266:nodemcuv2",
            "Connect a NodeMCU ESP8266 to Wi-Fi, report its IP over serial, and blink the onboard LED (commonly GPIO 2 / D4, active-low). Replace the example credentials.",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["setup.c"] = "#include <ESP8266WiFi.h>\n\nconst char* WIFI_SSID = \"YOUR_WIFI_NAME\";\nconst char* WIFI_PASSWORD = \"YOUR_WIFI_PASSWORD\";\nconst int LED_PIN = 2; // GPIO 2, commonly labelled D4 on NodeMCU\n\nvoid setup()\n{\n    pinMode(LED_PIN, OUTPUT);\n    digitalWrite(LED_PIN, HIGH);\n    Serial.begin(115200);\n    WiFi.mode(WIFI_STA);\n    WiFi.begin(WIFI_SSID, WIFI_PASSWORD);\n    Serial.print(\"Connecting to Wi-Fi\");\n    while (WiFi.status() != WL_CONNECTED)\n    {\n        delay(500);\n        Serial.print(\".\");\n    }\n    Serial.println();\n    Serial.print(\"IP address: \" );\n    Serial.println(WiFi.localIP());\n}\n",
                ["main.c"] = "void loop()\n{\n    digitalWrite(LED_PIN, LOW);\n    Serial.println(\"LED on\");\n    delay(500);\n    digitalWrite(LED_PIN, HIGH);\n    Serial.println(\"LED off\");\n    delay(500);\n}\n"
            })
    ];

    public IReadOnlyList<ArduinoProjectExample> ListExamples() => Examples;

    public ArduinoProjectExample GetExample(string id) => Examples.FirstOrDefault(example =>
        example.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new KeyNotFoundException($"Arduino example '{id}' was not found.");
}
