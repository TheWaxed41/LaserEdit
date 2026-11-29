using UnityEngine;

namespace LaserEdit
{
    /// <summary>KSP.log lines tagged [LaserEdit], so problems can be found in a player's log.</summary>
    internal static class Log
    {
        const string Tag = "[LaserEdit] ";
        public static void Info(string msg) => Debug.Log(Tag + msg);
        public static void Warn(string msg) => Debug.LogWarning(Tag + msg);
        public static void Error(string msg) => Debug.LogError(Tag + msg);
    }
}
