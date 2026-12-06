using System;
using System.IO;
using System.Numerics;

namespace DreamMachine.Sim
{
    public enum HouseholdBody : byte
    {
        Ball, Cards, BlockBase, BlockA, BlockB, Box, FoodContainer, Cup,
        RoundPiece, SquarePiece, LongPiece, BoxLid, RedBoat, StripedBoat,
        CedarLid, BasketLid, TrunkLid, PushWalker, Count
    }

    public readonly struct HouseholdBodyState
    {
        public readonly Vector3 Position, Velocity, AngularVelocity;
        public readonly Quaternion Rotation;
        public readonly bool Sleeping, Escaped;

        public HouseholdBodyState(Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 angularVelocity,
            bool sleeping, bool escaped)
        {
            Position = position;
            Rotation = rotation;
            Velocity = velocity;
            AngularVelocity = angularVelocity;
            Sleeping = sleeping;
            Escaped = escaped;
        }

        public bool Valid => Finite(Position) && Finite(Velocity) && Finite(AngularVelocity)
            && Math.Abs(Rotation.LengthSquared() - 1f) < .002f;

        static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

        internal void Write(BinaryWriter w)
        {
            Write(w, Position);
            w.Write(Rotation.X); w.Write(Rotation.Y); w.Write(Rotation.Z); w.Write(Rotation.W);
            Write(w, Velocity);
            Write(w, AngularVelocity);
            w.Write(Sleeping);
            w.Write(Escaped);
        }

        static void Write(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        internal static HouseholdBodyState Read(BinaryReader r)
        {
            var state = new HouseholdBodyState(ReadVector(r),
                new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                ReadVector(r), ReadVector(r), r.ReadBoolean(), r.ReadBoolean());
            if (!state.Valid) throw new InvalidDataException("Invalid household rigidbody state.");
            return state;
        }
    }

    [Flags]
    public enum NativeMotionChange
    {
        None = 0, Position = 1, Rotation = 2, LinearVelocity = 4, AngularVelocity = 8, Attachment = 16
    }

    public static class NativeMotionCheck
    {
        public static NativeMotionChange Compare(in HouseholdBodyState before, in HouseholdBodyState after,
            float elapsed, int attachmentBefore, int attachmentAfter)
        {
            if (!before.Valid || !after.Valid || !float.IsFinite(elapsed) || elapsed < 0f)
                return NativeMotionChange.None;

            NativeMotionChange changes = attachmentBefore != attachmentAfter
                ? NativeMotionChange.Attachment : NativeMotionChange.None;
            float speed = Math.Min(16f, Math.Max(before.Velocity.Length(), after.Velocity.Length()));
            float spin = Math.Min(40f, Math.Max(before.AngularVelocity.Length(), after.AngularVelocity.Length()));
            if (Vector3.Distance(before.Position, after.Position) > .18f + speed * elapsed * 1.35f)
                changes |= NativeMotionChange.Position;
            float cosine = Math.Min(1f, Math.Abs(Quaternion.Dot(before.Rotation, after.Rotation)));
            if (2f * MathF.Acos(cosine) > .55f + spin * elapsed * 1.35f)
                changes |= NativeMotionChange.Rotation;
            if (Vector3.Distance(before.Velocity, after.Velocity) > 2.5f + elapsed * 65f)
                changes |= NativeMotionChange.LinearVelocity;
            if (Vector3.Distance(before.AngularVelocity, after.AngularVelocity) > 8f + elapsed * 120f)
                changes |= NativeMotionChange.AngularVelocity;
            return changes;
        }
    }

    public sealed partial class HouseholdLife
    {
        HouseholdBodyState?[] _physicalBodies;
        int[,] _physicalContactTicks;

        public bool ReadPhysicalBody(HouseholdBody body, out HouseholdBodyState state)
        {
            var sample = (uint)body < (uint)HouseholdBody.Count ? _physicalBodies?[(int)body] : null;
            state = sample.GetValueOrDefault();
            return sample.HasValue;
        }

        public void ObservePhysicalBody(HouseholdBody body, HouseholdBodyState state)
        {
            if ((uint)body >= (uint)HouseholdBody.Count || !state.Valid)
                throw new ArgumentException("Invalid household physics observation.");
            _physicalBodies ??= new HouseholdBodyState?[(int)HouseholdBody.Count];
            _physicalBodies[(int)body] = state;
        }

        public void ObserveObjectContact(int actor, HouseholdBody body)
        {
            if ((uint)actor >= (uint)PersonCount || (uint)body >= (uint)HouseholdBody.Count ||
                (body == HouseholdBody.Ball && BallTransferRunning)) return;
            Person person = _people[actor];
            if (person.Phase != HomePhase.Act) return;
            _physicalContactTicks ??= new int[PersonCount, (int)HouseholdBody.Count];
            _physicalContactTicks[actor, (int)body] = _world.TickCount + 1;
        }

        bool RecentObjectContact(int actor, HouseholdBody body, int tick)
        {
            int stamp = _physicalContactTicks?[actor, (int)body] ?? 0;
            return stamp > 0 && tick + 1 - stamp <= 30;
        }

        static bool IsNativeManipulation(HomeActivity activity) =>
            activity is HomeActivity.Roll or HomeActivity.Stack or HomeActivity.Sort or HomeActivity.Tidy
                or HomeActivity.Open or HomeActivity.Close;

        bool MeasureManipulation(int actor, Person person, Item target, int tick)
        {
            switch (person.Activity)
            {
                case HomeActivity.Roll:
                    return RecentObjectContact(actor, HouseholdBody.Ball, tick) &&
                        ReadPhysicalBody(HouseholdBody.Ball, out var ball) && !ball.Escaped;
                case HomeActivity.Stack:
                    if (!ReadPhysicalBody(HouseholdBody.BlockBase, out var blockBase) || blockBase.Escaped) return false;
                    if (Stacked(HouseholdBody.BlockA, .075f) || Stacked(HouseholdBody.BlockB, .0675f))
                    {
                        target.Value = Math.Min(2, target.Value + 1);
                        return true;
                    }
                    return false;

                    bool Stacked(HouseholdBody part, float halfHeight)
                    {
                        if (!RecentObjectContact(actor, part, tick) || !ReadPhysicalBody(part, out var block) ||
                            block.Escaped || block.Velocity.LengthSquared() > .01f) return false;
                        Vector3 offset = block.Position - blockBase.Position;
                        return Math.Abs(offset.X) < .045f && Math.Abs(offset.Z) < .045f &&
                            Math.Abs(offset.Y - .15f - halfHeight) < .018f;
                    }

                case HomeActivity.Sort:
                    int cue = ShapeBoard.Cue(target.Value);
                    int socket = ShapeBoard.Socket(cue, ShapeBoard.Rotation(target.Value));
                    var piece = (HouseholdBody)((int)HouseholdBody.RoundPiece + cue);
                    if (!RecentObjectContact(actor, piece, tick) || !ReadPhysicalBody(piece, out var shape) ||
                        shape.Escaped || shape.Velocity.LengthSquared() > .01f) return false;
                    float socketX = target.X + (socket - 1) * .16f;
                    return Math.Abs(shape.Position.X - socketX) < .035f && Math.Abs(shape.Position.Z - target.Z + .03f) < .035f &&
                        Math.Abs(shape.Position.Y - .155f) < .018f && ShapeBoard.Place(ref target.Value, socket);
                case HomeActivity.Tidy:
                    if (!IsInBin(HouseholdBody.BlockA) && !IsInBin(HouseholdBody.BlockB)) return false;
                    _items[2].Value = 0;
                    return true;

                    bool IsInBin(HouseholdBody part) =>
                        RecentObjectContact(actor, part, tick) && ReadPhysicalBody(part, out var block) && !block.Escaped &&
                        Math.Abs(block.Position.X - target.X) < .11f && Math.Abs(block.Position.Z - target.Z) < .11f &&
                        block.Position.Y < .14f && block.Velocity.LengthSquared() < .01f;

                case HomeActivity.Open:
                case HomeActivity.Close:
                    if (!RecentObjectContact(actor, HouseholdBody.BoxLid, tick) ||
                        !ReadPhysicalBody(HouseholdBody.BoxLid, out var lid) || !ReadPhysicalBody(HouseholdBody.Box, out var box) ||
                        lid.Escaped || box.Escaped) return false;
                    var relative = Quaternion.Inverse(box.Rotation) * lid.Rotation;
                    float angle = 2f * Math.Abs(MathF.Atan2(relative.X, relative.W));
                    angle = Math.Min(angle, 2f * MathF.PI - angle);
                    int next = person.Activity == HomeActivity.Open ? 1 : 0;
                    if (target.Value == next || (next == 1 ? angle < .55f : angle > .12f)) return false;
                    target.Value = next;
                    return true;
                default:
                    return false;
            }
        }

        bool HasPhysicalBodies => _physicalBodies != null;

        static HouseholdBody ItemBody(int item) => item switch
        {
            0 => HouseholdBody.Cards,
            BallItem => HouseholdBody.Ball,
            2 => HouseholdBody.BlockBase,
            3 => HouseholdBody.Box,
            4 => HouseholdBody.FoodContainer,
            5 => HouseholdBody.Cup,
            _ => HouseholdBody.Count
        };

        (float X, float Z) ItemPosition(int item)
        {
            var body = ItemBody(item);
            if (body != HouseholdBody.Count && !(body == HouseholdBody.Ball && BallTransferRunning)
                && ReadPhysicalBody(body, out var state) && !state.Escaped)
                return (state.Position.X, state.Position.Z);
            return (_items[item].X, _items[item].Z);
        }

        internal bool HasPhysicalBodyCheckpoint => HasPhysicalBodies;

        internal void WritePhysicalBodies(BinaryWriter w)
        {
            w.Write((byte)HouseholdBody.Count);
            for (int i = 0; i < (int)HouseholdBody.Count; i++)
            {
                var state = _physicalBodies[i];
                w.Write(state.HasValue);
                if (state.HasValue) state.Value.Write(w);
            }
        }

        internal void ReadPhysicalBodies(BinaryReader r)
        {
            int count = r.ReadByte();
            if (count == 0 || count > (int)HouseholdBody.Count)
                throw new InvalidDataException("Invalid household rigidbody count.");
            for (int i = 0; i < count; i++)
                if (r.ReadBoolean()) ObservePhysicalBody((HouseholdBody)i, HouseholdBodyState.Read(r));
        }
    }
}
