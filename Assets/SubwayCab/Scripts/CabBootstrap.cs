using UnityEngine;
using UnityEngine.SceneManagement;

namespace SubwayCab
{
    /// <summary>
    /// On play, finds every subway cab model in the loaded scenes (anything containing "Mascon_Lever")
    /// and adds a CabController to its root frame, so no manual scene setup is needed.
    /// Add a CabController yourself (to the model's root) if you want to change its options in the Inspector.
    /// </summary>
    public static class CabBootstrap
    {
        public static bool Enabled = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachAll();
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => AttachAll();

        public static void AttachAll()
        {
            if (!Enabled) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name != "Mascon_Lever") continue;
                        // Mascon_Lever -> Panel_Slope -> model frame (Blender space: +Y forward, +Z up)
                        Transform frame = t.parent != null && t.parent.parent != null ? t.parent.parent : t.root;
                        if (frame.GetComponent<CabController>() == null) frame.gameObject.AddComponent<CabController>();
                    }
                }
            }
        }
    }
}
