using System;

namespace Chubiki.Models
{
    /// <summary>
    /// Result returned after completing or failing a character's mini-challenge.
    /// </summary>
    [Serializable]
    public class ChallengeOutcome
    {
        public bool IsSuccess { get; }
        public int MoodDelta { get; }
        public string Summary { get; }

        public ChallengeOutcome(bool isSuccess, int moodDelta, string summary)
        {
            IsSuccess = isSuccess;
            MoodDelta = moodDelta;
            Summary = summary;
        }
    }
}

