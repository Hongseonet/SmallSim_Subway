using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SubwayCab
{
    /// <summary>
    /// Tools > Subway Cab > Setup Operation puts the pieces of running a service into the open scene: AutoDrive,
    /// PassengerFlow, PlatformCctv and TrainAudio on Subway_Line (with the clips from Assets/Resources/Audio), and the automatic
    /// driving button at the end of the HUD's button bar. Runs once by itself; safe to run again.
    /// </summary>
    [InitializeOnLoad]
    static class OperationSetup
    {
        const string Marker = "Library/SubwayOperation3.applied";
        const string AudioFolder = "Assets/Resources/Audio/";
        const string UndoName = "Setup Subway Operation";

        static OperationSetup() { EditorApplication.delayCall += AutoApplyOnce; }

        static void AutoApplyOnce()
        {
            if (File.Exists(Marker) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (StationDressingBuilder.FindRoute() == null) return;
            File.WriteAllText(Marker, "Operation was set up once; use Tools > Subway Cab > Setup Operation to do it again.");
            Setup();
        }

        static AudioClip Clip(string file) => AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + file);

        [MenuItem("Tools/Subway Cab/Setup Operation (Auto Drive, Passengers, Audio)")]
        static void Setup()
        {
            var route = StationDressingBuilder.FindRoute();
            if (route == null) { Debug.LogWarning("[SubwayCab] No Subway_Line (SubwayRoute) in the open scene."); return; }
            Undo.SetCurrentGroupName(UndoName);
            var go = route.gameObject;
            if (go.GetComponent<PassengerFlow>() == null) Undo.AddComponent<PassengerFlow>(go);
            if (go.GetComponent<AutoDrive>() == null) Undo.AddComponent<AutoDrive>(go);
            if (go.GetComponent<PlatformCctv>() == null) Undo.AddComponent<PlatformCctv>(go);
            var audio = go.GetComponent<TrainAudio>();
            if (audio == null) audio = Undo.AddComponent<TrainAudio>(go);

            // the long ride recording: keep it compressed in memory (decompressed it is some 40 MB)
            const string ride = "mindultrasleep-metro-train-sound-387858.mp3";
            var importer = AssetImporter.GetAtPath(AudioFolder + ride) as AudioImporter;
            if (importer != null)
            {
                var s = importer.defaultSampleSettings;
                if (s.loadType != AudioClipLoadType.CompressedInMemory || !importer.forceToMono)
                {
                    s.loadType = AudioClipLoadType.CompressedInMemory;
                    importer.defaultSampleSettings = s;
                    importer.forceToMono = true;
                    importer.SaveAndReimport();
                }
            }

            Undo.RecordObject(audio, UndoName);
            if (audio.running == null) audio.running = Clip(ride);
            if (audio.passingTrain == null) audio.passingTrain = Clip("Subway (1).mp3");
            if (audio.doorChime == null) audio.doorChime = Clip("Subway (2).mp3");
            if (audio.arrivalAnnouncement == null) audio.arrivalAnnouncement = Clip("Subway (3).mp3");
            if (audio.doorCloseBuzzer == null) audio.doorCloseBuzzer = Clip("Subway (4).mp3");
            if (audio.departureAnnouncement == null) audio.departureAnnouncement = Clip("Subway (5).mp3");
            EditorUtility.SetDirty(audio);

            // the automatic driving button: a copy of the cabin camera button at the end of the bar
            bool button = false;
            foreach (var hud in Object.FindObjectsByType<CabHud>(FindObjectsInactive.Include))
            {
                if (hud.gameObject.scene != go.scene || hud.autoButton != null || hud.overviewButton == null) continue;
                var copy = Object.Instantiate(hud.overviewButton.gameObject, hud.overviewButton.transform.parent);
                copy.name = "Button_auto";
                copy.transform.SetAsLastSibling();
                var label = copy.GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.text = "자동\n운전";
                Undo.RegisterCreatedObjectUndo(copy, UndoName);
                Undo.RecordObject(hud, UndoName);
                hud.autoButton = copy.GetComponent<Button>();
                EditorUtility.SetDirty(hud);
                button = true;
            }

            // the bar was sized for four buttons: make it wide enough for all of them, or the last one hangs off the screen
            foreach (var hud in Object.FindObjectsByType<CabHud>(FindObjectsInactive.Include))
            {
                if (hud.gameObject.scene != go.scene || hud.autoButton == null) continue;
                var bar = hud.autoButton.transform.parent as RectTransform;
                if (bar == null || bar.GetComponent<HorizontalLayoutGroup>() == null) continue;
                int n = 0; float widest = 0f;
                foreach (RectTransform c in bar)
                    if (c.gameObject.activeSelf) { n++; widest = Mathf.Max(widest, c.sizeDelta.x); }
                float need = n * (widest + 4.4f);
                if (bar.sizeDelta.x >= need - 0.5f) continue;
                Undo.RecordObject(bar, UndoName);
                bar.sizeDelta = new Vector2(need, bar.sizeDelta.y);
                EditorUtility.SetDirty(bar);
                Debug.Log($"[SubwayCab] HUD button bar widened to {need:0} for {n} buttons.", bar);
            }

            EditorSceneManager.MarkSceneDirty(go.scene);
            Debug.Log($"[SubwayCab] Operation set up on '{route.name}': auto drive, passenger flow, audio (running clip {(audio.running != null ? "found" : "MISSING")})"
                + (button ? ", auto button added to the HUD" : "") + ". Save the scene (Ctrl+S) to keep it.", route);
        }
    }
}
