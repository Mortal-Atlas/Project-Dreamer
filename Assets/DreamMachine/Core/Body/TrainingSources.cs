using System;
using System.Collections.Generic;
using System.IO;
using DreamMachine.Util;

namespace DreamMachine.Body
{
    public enum SourceLicense : byte
    {
        PublicDomain = 0,
        CC0 = 1,
        CcBy = 2,
        ExplicitAITrainingPermission = 3,
        OwnFootage = 4,
        Apache2 = 5,
        NonCommercial = 6,
        Other = 7
    }

    public enum TrainingContent : byte
    {
        PovWalking = 0,
        Falls = 1,
        Parkour = 2,
        Mocap = 3,
        Cartoon = 4,
        Speech = 5,
        Music = 6,
        EgocentricVideo = 7
    }

    public enum MotionStyle : byte
    {
        Physical = 0,
        NonPhysical = 1
    }

    public enum SourceOrigin : byte
    {
        Direct = 0,
        YouTube = 1,
        Mixamo = 2,
        AssetStore = 3
    }

    public sealed class TrainingSource
    {
        public string Id = "";
        public string Url = "";
        public string Title = "";
        public string Author = "";
        public SourceLicense License;
        public string LicenseNote = "";
        public string ProofUrl = "";
        public string DateChecked = "";
        public TrainingContent Content;
        public MotionStyle Style;
        public bool AllowedForLearnerTraining;
        public bool NeedsVerification = true;
        public bool ProfessorSignedOff;
        public SourceOrigin Origin;
        public bool NonCommercial;
        public bool BrandingForbidden;
    }

    public static class TrainingGate
    {
        public static bool LicenseClassOk(SourceLicense license)
        {
            return license == SourceLicense.PublicDomain
                || license == SourceLicense.CC0
                || license == SourceLicense.CcBy
                || license == SourceLicense.ExplicitAITrainingPermission
                || license == SourceLicense.OwnFootage
                || license == SourceLicense.Apache2;
        }

        public static bool Allows(TrainingSource source)
        {
            if (source == null) return false;
            if (source.Origin == SourceOrigin.YouTube
                || source.Origin == SourceOrigin.Mixamo
                || source.Origin == SourceOrigin.AssetStore)
                return false;
            if (source.NonCommercial || source.License == SourceLicense.NonCommercial) return false;
            if (!LicenseClassOk(source.License)) return false;
            if (source.NeedsVerification || !source.ProfessorSignedOff) return false;
            return source.AllowedForLearnerTraining;
        }

        public static bool TrainsPhysics(TrainingSource source)
        {
            if (!Allows(source)) return false;
            if (source.Content == TrainingContent.Cartoon || source.Style == MotionStyle.NonPhysical) return false;
            return true;
        }
    }

    public static class TrainingManifest
    {
        public static List<TrainingSource> Parse(string json)
        {
            var root = MiniJson.AsObject(MiniJson.Parse(json));
            var rows = MiniJson.AsArray(root["sources"]);
            var list = new List<TrainingSource>(rows.Count);
            for (int i = 0; i < rows.Count; i++) list.Add(Read(MiniJson.AsObject(rows[i])));
            return list;
        }

        public static List<TrainingSource> Load(string path) => Parse(File.ReadAllText(path));

        static TrainingSource Read(Dictionary<string, object> row)
        {
            var source = new TrainingSource
            {
                Id = MiniJson.AsString(row["id"]),
                Url = MiniJson.AsString(row["url"]),
                Title = MiniJson.AsString(row["title"]),
                Author = MiniJson.AsString(row["author"]),
                License = LicenseOf(MiniJson.AsString(row["license"])),
                ProofUrl = MiniJson.AsString(row["proofUrl"]),
                DateChecked = MiniJson.AsString(row["dateChecked"]),
                Content = ContentOf(MiniJson.AsString(row["contentType"])),
                AllowedForLearnerTraining = MiniJson.AsBool(row["allowedForLearnerTraining"]),
                NeedsVerification = !row.ContainsKey("needsVerification") || MiniJson.AsBool(row["needsVerification"]),
                ProfessorSignedOff = row.ContainsKey("professorSignedOff") && MiniJson.AsBool(row["professorSignedOff"]),
                Origin = OriginOf(MiniJson.AsString(row["origin"])),
                NonCommercial = row.ContainsKey("nonCommercial") && MiniJson.AsBool(row["nonCommercial"])
            };
            if (row.ContainsKey("licenseNote")) source.LicenseNote = MiniJson.AsString(row["licenseNote"]);
            if (row.ContainsKey("style")) source.Style = MiniJson.AsString(row["style"]) == "NonPhysical"
                ? MotionStyle.NonPhysical : MotionStyle.Physical;
            if (row.ContainsKey("brandingForbidden")) source.BrandingForbidden = MiniJson.AsBool(row["brandingForbidden"]);
            if (source.Content == TrainingContent.Cartoon) source.Style = MotionStyle.NonPhysical;
            return source;
        }

        public static SourceLicense LicenseOf(string name)
        {
            if (name == "PublicDomain") return SourceLicense.PublicDomain;
            if (name == "CC0") return SourceLicense.CC0;
            if (name == "CC-BY") return SourceLicense.CcBy;
            if (name == "ExplicitAITrainingPermission") return SourceLicense.ExplicitAITrainingPermission;
            if (name == "OwnFootage") return SourceLicense.OwnFootage;
            if (name == "Apache2") return SourceLicense.Apache2;
            if (name == "NonCommercial") return SourceLicense.NonCommercial;
            return SourceLicense.Other;
        }

        static TrainingContent ContentOf(string name)
        {
            if (name == "PovWalking") return TrainingContent.PovWalking;
            if (name == "Falls") return TrainingContent.Falls;
            if (name == "Parkour") return TrainingContent.Parkour;
            if (name == "Mocap") return TrainingContent.Mocap;
            if (name == "Cartoon") return TrainingContent.Cartoon;
            if (name == "Speech") return TrainingContent.Speech;
            if (name == "Music") return TrainingContent.Music;
            if (name == "EgocentricVideo") return TrainingContent.EgocentricVideo;
            return TrainingContent.Mocap;
        }

        static SourceOrigin OriginOf(string name)
        {
            if (name == "YouTube") return SourceOrigin.YouTube;
            if (name == "Mixamo") return SourceOrigin.Mixamo;
            if (name == "AssetStore") return SourceOrigin.AssetStore;
            return SourceOrigin.Direct;
        }
    }

    /// <summary>Observed demonstration. Joint radians only, through <see cref="IPoseTeacher"/>.</summary>
    public sealed class ClipPoseTeacher : IPoseTeacher
    {
        public float[] Frame;

        public bool TryCopyObservedPose(float[] destination)
        {
            if (Frame == null || destination == null || destination.Length < JointNames.Count || Frame.Length < JointNames.Count)
                return false;
            for (int i = 0; i < JointNames.Count; i++) destination[i] = Frame[i];
            return true;
        }
    }

    public static class DemonstrationFeed
    {
        public static bool ShowForPhysics(ProceduralMotor learner, IPoseTeacher teacher, TrainingSource source)
        {
            if (learner == null || !TrainingGate.TrainsPhysics(source)) return false;
            return learner.AcceptTeacher(teacher);
        }
    }
}
