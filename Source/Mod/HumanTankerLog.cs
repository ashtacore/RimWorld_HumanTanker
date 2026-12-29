using Verse;

namespace HumanTanker.Mod;

public static class HumanTankerLog
{
    private const string Prefix = "[HumanTanker] ";

    public static void Debug(string message)
    {
        if (HumanTankerMod.Settings.DebugLogging)
        {
            Log.Message(Prefix + message);
        }
    }

    public static void Warning(string message)
    {
        Log.Warning(Prefix + message);
    }

    public static void Error(string message)
    {
        Log.Error(Prefix + message);
    }
}
