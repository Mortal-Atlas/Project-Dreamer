using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        string _audioPlace;

        void LateUpdate()
        {
            if (!_ready || _sim == null || _sim.Skeleton == null) return;
            if (Application.isBatchMode) return;
            DreamAudioRig rig = DreamAudioRig.Ensure();
            var home = _sim.Skeleton;
            int seats = HouseholdSkeleton.Seats;
            for (int i = 0; i < seats; i++)
            {
                Vector3 point = VoicePoint(i);
                var size = VoiceSize.FromRig(home.Motors[i].Rig);
                float loud = i <= FamilySeats.Mother ? 0.42f : 0.24f;
                VoiceParams frame = VoiceParams.From(home.Mouths[i], home.Voices[i].Shape, size, loud);
                if (home.HolidaySongId == HolidayMelody.NewYear && i == FamilySeats.Father)
                {
                    HolidayMelody.Apply(home.HolidaySongId, _sim.SimSeconds, ref frame);
                    frame.Loudness = 0.9f;
                }
                else if (home.HolidaySongId != 0 && i == FamilySeats.Mother)
                {
                    frame.Loudness = 0.16f;
                }
                rig.SetVoice(i, frame, point);
            }
            Vector3 ear = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            rig.PlayNearest(seats, ear);

            string place = PlaceId(home.Place);
            if (place != _audioPlace)
            {
                _audioPlace = place;
                rig.Ambience.TransitionTo(place, 0.6f);
            }
            int day = TownCalendar.DayOfYear(_sim.DayIndex);
            rig.Ambience.Director.SetSeason(TownCalendar.SeasonOf(day), home.HolidaySongId != 0);
        }

        Vector3 VoicePoint(int seat)
        {
            string key = FamilySeats.Keys[seat];
            if (_actors.TryGetValue(key, out Actor actor))
            {
                if (actor.Body != null) return actor.Body.transform.position + Vector3.up * 1.15f;
                return actor.Pos + Vector3.up * 1.15f;
            }
            return new Vector3((seat - 1.5f) * 0.8f, 1.15f, 0.4f);
        }

        static string PlaceId(LocationId id)
        {
            if (id == LocationId.School) return AmbienceDirector.School;
            if (id == LocationId.Store) return AmbienceDirector.Store;
            if (id == LocationId.Mall) return AmbienceDirector.Mall;
            if (id == LocationId.Beach) return AmbienceDirector.Beach;
            return AmbienceDirector.Home;
        }
    }
}
