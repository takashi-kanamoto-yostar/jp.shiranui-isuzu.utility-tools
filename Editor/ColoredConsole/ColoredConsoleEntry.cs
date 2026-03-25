using UnityEngine;

namespace IsuzuUtilityTools.ColoredConsole
{
    internal struct ColoredConsoleEntry
    {
        public string Message;
        public string StackTrace;
        public LogType Type;
        public string Tag;
        public double Timestamp;
        public int Count;
    }
}
