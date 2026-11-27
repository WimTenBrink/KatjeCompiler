namespace KatjeCompiler.AI.Services;

public static class CurrentAiContext
{
    public static string AddFreshnessInstructions(string systemInstructions)
    {
        ArgumentNullException.ThrowIfNull(systemInstructions);
        string context = $"Current date and time: {DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)} " +
            $"(local time zone: {TimeZoneInfo.Local.Id}). Treat this as the current date and time. " +
            "For current or time-sensitive facts, use the most recent information available to you, including live data sources or tools when available. " +
            "State when current information cannot be verified; do not imply that you checked a live source if you did not.";
        return string.IsNullOrWhiteSpace(systemInstructions)
            ? context
            : $"{systemInstructions.Trim()}\n\n{context}";
    }

    public static string AddImageFreshnessContext(string imagePrompt)
    {
        ArgumentNullException.ThrowIfNull(imagePrompt);
        string context = $"Current date and time: {DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)} " +
            $"(local time zone: {TimeZoneInfo.Local.Id}). Use the most recent available information for any time-sensitive elements in this image request; " +
            "do not invent current facts when no live source is available. This is context only: do not render the date/time or add text unless requested.";
        return $"{imagePrompt.Trim()}\n\n{context}";
    }
}
