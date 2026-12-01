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
            ArduinoProjectWorkspaceService.Esp01Fqbn,
            "Connect an ESP-01 to Wi-Fi and print its address on the UART. ESP-01 GPIO is limited; avoid assuming the NodeMCU pin layout.",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["setup.c"] = "#include <ESP8266WiFi.h>\n\nconst char* WIFI_SSID = \"YOUR_WIFI_NAME\";\nconst char* WIFI_PASSWORD = \"YOUR_WIFI_PASSWORD\";\n\nvoid setup()\n{\n    Serial.begin(115200);\n    WiFi.mode(WIFI_STA);\n    WiFi.begin(WIFI_SSID, WIFI_PASSWORD);\n    Serial.print(\"Connecting to Wi-Fi\");\n    while (WiFi.status() != WL_CONNECTED)\n    {\n        delay(500);\n        Serial.print(\".\");\n    }\n    Serial.println();\n    Serial.print(\"IP address: \" );\n    Serial.println(WiFi.localIP());\n}\n",
                        ["main.c"] = "void loop()\n{\n    Serial.print(\"RSSI: \" );\n    Serial.println(WiFi.RSSI());\n    delay(5000);\n}\n"
                    }),
                new ArduinoProjectExample("esp01-dht11-web", "ESP-01 - DHT11 Web Thermometer", "ESP-01 (ESP8266 core)",
                    ArduinoProjectWorkspaceService.Esp01Fqbn,
                    "Serve current DHT11 temperature and humidity from an ESP-01 web page that refreshes every five seconds. Requires the DHT sensor library and Adafruit Unified Sensor. Connect DHT11 DATA to ESP-01 GPIO2 and power the sensor from 3.3 V; preserve the ESP-01 boot-strap levels.",
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["setup.c"] = "#include <ESP8266WiFi.h>\n#include <ESP8266WebServer.h>\n#include <DHT.h>\n\nconst char* WIFI_SSID = \"YOUR_WIFI_NAME\";\nconst char* WIFI_PASSWORD = \"YOUR_WIFI_PASSWORD\";\nconst uint8_t DHT_PIN = 2; // ESP-01 GPIO2; keep this pin HIGH during boot\n\nDHT dht(DHT_PIN, DHT11);\nESP8266WebServer server(80);\n\nvoid handleRoot()\n{\n    float humidity = dht.readHumidity();\n    float temperatureC = dht.readTemperature();\n    if (isnan(humidity) || isnan(temperatureC))\n    {\n        server.send(503, \"text/plain\", \"DHT11 reading failed. Please retry.\");\n        return;\n    }\n\n    String page = \"<!doctype html><html><head><meta charset='utf-8'>\";\n    page += \"<meta name='viewport' content='width=device-width, initial-scale=1'>\";\n    page += \"<meta http-equiv='refresh' content='5'><title>ESP-01 Sensor</title>\";\n    page += \"<style>body{font-family:Arial,sans-serif;text-align:center;margin:3em auto;max-width:32em}\";\n    page += \".value{font-size:2em}</style></head><body><h1>Room conditions</h1>\";\n    page += \"<p>Temperature</p><p class='value'>\" + String(temperatureC, 1) + \" &deg;C</p>\";\n    page += \"<p>Humidity</p><p class='value'>\" + String(humidity, 1) + \" %</p>\";\n    page += \"<p>Updated when this page loaded. Refreshes every 5 seconds.</p></body></html>\";\n    server.send(200, \"text/html; charset=utf-8\", page);\n}\n\nvoid setup()\n{\n    Serial.begin(115200);\n    dht.begin();\n    WiFi.mode(WIFI_STA);\n    WiFi.begin(WIFI_SSID, WIFI_PASSWORD);\n    Serial.print(\"Connecting to Wi-Fi\");\n    while (WiFi.status() != WL_CONNECTED)\n    {\n        delay(500);\n        Serial.print(\".\");\n    }\n    Serial.println();\n    Serial.print(\"Open http://\");\n    Serial.println(WiFi.localIP());\n    server.on(\"/\", handleRoot);\n    server.begin();\n    Serial.println(\"Web server ready; waiting for a browser request\");\n}\n",
                        ["main.c"] = "void loop()\n{\n    server.handleClient();\n    yield();\n}\n"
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
