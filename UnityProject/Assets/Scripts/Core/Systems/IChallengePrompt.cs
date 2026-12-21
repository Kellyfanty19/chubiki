#nullable enable
using System.Collections.Generic;

namespace Chubiki.Systems
{
    /// <summary>
    /// UI-agnostic interface for interactive challenges so ChallengeManager stays 100% Pure C#.
    /// Implemented by ConsoleRenderer in .NET and by Unity UI / StoryController in Unity 2D.
    /// </summary>
    public interface IChallengePrompt
    {
        void ShowChallengeBanner(string title, string description);
        void ShowChallengeMessage(string message, string? hint = null);
        int AskChallengeOption(string prompt, IReadOnlyList<string> options);
    }
}

