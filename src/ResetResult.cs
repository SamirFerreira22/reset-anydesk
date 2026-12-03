using System.Collections.Generic;

namespace ResetAnyDesk
{
    public sealed class ResetResult
    {
        internal const int MaxErrorDetails = 5;
        public int Found;
        public int ErrorCount { get; internal set; }
        public readonly List<string> Errors = new List<string>();

        internal void AddError(string message)
        {
            ErrorCount++;
            if (Errors.Count < MaxErrorDetails) Errors.Add(message);
        }
    }
}
