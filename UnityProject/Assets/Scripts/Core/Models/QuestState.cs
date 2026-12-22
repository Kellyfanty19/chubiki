namespace Chubiki.Models
{
    /// <summary>
    /// Quest progression state for each Chubik NPC (NotStarted -> Active -> Completed / Offended).
    /// </summary>
    public enum QuestState
    {
        NotStarted = 0,
        Active = 1,
        Completed = 2,
        Offended = 3
    }
}

