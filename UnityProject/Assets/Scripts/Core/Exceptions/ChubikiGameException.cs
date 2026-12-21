#nullable enable
using System;

namespace Chubiki.Exceptions
{
    /// <summary>
    /// Custom exception for invalid/missing dialogue data, records, or game state (R7).
    /// 100% Pure C# — portable to Unity without changes.
    /// </summary>
    public class ChubikiGameException : Exception
    {
        public string? Context { get; }

        public ChubikiGameException(string message)
            : base(message) { }

        public ChubikiGameException(string message, string context)
            : base(message) => Context = context;

        public ChubikiGameException(string message, Exception innerException)
            : base(message, innerException) { }

        public ChubikiGameException(string message, string context, Exception innerException)
            : base(message, innerException) => Context = context;
    }
}

