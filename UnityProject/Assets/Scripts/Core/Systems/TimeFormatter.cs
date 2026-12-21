using System;

namespace Chubiki.Systems
{
    /// <summary>
    /// Formats elapsed durations in seconds, switching to minutes after 60s and hours after 3600s.
    /// Pure C# utility portable to both Console and Unity 2D.
    /// </summary>
    public static class TimeFormatter
    {
        public static string FormatDuration(double totalSeconds)
        {
            int total = Math.Max(0, (int)Math.Floor(totalSeconds));
            if (total < 60)
            {
                return $"{total}с";
            }

            if (total < 3600)
            {
                int minutes = total / 60;
                int seconds = total % 60;
                return $"{minutes}м {seconds:00}с";
            }

            int hours = total / 3600;
            int remMinutes = (total % 3600) / 60;
            int remSeconds = total % 60;
            return $"{hours}ч {remMinutes:00}м {remSeconds:00}с";
        }
    }
}

