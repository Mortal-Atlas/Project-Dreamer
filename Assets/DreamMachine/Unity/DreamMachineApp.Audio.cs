using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;
using UnityEngine.UI;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        const string AudioTrayId = "audio";

        string _audioPlace;
        string _lastSpokenDialogue = "";
        readonly float[] _utteranceStart = new float[HouseholdSkeleton.Seats];
        readonly float[] _utteranceEnd = new float[HouseholdSkeleton.Seats];
        readonly float[] _utteranceCooldown = new float[HouseholdSkeleton.Seats];
        int _lastVocalSeat = -1;
        int _lastSpeechTelemetrySeq = -1;
        MentorSpeechPlayer _mentorSpeech;
        public MentorSpeechTelemetry MentorSpeechMetrics => _mentorSpeech != null ? _mentorSpeech.Telemetry : null;
        string _audioStatusText = "Silent";
        Text _audioStatusLabel;
        Slider _masterSlider, _voiceSlider, _ambienceSlider, _musicSlider;
        Text _muteButtonLabel;

        System.Numerics.Vector2? NativeSpeechPosition(int seat)
        {
            var rig = _livingActors[seat]?.Body;
            var pose = rig == null ? null : rig.RigPivot(seat < FamilySeats.Son ? "head" : "leftEar");
            if (pose == null) return null;
            Vector3 point = pose.position;
            return new System.Numerics.Vector2(point.x, point.z);
        }

        void LateUpdate()
        {
            if (!_ready || _sim == null || _sim.Skeleton == null) return;
            if (Application.isBatchMode) return;
            DreamAudioRig rig = DreamAudioRig.Ensure();
            var home = _sim.Skeleton;
            int seats = HouseholdSkeleton.Seats;

            bool allowSound = !_governor.Paused && !_awaitingLifeChoice && !home.RunEnded && !_sim.IsNight && _achieved <= 4.5f;
            float now = Time.unscaledTime;

            if (!allowSound)
            {
                for (int i = 0; i < seats; i++)
                {
                    var silent = VoiceParams.From(home.Mouths[i], home.Voices[i].Shape, VoiceSize.FromRig(home.Motors[i].Rig), 0f);
                    rig.SetVoice(i, silent, VoicePoint(i));
                }
                rig.SilenceAllVoices();
                if (_mentorSpeech != null && (_governor.Paused || _awaitingLifeChoice || _sim.IsNight))
                    _mentorSpeech.StopAndClear();
                if (_governor.Paused || _awaitingLifeChoice) rig.Ambience?.SetGain(0f);
                _audioStatusText = _awaitingLifeChoice ? "Silent (choose New or Continue)" :
                    _governor.Paused ? "Silent (paused)" :
                    _sim.IsNight ? "Quiet (night sleep)" : "Quiet (fast-forward)";
                return;
            }

            // Trigger brief, natural turn-taking vocalizations tied to active dialogue, teaching, or baby babble.
            SpeechUtterance activeUtterance = default;
            bool hasUtterance = _sim.Conversation != null &&
                _sim.Conversation.TryGetActive(_sim.SimSeconds, out activeUtterance);
            if (!hasUtterance)
                UpdateVocalTurnTaking(now, home);

            int vocalizingSeat = -1;
            string vocalKind = "vocalizing";
            string spokenCaption = null;
            int listenerSeat = -1;
            for (int i = 0; i < seats; i++)
            {
                Vector3 point = VoicePoint(i);
                VocalIdentity profile = _sim.ReadVocalIdentity(i);
                var size = profile.Tract;
                InfantState infant = i >= FamilySeats.Son ? _sim.GetInfantStateBySeat(i) : null;
                bool crying = infant != null && infant.MotorCommand.IsCrying && infant.CryIntensity > 0.18f;
                float loud = 0f;
                bool activeSpeaker = hasUtterance && activeUtterance.SpeakerSeat == i && !crying;
                if (activeSpeaker)
                {
                    float dur = Mathf.Max(0.25f, activeUtterance.DurationSec);
                    float u = Mathf.Clamp01((_sim.SimSeconds - activeUtterance.StartSimSeconds) / dur);
                    float env = Mathf.Sin(u * Mathf.PI);
                    loud = Mathf.Clamp01(activeUtterance.Loudness * 0.72f) * env;
                    vocalizingSeat = i;
                    listenerSeat = activeUtterance.ListenerSeat;
                    vocalKind = activeUtterance.Kind == UtteranceKind.MentorToMentor ? "conversing" :
                        activeUtterance.Kind == UtteranceKind.MentorToLearner ? "teaching aloud" : "vocalizing";
                    spokenCaption = activeUtterance.Text;

                    // Adult Mentors (Merlin=0, Marie=1) speak audibly via offline MentorSpeechPlayer;
                    // Squires (Arthur=2, Alice=3) remain strictly on developmental Pink Trombone articulation.
                    if (i <= FamilySeats.Mother && !string.IsNullOrWhiteSpace(activeUtterance.Text))
                    {
                        EnsureMentorSpeechPlayer();
                        var gender = profile.Sex == DreamMachine.Social.Sex.Female ? SpeechGenderHint.Female : SpeechGenderHint.Male;
                        _mentorSpeech.RequestUtterance(
                            activeUtterance.SequenceId, i, SeatDisplayName(i), gender,
                            activeUtterance.Text, _sim.SimSeconds, point, profile.Cadence);
                        if (activeUtterance.SequenceId != _lastSpeechTelemetrySeq)
                        {
                            _lastSpeechTelemetrySeq = activeUtterance.SequenceId;
                            RecordMentorSpeechAcousticTelemetry(activeUtterance, home);
                        }
                        if (_mentorSpeech.IsPlaying && _mentorSpeech.ActiveSpeakerSeat == i)
                            loud = 0f; // Avoid layering synthetic hum over crisp TTS while preserving mouth sync below
                    }
                }
                else if (now >= _utteranceStart[i] && now < _utteranceEnd[i])
                {
                    float dur = Mathf.Max(0.05f, _utteranceEnd[i] - _utteranceStart[i]);
                    float u = Mathf.Clamp01((now - _utteranceStart[i]) / dur);
                    // Smooth raised-cosine syllable envelope (starts and ends at exact 0).
                    float env = Mathf.Sin(u * Mathf.PI);
                    loud = (i <= FamilySeats.Mother ? 0.32f : (crying ? 0.30f * Mathf.Clamp01(0.55f + 0.45f * infant.CryIntensity) : 0.22f)) * env;
                    vocalizingSeat = i;
                    vocalKind = crying ? "crying" : (i <= FamilySeats.Mother ? "speaking gently" : "babbling");
                }

                bool ttsSpeakingThisSeat = _mentorSpeech != null && _mentorSpeech.IsPlaying && _mentorSpeech.ActiveSpeakerSeat == i;
                VoiceParams frame = VoiceParams.From(home.Mouths[i], home.Voices[i].Shape, size, loud);
                if (activeSpeaker && (loud > 0.01f || ttsSpeakingThisSeat))
                {
                    float u = ttsSpeakingThisSeat
                        ? _mentorSpeech.ActiveUtteranceProgress
                        : Mathf.Clamp01((_sim.SimSeconds - activeUtterance.StartSimSeconds) / Mathf.Max(0.25f, activeUtterance.DurationSec));
                    ApplyPhonemeArticulation(ref frame, activeUtterance, u, size, profile.Expressiveness);
                    if (ttsSpeakingThisSeat)
                    {
                        frame.Loudness = 0f; // Keep audio muted on Pink Trombone channel while visual jaw/lip track TTS progress
                        vocalizingSeat = i;
                    }
                }
                else if (crying && loud > 0.02f)
                {
                    // Articulatory infant cry contour through the Pink Trombone tract (softly limited, never harsh).
                    float wail = Mathf.Sin(_sim.SimSeconds * 4.5f + i);
                    frame.Jaw = 0.84f;
                    frame.LipOpening = 0.78f;
                    frame.TonguePosition = 0.42f + 0.08f * wail;
                    frame.TongueDiameter = 0.76f;
                    frame.PitchHz = Mathf.Clamp(size.RestPitchHz + 45f * Mathf.Clamp01(infant.CryIntensity) + 22f * wail,
                        profile.MinPitchHz, profile.MaxPitchHz);
                    frame.Tenseness = 0.68f;
                    frame.Noise = 0.08f;
                }
                if (loud > 0.02f && rig.MusicVolume > 0.01f && home.HolidaySongId == HolidayMelody.NewYear && i == FamilySeats.Father)
                {
                    HolidayMelody.Apply(home.HolidaySongId, _sim.SimSeconds, ref frame);
                    frame.Loudness = loud * Mathf.Clamp01(rig.MusicVolume);
                }
                frame.PitchHz = Mathf.Clamp(frame.PitchHz, profile.MinPitchHz, profile.MaxPitchHz);
                frame.Tenseness = Mathf.Clamp01(frame.Tenseness + (profile.FoldTension - .58f));
                frame.Loudness *= profile.RespiratoryEfficiency * (1f - .22f * profile.Fatigue);
                rig.SetVoice(i, frame, point);
            }

            Vector3 ear = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            int voiceCount = seats;
            if (_neighbor != null)
            {
                var size = VoiceSize.FromRig(home.Motors[FamilySeats.Mother].Rig);
                bool speaking = hasUtterance && activeUtterance.SpeakerSeat == NeighborSpeechSeat;
                float progress = speaking ? Mathf.Clamp01((_sim.SimSeconds - activeUtterance.StartSimSeconds) /
                    activeUtterance.DurationSec) : 0f;
                float loud = speaking ? activeUtterance.Loudness * Mathf.Sin(progress * Mathf.PI) : 0f;
                var frame = VoiceParams.From(home.Mouths[FamilySeats.Mother], home.Voices[FamilySeats.Mother].Shape, size, loud);
                if (speaking)
                {
                    ApplyPhonemeArticulation(ref frame, activeUtterance, progress, size);
                    frame.PitchHz *= VisitorRoster.All[0].VoicePitch / size.RestPitchHz;
                    vocalizingSeat = NeighborSpeechSeat;
                    listenerSeat = FamilySeats.Father;
                    spokenCaption = activeUtterance.Text;
                }
                rig.SetVoice(NeighborSpeechSeat, frame, _neighbor.WorldPosition + Vector3.up * 1.55f);
                voiceCount++;
            }
            rig.PlayNearest(voiceCount, ear);
            if (_mentorSpeech != null)
            {
                _mentorSpeech.UpdatePlayback(VoicePoint, Mathf.Clamp01(rig.MasterVolume * rig.VoiceVolume * 1.15f), rig.Muted);
            }

            _audioStatusText = rig.Muted ? "Muted" :
                vocalizingSeat < 0 ? "Silent (ambient only)" :
                !string.IsNullOrEmpty(spokenCaption) && listenerSeat >= 0
                    ? $"{SeatDisplayName(vocalizingSeat)} -> {SeatDisplayName(listenerSeat)}: \"{spokenCaption}\""
                    : $"{SeatDisplayName(vocalizingSeat)} {vocalKind}";

            string place = PlaceId(home.Place);
            if (place != _audioPlace)
            {
                _audioPlace = place;
                rig.Ambience.TransitionTo(place, 0.8f);
            }
            int day = TownCalendar.DayOfYear(_sim.DayIndex);
            // Keep holiday musical layer strictly gated behind MusicVolume.
            rig.Ambience.Director.SetSeason(TownCalendar.SeasonOf(day), rig.MusicVolume > 0.01f && home.HolidaySongId != 0);
        }

        void UpdateVocalTurnTaking(float now, HouseholdSkeleton home)
        {
            int currentlySpeaking = 0;
            for (int i = 0; i < HouseholdSkeleton.Seats; i++)
                if (now < _utteranceEnd[i]) currentlySpeaking++;
            if (currentlySpeaking >= 1) return; // Clean turn-taking: avoid overlapping voices.

            // 0. Uncomfortable crying infant takes vocal priority with rhythmic natural cry bursts that subside as care works.
            for (int seat = FamilySeats.Son; seat <= FamilySeats.Daughter; seat++)
            {
                InfantState infant = _sim.GetInfantStateBySeat(seat);
                if (infant != null && infant.MotorCommand.IsCrying && infant.CryIntensity > 0.20f && now >= _utteranceCooldown[seat])
                {
                    StartBurst(seat, now, 0.72f, Mathf.Lerp(2.4f, 1.1f, infant.CryIntensity));
                    return;
                }
            }

            // 1. Parent speaks briefly when a new mentor dialogue line arrives.
            if (!string.IsNullOrEmpty(home.LastLine) && home.LastLine != _lastSpokenDialogue)
            {
                _lastSpokenDialogue = home.LastLine;
                StartBurst(FamilySeats.Mother, now, 0.65f, 4.5f);
                return;
            }

            // 2. Call-and-response: after a parent speaks, invite Arthur or Alice to babble back.
            if (_lastVocalSeat == FamilySeats.Father || _lastVocalSeat == FamilySeats.Mother)
            {
                int baby = _lastVocalSeat == FamilySeats.Father ? FamilySeats.Son : FamilySeats.Daughter;
                if (now >= _utteranceCooldown[baby])
                {
                    StartBurst(baby, now, 0.45f, 5.5f);
                    return;
                }
            }

            // 3. Otherwise trigger a brief vocal cue only when someone is actively demonstrating or practicing.
            if (_sim.Home != null)
            {
                for (int i = 0; i < HouseholdSkeleton.Seats; i++)
                {
                    if (now < _utteranceCooldown[i]) continue;
                    var p = _sim.Home.ReadPerson(i);
                    bool parentTeaching = i <= FamilySeats.Mother && p.Phase == HomePhase.Act && p.Reason == HomeReason.Teach;
                    bool babyPracticing = i >= FamilySeats.Son && (p.Phase == HomePhase.Act || p.Phase == HomePhase.Observe);
                    if (parentTeaching)
                    {
                        StartBurst(i, now, 0.60f, 6.0f);
                        return;
                    }
                    if (babyPracticing)
                    {
                        StartBurst(i, now, 0.42f, 6.5f);
                        return;
                    }
                }
            }
        }

        void EnsureMentorSpeechPlayer()
        {
            if (_mentorSpeech != null) return;
            var go = new GameObject("MentorSpeechPlayer");
            go.transform.SetParent(transform, false);
            _mentorSpeech = go.AddComponent<MentorSpeechPlayer>();
        }

        void RecordMentorSpeechAcousticTelemetry(in SpeechUtterance utt, HouseholdSkeleton home)
        {
            if (_mentorSpeech == null || _sim == null || home == null) return;
            var t = _mentorSpeech.Telemetry;
            if (utt.Loudness > 0.05f) t.AcousticallyAvailable++;

            Vector3 spkPos = VoicePoint(utt.SpeakerSeat);
            var wordSigs = PhonemeWordCodec.SegmentAcousticWords(utt.Phonemes);
            bool anyHeard = false;
            bool anyComprehended = false;
            for (int l = 0; l < _sim.Children.Count; l++)
            {
                var child = _sim.Children[l];
                int childSeat = FamilySeats.Son + l;
                Vector3 earPos = VoicePoint(childSeat);
                float trans = home.Occlusion != null
                    ? home.Occlusion.Transmission(
                        new System.Numerics.Vector3(spkPos.x, 1f, spkPos.z),
                        new System.Numerics.Vector3(earPos.x, 0.35f, earPos.z))
                    : 1f;
                float dist = Vector3.Distance(spkPos, earPos);
                float perceived = utt.Loudness * trans * (1f / (1f + dist * 0.45f)) * 1.45f;
                if (perceived >= 0.12f)
                {
                    anyHeard = true;
                    if (child?.State?.Lexicon != null && wordSigs != null)
                    {
                        for (int w = 0; w < wordSigs.Length; w++)
                        {
                            var entry = child.State.Lexicon.FindBySignature(wordSigs[w]);
                            if (entry != null && entry.Acquired)
                            {
                                anyComprehended = true;
                                break;
                            }
                        }
                    }
                }
            }
            if (anyHeard) t.LearnerHeard++;
            if (anyComprehended) t.LearnerComprehended++;
        }

        void StartBurst(int seat, float now, float duration, float cooldown)
        {
            _utteranceStart[seat] = now;
            _utteranceEnd[seat] = now + duration;
            _utteranceCooldown[seat] = now + duration + cooldown;
            _lastVocalSeat = seat;
        }

        static string SeatDisplayName(int seat) =>
            seat == 0 ? "Merlin" : seat == 1 ? "Marie" : seat == 2 ? "Arthur" : seat == NeighborSpeechSeat ? "Robin" : "Alice";

        static void ApplyPhonemeArticulation(ref VoiceParams frame, in SpeechUtterance utt, float u,
            in TractScale size, float expressiveness = 1f)
        {
            byte[] phonemes = utt.Phonemes;
            byte tok = phonemes != null && phonemes.Length > 0
                ? phonemes[Mathf.Clamp((int)(u * phonemes.Length), 0, phonemes.Length - 1)]
                : (byte)1;

            float inflection = utt.Prosody switch
            {
                SpeechProsody.Encouraging => Mathf.Sin(u * Mathf.PI) * 24f + u * 16f,
                SpeechProsody.Warm => Mathf.Sin(u * Mathf.PI) * 14f,
                SpeechProsody.Descriptive => Mathf.Cos(u * Mathf.PI * 1.5f) * 10f,
                SpeechProsody.Calm => -8f * u,
                _ => Mathf.Sin(u * Mathf.PI * 2f) * 12f
            };
            frame.PitchHz = Mathf.Clamp(size.RestPitchHz + inflection * expressiveness, 75f, 520f);
            frame.Tenseness = 0.64f;

            if (tok == 0)
            {
                frame.Loudness *= 0.12f;
                frame.LipOpening = 0.15f;
                frame.Jaw = 0.25f;
                return;
            }
            if (tok <= 5) // Vowels: a, e, i, o, u
            {
                frame.TonguePosition = tok == 2 || tok == 3 ? 0.85f : tok == 1 ? 0.42f : 0.18f;
                frame.TongueDiameter = tok == 1 ? 0.84f : tok == 4 || tok == 5 ? 0.36f : 0.24f;
                frame.LipOpening = tok == 5 || tok == 4 ? 0.18f : 0.72f;
                frame.Jaw = tok == 1 ? 0.86f : 0.46f;
                frame.Velum = 0.02f;
                frame.Noise = 0.03f;
            }
            else if (tok <= 7) // Nasals: m, n
            {
                frame.TonguePosition = tok == 6 ? 0.35f : 0.82f;
                frame.TongueDiameter = 0.15f;
                frame.LipOpening = tok == 6 ? 0.04f : 0.38f;
                frame.LipPressure = tok == 6 ? 0.7f : 0.1f;
                frame.Velum = 0.82f;
                frame.Noise = 0.02f;
            }
            else if (tok <= 10) // Stops: p/b, t/d, k/g
            {
                frame.TonguePosition = tok == 8 ? 0.4f : tok == 9 ? 0.86f : 0.22f;
                frame.TongueDiameter = 0.10f;
                frame.LipOpening = tok == 8 ? 0.05f : 0.45f;
                frame.LipPressure = tok == 8 ? 0.85f : 0f;
                frame.TongueTipPressure = tok == 9 ? 0.85f : 0f;
                frame.TongueBodyPressure = tok == 10 ? 0.85f : 0f;
                frame.Velum = 0f;
                frame.Noise = 0.14f;
            }
            else // Fricatives & liquids
            {
                frame.TonguePosition = tok == 12 ? 0.78f : 0.56f;
                frame.TongueDiameter = 0.28f;
                frame.LipOpening = 0.42f;
                frame.Jaw = 0.38f;
                frame.Velum = 0.02f;
                frame.Noise = tok == 12 ? 0.32f : 0.16f;
            }
        }

        void RegisterAudioTray()
        {
            _workspace.Register(AudioTrayId, "Audio mixer", new Vector2(280f, 235f),
                new TrayWorkspace.Layout { AnchorMin = new Vector2(0.02f, 0.44f), AnchorMax = new Vector2(0.28f, 0.72f), Visible = false },
                BuildAudioControls,
                () => { _audioStatusLabel = null; _masterSlider = _voiceSlider = _ambienceSlider = _musicSlider = null; _muteButtonLabel = null; },
                RefreshAudioControls);
        }

        void ToggleAudioTray() => _workspace?.Toggle(AudioTrayId);

        void BuildAudioControls(RectTransform panel)
        {
            DreamAudioRig rig = DreamAudioRig.Ensure();
            _audioStatusLabel = NewLabel(panel, "AudioStatus", 16);
            var sr = _audioStatusLabel.rectTransform;
            sr.anchorMin = new Vector2(0.04f, 0.84f);
            sr.anchorMax = new Vector2(0.96f, 0.98f);
            sr.offsetMin = sr.offsetMax = Vector2.zero;

            _masterSlider = AddVolumeSlider(panel, "Master", 0.66f, 0.82f, rig.MasterVolume, v => rig.SetMasterVolume(v));
            _voiceSlider = AddVolumeSlider(panel, "Voice", 0.50f, 0.65f, rig.VoiceVolume, v => rig.SetVoiceVolume(v));
            _ambienceSlider = AddVolumeSlider(panel, "Ambience", 0.34f, 0.49f, rig.AmbienceVolume, v => rig.SetAmbienceVolume(v));
            _musicSlider = AddVolumeSlider(panel, "Music", 0.18f, 0.33f, rig.MusicVolume, v => rig.SetMusicVolume(v));

            var row = new GameObject("AudioButtons", typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(panel, false);
            row.anchorMin = new Vector2(0.04f, 0.02f);
            row.anchorMax = new Vector2(0.96f, 0.16f);
            row.offsetMin = row.offsetMax = Vector2.zero;
            AddAudioRowButton(row, rig.Muted ? "Unmute" : "Mute", 0f, 0.52f, () =>
            {
                rig.SetMuted(!rig.Muted);
                RefreshAudioControls();
            }, out _muteButtonLabel);
            AddAudioRowButton(row, "Close", 0.56f, 1f, ToggleAudioTray, out _);
        }

        Slider AddVolumeSlider(Transform parent, string labelText, float yMin, float yMax, float initial, UnityEngine.Events.UnityAction<float> onChanged)
        {
            var row = new GameObject(labelText + "Row", typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(parent, false);
            row.anchorMin = new Vector2(0.04f, yMin);
            row.anchorMax = new Vector2(0.96f, yMax);
            row.offsetMin = row.offsetMax = Vector2.zero;

            var lbl = NewLabel(row, "Label", 15);
            lbl.text = $"{labelText} {(int)(initial * 100f)}%";
            var lr = lbl.rectTransform;
            lr.anchorMin = new Vector2(0f, 0f);
            lr.anchorMax = new Vector2(0.42f, 1f);
            lr.offsetMin = lr.offsetMax = Vector2.zero;

            var sliderGo = new GameObject(labelText + "Slider", typeof(RectTransform), typeof(Image), typeof(Slider));
            sliderGo.transform.SetParent(row, false);
            var rect = sliderGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.44f, 0.2f);
            rect.anchorMax = new Vector2(1f, 0.8f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            sliderGo.GetComponent<Image>().color = new Color(0.18f, 0.21f, 0.26f, 1f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform)).GetComponent<RectTransform>();
            fillArea.SetParent(rect, false);
            fillArea.anchorMin = Vector2.zero;
            fillArea.anchorMax = Vector2.one;
            fillArea.offsetMin = new Vector2(3f, 3f);
            fillArea.offsetMax = new Vector2(-3f, -3f);

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            fill.SetParent(fillArea, false);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            fill.GetComponent<Image>().color = new Color(0.38f, 0.68f, 0.82f, 1f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            handle.SetParent(fillArea, false);
            handle.sizeDelta = new Vector2(14f, 0f);
            handle.GetComponent<Image>().color = Color.white;

            var slider = sliderGo.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.SetValueWithoutNotify(initial);
            slider.onValueChanged.AddListener(v =>
            {
                lbl.text = $"{labelText} {(int)(v * 100f)}%";
                onChanged(v);
            });
            return slider;
        }

        void AddAudioRowButton(Transform parent, string name, float x0, float x1, UnityEngine.Events.UnityAction act, out Text caption)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(x0, 0f);
            rect.anchorMax = new Vector2(x1, 1f);
            rect.offsetMin = new Vector2(2f, 0f);
            rect.offsetMax = new Vector2(-2f, 0f);
            go.AddComponent<Image>().color = new Color(0.22f, 0.27f, 0.34f, 1f);
            go.AddComponent<Button>().onClick.AddListener(act);
            caption = NewLabel(go.transform, "T", 16);
            caption.text = name;
            caption.alignment = TextAnchor.MiddleCenter;
            var lr = caption.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = lr.offsetMax = Vector2.zero;
        }

        void RefreshAudioControls()
        {
            DreamAudioRig rig = DreamAudioRig.Instance;
            if (rig == null) return;
            if (_audioStatusLabel != null) _audioStatusLabel.text = "Audio · " + _audioStatusText;
            if (_muteButtonLabel != null) _muteButtonLabel.text = rig.Muted ? "Unmute" : "Mute";
            if (_masterSlider != null) _masterSlider.SetValueWithoutNotify(rig.MasterVolume);
            if (_voiceSlider != null) _voiceSlider.SetValueWithoutNotify(rig.VoiceVolume);
            if (_ambienceSlider != null) _ambienceSlider.SetValueWithoutNotify(rig.AmbienceVolume);
            if (_musicSlider != null) _musicSlider.SetValueWithoutNotify(rig.MusicVolume);
        }

        Vector3 VoicePoint(int seat)
        {
            string key = FamilySeats.Keys[seat];
            if (_actors.TryGetValue(key, out Actor actor))
            {
                var driver = actor.Body != null ? actor.Body.GetComponent<EmbodimentDriver>() : null;
                if (driver != null && driver.HasRoot) return driver.WorldPosition + Vector3.up * 0.45f;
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
