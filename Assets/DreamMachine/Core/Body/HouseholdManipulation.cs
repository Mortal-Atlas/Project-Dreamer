using System;

namespace DreamMachine.Body
{
    public enum ManipulationIntent : byte { Explore, Carry, Drop, Throw, Stack, Open }
    public enum ManipulationPhase : byte { Reach, Lift, Carry, Swing, Settle, Finished }
    public enum ManipulationOutcome : byte { None, Miss, Slipped, Lifted, Carried, Dropped, Thrown, Stacked, Misplaced, Opened }
    public enum ManipulationInitiation : byte
    {
        ControlledMotor = 0,
        MentorPrompted = 1,
        SelfInitiated = 2,
        IndependentLearner = SelfInitiated,
        PeerPrompted = 3
    }

    // The controller receives only measured contact, motion and support. A request to
    // perform an action cannot declare that it succeeded.
    public sealed class HouseholdManipulation
    {
        public ManipulationIntent Intent { get; }
        public ManipulationInitiation Initiation { get; }
        public ManipulationPhase Phase { get; private set; }
        public ManipulationOutcome Outcome { get; private set; }
        public float Elapsed { get; private set; }
        public float PhaseSeconds { get; private set; }
        public float LiftMetres { get; private set; }
        public float CarryMetres { get; private set; }
        public float ReleaseSpeed { get; private set; }
        public bool Grasped { get; private set; }
        public bool Released { get; private set; }
        public bool HadImpact { get; private set; }
        public bool ReleasedFromLift { get; private set; }
        public bool Completed => Phase == ManipulationPhase.Finished;
        public bool CloseHand => !Released && !Completed;
        public const float LiftClearanceMetres = .018f;
        float _clearanceSeconds;

        public HouseholdManipulation(ManipulationIntent intent)
            : this(intent, ManipulationInitiation.ControlledMotor) { }

        public HouseholdManipulation(ManipulationIntent intent, ManipulationInitiation initiation)
        {
            Intent = intent;
            Initiation = initiation;
        }

        public void Advance(float dt, bool grip, float heightChange, float horizontalChange,
            float airborneReleaseSpeed, bool settled, bool hitSurface, bool stacked, bool opened, bool inReleaseRange)
        {
            if (Completed || dt <= 0f) return;
            Elapsed += dt;
            PhaseSeconds += dt;
            if (Intent == ManipulationIntent.Open)
            {
                if (opened) Finish(ManipulationOutcome.Opened);
                else if (Elapsed >= 2.8f) Finish(Grasped ? ManipulationOutcome.Misplaced : ManipulationOutcome.Miss);
                else Grasped |= grip;
                return;
            }
            if (Phase == ManipulationPhase.Reach)
            {
                if (grip)
                {
                    Grasped = true;
                    Next(ManipulationPhase.Lift);
                }
                else if (PhaseSeconds >= 2.2f) Finish(ManipulationOutcome.Miss);
                return;
            }
            if (Phase != ManipulationPhase.Settle)
            {
                if (!grip)
                {
                    Finish(ManipulationOutcome.Slipped);
                    return;
                }
                LiftMetres = Math.Max(LiftMetres, heightChange);
                CarryMetres = Math.Max(CarryMetres, horizontalChange);
            }

            switch (Phase)
            {
                case ManipulationPhase.Lift:
                    _clearanceSeconds = heightChange >= LiftClearanceMetres ? _clearanceSeconds + dt : 0f;
                    if (_clearanceSeconds >= .08f)
                    {
                        if (Intent == ManipulationIntent.Drop || Intent == ManipulationIntent.Explore)
                            Release(airborneReleaseSpeed);
                        else if (Intent == ManipulationIntent.Throw) Next(ManipulationPhase.Swing);
                        else Next(ManipulationPhase.Carry);
                    }
                    else if (PhaseSeconds >= 1.2f) Finish(ManipulationOutcome.Misplaced);
                    break;
                case ManipulationPhase.Carry:
                    if ((Intent == ManipulationIntent.Carry && CarryMetres >= .075f) ||
                        (Intent == ManipulationIntent.Stack && inReleaseRange) ||
                        PhaseSeconds >= (Intent == ManipulationIntent.Stack ? 2.2f : 1.55f))
                        Release(airborneReleaseSpeed);
                    break;
                case ManipulationPhase.Swing:
                    if (PhaseSeconds >= .18f && airborneReleaseSpeed >= .65f || PhaseSeconds >= .68f)
                        Release(airborneReleaseSpeed);
                    break;
                case ManipulationPhase.Settle:
                    HadImpact |= hitSurface;
                    if (PhaseSeconds >= .15f && settled && HadImpact || PhaseSeconds >= 2f)
                    {
                        bool landed = HadImpact && settled;
                        Finish(Intent switch
                        {
                            ManipulationIntent.Drop => landed && ReleasedFromLift ? ManipulationOutcome.Dropped : ManipulationOutcome.Misplaced,
                            ManipulationIntent.Throw => landed && ReleasedFromLift && ReleaseSpeed >= .65f ? ManipulationOutcome.Thrown : ManipulationOutcome.Misplaced,
                            ManipulationIntent.Stack => landed && stacked ? ManipulationOutcome.Stacked : ManipulationOutcome.Misplaced,
                            ManipulationIntent.Carry => CarryMetres >= .075f ? ManipulationOutcome.Carried : ManipulationOutcome.Misplaced,
                            _ => ManipulationOutcome.Lifted
                        });
                    }
                    break;
            }
        }

        void Release(float speed)
        {
            Released = true;
            ReleaseSpeed = speed;
            ReleasedFromLift = LiftMetres >= LiftClearanceMetres;
            Next(ManipulationPhase.Settle);
        }

        void Next(ManipulationPhase phase)
        {
            Phase = phase;
            PhaseSeconds = 0f;
        }

        void Finish(ManipulationOutcome outcome)
        {
            Outcome = outcome;
            Next(ManipulationPhase.Finished);
        }
    }
}
