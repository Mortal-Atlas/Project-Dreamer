using DreamMachine.UnityBridge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DreamMachine.EditorTools
{
    [InitializeOnLoad]
    static class Section9FrameMenu
    {
        const string Flag = "DreamMachine.Section9FrameCheck";

        static Section9FrameMenu()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        [MenuItem("Dream Machine/Run Section 9 Frame Check")]
        static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetBool(Flag, true);
            EditorSceneManager.OpenScene("Assets/Scenes/DreamMachine.unity");
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
            SessionState.SetBool(Flag, false);
            new GameObject("Section 9 frame check").AddComponent<Section9FrameCheck>();
            EditorApplication.update += Watch;
        }

        static void Watch()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.update -= Watch;
                return;
            }
            Section9FrameCheck check = Object.FindFirstObjectByType<Section9FrameCheck>();
            if (check == null) return;
            if (check.Sampling)
                check.NoteEditorStats(UnityStats.drawCalls, UnityStats.batches);
            if (!check.Finished) return;
            EditorApplication.update -= Watch;
            EditorApplication.ExitPlaymode();
        }
    }
}
