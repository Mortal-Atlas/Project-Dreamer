namespace DreamMachine.Social
{
    public enum HolidayBeat : byte
    {
        None = 0,
        Countdown = 1,
        Ritual = 2,
        LookBack = 3
    }

    public struct Holiday
    {
        public int Id;
        public int DayOfYear;
        public int SeasonId;
        public int DecorationSetId;
        public int SongMotifId;
        public bool Personal;
        public byte Agent;
    }

    public struct HolidayNotice
    {
        public int HolidayId;
        public HolidayBeat Beat;
        public int SeasonId;
        public int DecorationSetId;
        public int SongMotifId;
        public bool Personal;
        public byte Agent;
    }

    /// <summary>360-day year so eight months is 240 days. Songs are ids only. No melody bytes.</summary>
    public static class TownCalendar
    {
        public const int DaysPerYear = 360;
        public const int CountdownDays = 3;

        public static readonly Holiday[] Year =
        {
            new Holiday { Id = 1, DayOfYear = 0, SeasonId = 0, DecorationSetId = 1, SongMotifId = 31, Personal = false, Agent = 255 },
            new Holiday { Id = 2, DayOfYear = 90, SeasonId = 1, DecorationSetId = 2, SongMotifId = 32, Personal = false, Agent = 255 },
            new Holiday { Id = 3, DayOfYear = 180, SeasonId = 2, DecorationSetId = 3, SongMotifId = 33, Personal = false, Agent = 255 },
            new Holiday { Id = 4, DayOfYear = 270, SeasonId = 3, DecorationSetId = 4, SongMotifId = 34, Personal = false, Agent = 255 },
            new Holiday { Id = 5, DayOfYear = 40, SeasonId = 0, DecorationSetId = 5, SongMotifId = 35, Personal = true, Agent = FamilySeats.Son },
            new Holiday { Id = 6, DayOfYear = 200, SeasonId = 2, DecorationSetId = 6, SongMotifId = 36, Personal = true, Agent = FamilySeats.Daughter }
        };

        public static int DayOfYear(int dayIndex)
        {
            if (dayIndex < 0) dayIndex = 0;
            return dayIndex % DaysPerYear;
        }

        public static int SeasonOf(int dayOfYear) => dayOfYear < 0 ? 0 : (dayOfYear / 90 > 3 ? 3 : dayOfYear / 90);

        public static int Delta(int today, int holidayDay)
        {
            int d = today - holidayDay;
            if (d > DaysPerYear / 2) d -= DaysPerYear;
            if (d < -DaysPerYear / 2) d += DaysPerYear;
            return d;
        }

        public static HolidayBeat BeatFor(int delta)
        {
            if (delta == 0) return HolidayBeat.Ritual;
            if (delta == 1) return HolidayBeat.LookBack;
            if (delta < 0 && delta >= -CountdownDays) return HolidayBeat.Countdown;
            return HolidayBeat.None;
        }

        public static bool Notice(int dayOfYear, out HolidayNotice notice)
        {
            notice = default;
            for (int i = 0; i < Year.Length; i++)
            {
                HolidayBeat beat = BeatFor(Delta(dayOfYear, Year[i].DayOfYear));
                if (beat == HolidayBeat.None) continue;
                if (notice.Beat == HolidayBeat.Ritual && beat != HolidayBeat.Ritual) continue;
                notice = new HolidayNotice
                {
                    HolidayId = Year[i].Id,
                    Beat = beat,
                    SeasonId = Year[i].SeasonId,
                    DecorationSetId = Year[i].DecorationSetId,
                    SongMotifId = Year[i].SongMotifId,
                    Personal = Year[i].Personal,
                    Agent = Year[i].Agent
                };
                if (beat == HolidayBeat.Ritual) return true;
            }
            return notice.Beat != HolidayBeat.None;
        }
    }
}
