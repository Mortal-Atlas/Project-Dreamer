using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class TownWorldSmokeTests
    {
        [Test]
        public void StrollerPointsAndAWalkingStageTravelsOnFoot()
        {
            var mentor = new MentorPost { Seat = FamilySeats.Mother, BornAdult = true, CareUntilMilestone = 3 };
            Assert.IsTrue(mentor.BornAdult);
            Assert.IsTrue(mentor.GivesCare(0));
            Assert.IsFalse(mentor.GivesCare(3));

            Outing carried = Outing.Begin(LocationId.Home, LocationId.Store, 0);
            Assert.AreEqual(OutingKind.Stroller, carried.Kind);
            Assert.IsTrue(carried.PointAndName);
            Assert.AreEqual(TownLocations.Get(LocationId.Store).SceneName, "TownStore");
            Assert.AreEqual(3, TownLocations.Get(LocationId.Store).AmbientSoundBedId);
            bool arrived = false;
            for (int i = 0; i < 4 && !arrived; i++) arrived = carried.Step();
            Assert.IsTrue(arrived);
            Assert.AreEqual(LocationId.Store, carried.Here);

            Outing walking = Outing.Begin(LocationId.Home, LocationId.School, TownContract.WalkStage);
            Assert.AreEqual(OutingKind.WalkTogether, walking.Kind);
            Assert.IsFalse(walking.PointAndName);
            Assert.AreEqual(2, TownClock.DayIndex(WorldSimulation.DayLength * 2f));
        }

        [Test]
        public void LostChildReachesStaffAndCannotHappenTwice()
        {
            var director = new FamilyDirector();
            var lost = new LostEpisode { Enabled = true };
            Assert.IsFalse(lost.TryBegin(director, LocationId.Home, FamilySeats.Son, TownContract.WalkStage));
            Assert.IsTrue(lost.TryBegin(director, LocationId.Mall, FamilySeats.Son, TownContract.WalkStage));
            Assert.IsTrue(director.Comforting);
            int guard = 0;
            while (lost.Active && guard++ < 10) lost.Step();
            Assert.IsFalse(lost.Active);
            Assert.LessOrEqual(lost.Ticks, LostEpisode.MaxTicks);
            Assert.IsTrue(lost.WithStaff);
            Assert.IsTrue(lost.Reunited);
            Assert.IsTrue(lost.Comforted);
            Assert.IsTrue(lost.TalkAfter);
            Assert.IsFalse(lost.TryBegin(director, LocationId.Store, FamilySeats.Son, TownContract.WalkStage));
        }

        [Test]
        public void VisitorsWaitForAttachmentAndHolidaysMarkTheYear()
        {
            Assert.IsFalse(VisitorRoster.TryArrive(TownContract.AttachmentAgeDays - 1, 0, 3, out _));
            Assert.IsTrue(VisitorRoster.TryArrive(TownContract.AttachmentAgeDays, 0, 4, out VisitState visit));
            Assert.IsTrue(visit.ParentGreeted);
            Assert.IsTrue(VisitorRoster.MayTalkToChild(visit));
            Assert.AreEqual(21, VisitorRoster.All[0].SignatureMotifId);
            Assert.AreEqual(0, VisitorRoster.All[1].SignatureMotifId);
            Assert.IsTrue(VisitorRoster.TryLeave(ref visit, 8));
            Assert.IsTrue(visit.SaidGoodbye);
            Assert.IsFalse(visit.Present);

            Assert.AreEqual(FidelityTier.High, AdultState.Select(true, false, 20f));
            Assert.AreEqual(FidelityTier.High, AdultState.Select(false, true, TownContract.NearDistance));
            Assert.AreEqual(FidelityTier.Script, AdultState.Select(false, true, 9f));
            Assert.AreEqual(2, AdultState.PlanGoal(0.2f, 0.2f, 0.9f));
            Assert.IsFalse(new NoDialogueBrain().TryLine(1, 1, out _));

            Assert.IsTrue(TownCalendar.Notice(0, out HolidayNotice ritual));
            Assert.AreEqual(HolidayBeat.Ritual, ritual.Beat);
            Assert.AreEqual(1, ritual.DecorationSetId);
            Assert.Greater(ritual.SongMotifId, 0);
            Assert.IsTrue(TownCalendar.Notice(359, out HolidayNotice soon));
            Assert.AreEqual(HolidayBeat.Countdown, soon.Beat);
            Assert.IsTrue(TownCalendar.Notice(1, out HolidayNotice after));
            Assert.AreEqual(HolidayBeat.LookBack, after.Beat);
            Assert.IsTrue(TownCalendar.Notice(40, out HolidayNotice birthday));
            Assert.IsTrue(birthday.Personal);
            Assert.AreEqual(FamilySeats.Son, birthday.Agent);
        }
    }
}
